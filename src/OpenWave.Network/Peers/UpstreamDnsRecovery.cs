/*
 * This file is part of OpenWave P2P Radio <https://github.com/StevenJDH/OpenWave-P2P-Radio>.
 * Copyright (C) 2026-2027 Steven Jenkins De Haro.
 *
 * OpenWave P2P Radio is free software: you can redistribute it and/or modify
 * it under the terms of the GNU General Public License as published by
 * the Free Software Foundation, either version 3 of the License, or
 * (at your option) any later version.
 *
 * OpenWave P2P Radio is distributed in the hope that it will be useful,
 * but WITHOUT ANY WARRANTY; without even the implied warranty of
 * MERCHANTABILITY or FITNESS FOR A PARTICULAR PURPOSE.  See the
 * GNU General Public License for more details.
 *
 * You should have received a copy of the GNU General Public License
 * along with OpenWave P2P Radio.  If not, see <http://www.gnu.org/licenses/>.
 */

using System.Net;
using System.Net.Sockets;
using OpenWave.Network.Nodes;
using OpenWave.Network.Transport;

namespace OpenWave.Network.Peers;

/// <summary>
/// Remembers hostname sources independently of resolved routes. Only the owner of
/// an eligible UDP recovery round requests a refresh, and no DNS worker runs while healthy.
/// </summary>
internal sealed class UpstreamDnsRecovery(
    Func<string, int, CancellationToken, Task<IPEndPoint>>? resolver = null,
    TimeProvider? timeProvider = null)
{
    private sealed record Source(string Host, int Port, int Priority, bool Retained,
        long Seen, long? LastAttempt = null);

    private readonly Func<string, int, CancellationToken, Task<IPEndPoint>> _resolve =
        resolver ?? NetworkAddresses.ResolveAsync;
    private readonly TimeProvider _clock = timeProvider ?? TimeProvider.System;
    private readonly object _gate = new();
    private readonly Dictionary<(string Host, int Port), Source> _sources = new();
    private long? _lastBatch;

    internal static bool IsHostname(string host)
        => host.Length <= 253 && !IPAddress.TryParse(host, out _) && Uri.CheckHostName(host) == UriHostNameType.Dns;

    internal void Remember(string host, int port, int priority = int.MaxValue, bool retain = false)
    {
        if (!IsHostname(host) || port is < RadioNodeLimits.MinimumPort or > RadioNodeLimits.MaximumPort)
        {
            return;
        }

        host = host.ToLowerInvariant(); // DNS names are case-insensitive. Preserve the port.

        var key = (host, port);

        lock (_gate)
        {
            var now = _clock.GetTimestamp();

            Prune(now);

            if (_sources.TryGetValue(key, out var existing))
            {
                _sources[key] = existing with
                {
                    Priority = Math.Min(existing.Priority, priority),
                    Retained = existing.Retained || retain || priority == 0,
                    Seen = now
                };

                return;
            }

            if (_sources.Count >= RadioNodeLimits.MaximumUpstreamDnsSources && !MakeRoom(priority))
            {
                return;
            }

            _sources.Add(key, new(host, port, priority, retain || priority == 0, now));
        }
    }

    private bool MakeRoom(int priority)
    {
        var victim = _sources.Values.Where(source => !source.Retained)
            .OrderByDescending(source => source.Priority).ThenBy(source => source.Seen).FirstOrDefault();

        return victim is not null && victim.Priority > priority && _sources.Remove((victim.Host, victim.Port));
    }

    private void Prune(long now)
    {
        foreach (var key in _sources.Where(item => !item.Value.Retained &&
            _clock.GetElapsedTime(item.Value.Seen, now) >= RadioNodeLimits.LearnedCandidateLifetime)
            .Select(item => item.Key).ToArray())
        {
            _sources.Remove(key);
        }
    }

    private Source[] TakeDue()
    {
        lock (_gate)
        {
            var now = _clock.GetTimestamp();

            Prune(now);

            if (_lastBatch is { } last && _clock.GetElapsedTime(last, now) < RadioNodeLimits.UpstreamDnsRefreshInterval)
            {
                return [];
            }

            // Always check the primary, then rotate the least recently attempted
            // alternatives. Remembering a route again does not reset this order.
            var due = _sources.Values.OrderBy(source => source.Priority != 0)
                .ThenBy(source => source.LastAttempt).ThenBy(source => source.Priority)
                .Take(RadioNodeLimits.UpstreamDnsBatchSize).ToArray();

            if (due.Length == 0)
            {
                return due;
            }

            _lastBatch = now;

            foreach (var source in due)
            {
                _sources[(source.Host, source.Port)] = source with { LastAttempt = now };
            }

            return due;
        }
    }

    internal async Task<IPEndPoint?> ResolveInitialAsync(string host, int port, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();

        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(ct);

        deadline.CancelAfter(RadioNodeLimits.UpstreamDnsResolutionTimeout);

        var endpoint = await ResolveOneAsync(host, port, deadline.Token).ConfigureAwait(false);

        ct.ThrowIfCancellationRequested();

        return endpoint;
    }

    internal async Task<(IPEndPoint Endpoint, int Priority)[]> RefreshAsync(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();

        var due = TakeDue();

        if (due.Length == 0)
        {
            return [];
        }

        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(ct);

        deadline.CancelAfter(RadioNodeLimits.UpstreamDnsResolutionTimeout);

        var resolved = await Task.WhenAll(due.Select(source =>
            ResolveOneAsync(source.Host, source.Port, deadline.Token))).ConfigureAwait(false);

        ct.ThrowIfCancellationRequested();

        return CollectCurrent(due, resolved);
    }

    private (IPEndPoint Endpoint, int Priority)[] CollectCurrent(Source[] due, IPEndPoint?[] resolved)
    {
        lock (_gate)
        {
            Prune(_clock.GetTimestamp());

            var result = new List<(IPEndPoint, int)>();

            for (var i = 0; i < due.Length; i++)
            {
                // A concurrent directory/manual observation may change or evict the source.
                if (resolved[i] is { } endpoint &&
                    _sources.TryGetValue((due[i].Host, due[i].Port), out var current))
                {
                    result.Add((endpoint, current.Priority));
                }
            }

            return result.ToArray();
        }
    }

    private async Task<IPEndPoint?> ResolveOneAsync(string host, int port, CancellationToken ct)
    {
        try
        {
            var endpoint = await _resolve(host, port, ct).ConfigureAwait(false);

            return endpoint.AddressFamily == AddressFamily.InterNetwork && endpoint.Port == port ? endpoint : null;
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            return null;
        }
        catch (Exception ex) when (ex is SocketException or ArgumentException or InvalidOperationException)
        {
            // An unresolvable or IPv6-only source must not erase its cached IPv4 routes.
            return null;
        }
    }
}
