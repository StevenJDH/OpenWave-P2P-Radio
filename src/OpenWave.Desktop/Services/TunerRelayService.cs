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
using OpenWave.Desktop.Infrastructure;
using OpenWave.Network.Directory;
using OpenWave.Network.Discovery;
using OpenWave.Network.Nodes;
using OpenWave.Protocol.Identity;

namespace OpenWave.Desktop.Services;

internal sealed record TunerRelayOptions(int MaxPeers, string? AdvertisedHost,
    int PeerBytesPerSecond = RadioNodeLimits.DefaultPeerBytesPerSecond);

internal sealed record RelayEndpoint(string LanHost, string Host, int Port, string Description);

/// <summary>
/// Session-scoped relay endpoint selection and LAN advertisement, independent of Avalonia.
/// </summary>
internal sealed class TunerRelayService
{
    private readonly RadioNode _node;
    private readonly StationInvite _station;
    private readonly string _name;
    private readonly TunerRelayOptions _options;
    private readonly Func<bool> _isRecast;
    private RelayEndpoint _endpoint;
    private DateTimeOffset _nextEndpointRefresh;

    internal TunerRelayService(RadioNode node, StationInvite station, string name, TunerRelayOptions options,
        Func<bool> isRecast)
    {
        _node = node;
        _station = station;

        var trimmed = string.IsNullOrWhiteSpace(name) ? "Invited station" : name.Trim();

        _name = trimmed[..Math.Min(trimmed.Length, 80)];
        _options = options;
        _isRecast = isRecast;
        _endpoint = new RelayEndpoint("127.0.0.1", "127.0.0.1", node.Port, "Selecting relay endpoint…");
    }

    internal int MaxPeers => _options.MaxPeers;
    internal bool Ready => _node.HasRecentVerifiedAudio;
    internal RelayEndpoint Endpoint => Volatile.Read(ref _endpoint);

    internal string Invitation => GetAnnouncement(false).ToInvite().ToUri().ToString();

    internal StationAnnouncement? RegistrationAnnouncement => Ready ? GetAnnouncement(false) : null;

    private StationAnnouncement GetAnnouncement(bool lan)
    {
        var endpoint = Endpoint;
        var descriptor = _node.CurrentStationDescriptor;

        return new(_station.StationId, descriptor?.Name ?? _name, lan ? endpoint.LanHost : endpoint.Host,
            lan ? _node.Port : endpoint.Port, _station.PublicKey, _isRecast(), "relay")
        {
            Descriptor = descriptor,
            AvailableSlots = _node.AvailableDownstreamSlots
        };
    }

    internal async Task InitializeAsync(CancellationToken ct)
        => await RefreshEndpointAsync(ct);

    internal Task RunAsync(CancellationToken ct)
        => Task.WhenAll(RunLanAsync(ct), RunRefreshAsync(ct));

    private async Task RunLanAsync(CancellationToken ct)
    {
        while (!ct.IsCancellationRequested)
        {
            try
            {
                await LanDiscovery.AdvertiseAsync(() => GetAnnouncement(true), ct,
                    () => Ready && !ct.IsCancellationRequested);
            }
            catch (SocketException ex)
            {
                System.Diagnostics.Trace.TraceWarning($"Tuner relay LAN advertisement failed: {ex.Message}");
                await Task.Delay(TimeSpan.FromSeconds(2), ct);
            }
        }
    }

    private async Task RunRefreshAsync(CancellationToken ct)
    {
        using var timer = new PeriodicTimer(TimeSpan.FromSeconds(2));

        do
        {
            ct.ThrowIfCancellationRequested();

            if (DateTimeOffset.UtcNow >= _nextEndpointRefresh)
            {
                await RefreshEndpointAsync(ct);
            }
        }
        while (await timer.WaitForNextTickAsync(ct));
    }

    private async Task RefreshEndpointAsync(CancellationToken ct)
    {
        var lanHost = AdvertisedHostPreference.DetectLanHost();
        var fallback = SelectFallback(_options, _node.Port, lanHost);
        var mapped = await ProbePublicEndpointAsync(ct);
        var advertised = AdvertisedEndpoint.Select(new(fallback.Host, fallback.Port), mapped);
        var selected = mapped is null ? fallback : new RelayEndpoint(lanHost,
            advertised.Host, advertised.Port, "Public STUN mapping (inbound reachability unverified).");

        selected = await ExcludeEndpointAsync(selected, lanHost, ct);

        Volatile.Write(ref _endpoint, selected);

        _nextEndpointRefresh = DateTimeOffset.UtcNow.AddSeconds(30);
    }

    internal static RelayEndpoint SelectFallback(TunerRelayOptions options, int boundPort, string lanHost)
    {
        var local = new RelayEndpoint(lanHost, lanHost, boundPort, "LAN endpoint. Internet reachability is not established.");

        if (string.IsNullOrWhiteSpace(options.AdvertisedHost))
        {
            return local;
        }

        // A fallback bind must never advertise an external port forwarded to the failed bind.
        if (RadioNodeLimits.DefaultRelayPort != boundPort)
        {
            return local with { Description = "Preferred UDP port unavailable. Manual endpoint not advertised." };
        }

        if (!AdvertisedEndpoint.TryParse(options.AdvertisedHost, boundPort, out var manual) || manual is null)
        {
            return local with { Description = "Invalid advertised host. Using the LAN endpoint." };
        }

        return new(lanHost, manual.Host, manual.Port, "Manual endpoint (inbound reachability unverified).");
    }

    private async Task<RelayEndpoint> ExcludeEndpointAsync(RelayEndpoint selected, string lanHost, CancellationToken ct)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);

        timeout.CancelAfter(TimeSpan.FromSeconds(5));

        try
        {
            await _node.ExcludeOwnAdvertisedEndpointAsync(selected.Host, selected.Port, timeout.Token);

            return selected;
        }
        catch (Exception ex) when (ex is SocketException or ArgumentException or InvalidOperationException ||
            ex is OperationCanceledException && !ct.IsCancellationRequested)
        {
            return new(lanHost, lanHost, _node.Port, "Advertised endpoint could not be resolved. Using the LAN endpoint.");
        }
    }

    private async Task<IPEndPoint?> ProbePublicEndpointAsync(CancellationToken ct)
    {
        var host = Environment.GetEnvironmentVariable("OPENWAVE_STUN_HOST");

        if (string.IsNullOrWhiteSpace(host) ||
            Environment.GetEnvironmentVariable("OPENWAVE_STUN_ADVERTISE") != "1")
        {
            return null;
        }

        var portText = Environment.GetEnvironmentVariable("OPENWAVE_STUN_PORT") ?? RadioNodeLimits.DefaultStunPort.ToString(System.Globalization.CultureInfo.InvariantCulture);

        if (!int.TryParse(portText, out var port) || port is < RadioNodeLimits.MinimumPort or > RadioNodeLimits.MaximumPort)
        {
            return null;
        }

        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);

        timeout.CancelAfter(TimeSpan.FromSeconds(5));

        try
        {
            var mapped = await _node.ProbePublicEndpointAsync(host.Trim(), port, timeout.Token);

            return mapped is not null && DirectoryRegistrationPolicy.IsPublicAddress(mapped.Address) ? mapped : null;
        }
        catch (Exception ex) when (ex is SocketException or ArgumentException or InvalidOperationException or TimeoutException ||
            ex is OperationCanceledException && !ct.IsCancellationRequested)
        {
            System.Diagnostics.Trace.TraceWarning($"Tuner relay STUN probe failed: {ex.Message}");

            return null;
        }
    }
}
