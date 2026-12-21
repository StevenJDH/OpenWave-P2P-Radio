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


// Ignore Spelling: Backoff

using System.Diagnostics;
using System.Globalization;
using System.Net.Sockets;
using OpenWave.Network.Discovery;
using OpenWave.Network.Nodes;
using OpenWave.Network.Transport;
using OpenWave.Protocol.Identity;

namespace OpenWave.Network.Directory;

/// <summary>
/// Discovers alternative upstream endpoints without delaying directory lease refreshes.
/// One owner calls the optional initial refresh before starting the single worker.
/// Diagnostic callbacks receive the event heading and its detail separately.
/// </summary>
public sealed class DirectoryCandidateRefreshService(RadioNode node, DirectoryClient directory,
    StationInvite station, Action<string, string>? warning = null, Action<string, string>? diagnostic = null)
{
    public static TimeSpan HealthyInterval => DirectoryCandidateRefreshPolicy.HealthyInterval;
    public static TimeSpan SearchingInterval => DirectoryCandidateRefreshPolicy.SearchingInterval;
    public static TimeSpan MaximumBackoff => DirectoryCandidateRefreshPolicy.MaximumBackoff;
    private static readonly TimeSpan PollInterval = RadioNodeLimits.CandidatePollInterval;
    private static readonly TimeSpan QueryTimeout = RadioNodeLimits.CandidateQueryTimeout;
    private readonly DirectoryCandidateRefreshPolicy _policy = new();
    private readonly long _started = Stopwatch.GetTimestamp();

    private TimeSpan Now => Stopwatch.GetElapsedTime(_started);

    /// <summary>
    /// Fetch candidates before the first JOIN. Do not repeat it at worker startup.
    /// </summary>
    public Task RefreshInitialAsync(CancellationToken ct)
        => RefreshIfDueAsync(ct);

    public async Task RunAsync(CancellationToken ct)
    {
        using var timer = new PeriodicTimer(PollInterval);

        do
        {
            await RefreshIfDueAsync(ct);
        }
        while (await timer.WaitForNextTickAsync(ct));
    }

    private async Task RefreshIfDueAsync(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();

        if (!_policy.IsDue(Now, node.IsCaster || node.HasRecentVerifiedAudio))
        {
            return;
        }

        // Bound the entire round, including pagination and hostname resolution,
        // rather than just the timeout on an individual HTTP request.
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(ct);

        deadline.CancelAfter(QueryTimeout);

        string? failureHeading = null;
        string failureDetail = string.Empty;

        try
        {
            var candidates = await directory.CandidatesAsync(station.StationId, station.PublicKey,
                deadline.Token, relaysOnly: node.IsCaster);
            var resolved = new List<(System.Net.IPEndPoint Endpoint, int? AvailableSlots)>();

            foreach (var candidate in candidates)
            {
                if (await ResolveCandidateAsync(candidate, deadline.Token) is { } endpoint)
                {
                    resolved.Add((endpoint, candidate.AvailableSlots));
                }
            }

            deadline.Token.ThrowIfCancellationRequested();
            node.UpdateDirectoryCandidates(resolved);

            // Only a completed sample observes hostname sources. DNS recovery does
            // not re-query the directory or renew ranked endpoint/referral freshness.
            foreach (var candidate in candidates)
            {
                node.RememberUpstreamHostname(candidate.Host, candidate.Port);
            }

            diagnostic?.Invoke("Directory candidate lookup completed", string.Create(CultureInfo.InvariantCulture, $" - {candidates.Count} listings"));
        }
        catch (Exception ex) when (ex is HttpRequestException or IOException)
        {
            failureHeading = "Directory candidate lookup failed";
            failureDetail = $": {ex.Message}";
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested)
        {
            failureHeading = "Directory candidate lookup timed out";
        }

        ct.ThrowIfCancellationRequested();

        var delay = _policy.RecordResult(Now, node.IsCaster || node.HasRecentVerifiedAudio, failureHeading is null);

        if (failureHeading is not null)
        {
            warning?.Invoke(failureHeading, string.Create(CultureInfo.InvariantCulture, $"{failureDetail} - retry in about {delay.TotalSeconds:0.#} seconds"));
        }
    }

    private async Task<System.Net.IPEndPoint?> ResolveCandidateAsync(
        StationAnnouncement candidate,
        CancellationToken ct)
    {
        try
        {
            return await NetworkAddresses.ResolveAsync(candidate.Host, candidate.Port, ct);
        }
        catch (Exception ex) when (ex is SocketException or ArgumentException or InvalidOperationException)
        {
            // One unresolvable endpoint must not prevent other valid alternatives
            // from reaching RadioNode's existing self/child and retry protections.
            diagnostic?.Invoke("Skipping unresolved directory endpoint", $" {candidate.Host}: {ex.Message}");

            return null;
        }
    }
}
