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

using System.Globalization;
using System.Net.Sockets;
using OpenWave.Desktop.Infrastructure;
using OpenWave.Desktop.ViewModels;
using OpenWave.Network.Nodes;
using OpenWave.Network.Transport;
using OpenWave.Protocol.Identity;

namespace OpenWave.Desktop.Services;

internal sealed partial class DesktopSessionCoordinator
{
    private TunerRelayService? _tunerRelay;
    private Task? _tunerRelayWork;
    private readonly AdvertisedHostPreference _relayAdvertisedHost = new();

    private void RestoreRelayPreferences()
    {
        var relay = _viewModel.Tuner.Relay;

        relay.MaxPeers = NormalizeNetworkNumber(_preferences.TunerRelayMaxPeers, RadioNodeLimits.MinimumConfiguredPeers,
            RadioNodeLimits.MaximumDownstreamPeers, RadioNodeLimits.DefaultDesktopPeers);
        relay.PeerKiBPerSecond = NormalizePeerBandwidth(_preferences.TunerRelayPeerKiBPerSecond);
        _viewModel.Station.RegisterTunerRelays = _preferences.RegisterTunerRelays;
        relay.PropertyChanged += (_, change) =>
        {
            if (change.PropertyName == nameof(RelayViewModel.AdvertisedHost))
            {
                _relayAdvertisedHost.OnChanged(relay.AdvertisedHost);
            }
        };
        _relayAdvertisedHost.Restore(_preferences.TunerRelayAdvertisedHost, value => relay.AdvertisedHost = value);
        ClearTunerRelayStatus();
    }

    private void OnRelayAdvertisedHostLostFocus()
    {
        var relay = _viewModel.Tuner.Relay;

        _relayAdvertisedHost.ResetIfEmpty(relay.AdvertisedHost, value => relay.AdvertisedHost = value);
    }

    private static int NormalizeNetworkNumber(decimal? value, int min, int max, int fallback)
        => value.HasValue && value.Value >= min && value.Value <= max &&
            decimal.Truncate(value.Value) == value.Value ? (int)value.Value : fallback;

    private TunerRelayOptions GetTunerRelayOptions()
    {
        var relay = _viewModel.Tuner.Relay;

        return new(NormalizeNetworkNumber(relay.MaxPeers, RadioNodeLimits.MinimumConfiguredPeers,
                RadioNodeLimits.MaximumDownstreamPeers, RadioNodeLimits.DefaultDesktopPeers),
            _relayAdvertisedHost.GetOverride(relay.AdvertisedHost),
            NormalizePeerBandwidth(relay.PeerKiBPerSecond) * RadioNodeLimits.BytesPerKiB);
    }

    private void SaveRelayPreferences()
    {
        var options = GetTunerRelayOptions();

        _preferences.RegisterTunerRelays = _viewModel.Station.RegisterTunerRelays == true;
        _preferences.TunerRelayMaxPeers = options.MaxPeers;
        _preferences.TunerRelayPeerKiBPerSecond = options.PeerBytesPerSecond / RadioNodeLimits.BytesPerKiB;
        _preferences.TunerRelayAdvertisedHost = options.AdvertisedHost;
    }

    private RadioNode CreateTunerRelayNode(StationInvite invite, string name)
    {
        var options = GetTunerRelayOptions();
        var node = BindTunerNode(invite, options);
        _tunerRelay = new(node, invite, name, options,
            () => Volatile.Read(ref _lastAnnouncedAudioMode) == 2, _network);

        return node;
    }

    private RadioNode BindTunerNode(StationInvite invite, TunerRelayOptions options)
    {
        try
        {
            return new RadioNode(invite, _network.RelayPort, options.MaxPeers, options.PeerBytesPerSecond);
        }
        catch (SocketException ex) when (CasterUdpSocket.IsUnavailable(ex))
        {
            // Multiple desktop instances and a dedicated Relay can coexist on the same host.
            return new RadioNode(invite, port: RadioNodeLimits.AutomaticPort, maxChildren: options.MaxPeers,
                maxOutboundBytesPerSecond: options.PeerBytesPerSecond);
        }
    }

    private void StartTunerRelay(CancellationToken ct)
    {
        var service = _tunerRelay!;

        _tunerRelayWork = Task.Run(() => service.RunAsync(ct), ct);
        RefreshTunerRelayStatus();
    }

    private async Task StopTunerRelayAsync()
    {
        // The session token has already been cancelled. Finish LAN and endpoint work before disposing the node.
        var work = _tunerRelayWork;

        _tunerRelayWork = null;
        _tunerRelay = null;
        ClearTunerRelayStatus();

        if (work is null)
        {
            return;
        }

        try
        {
            await work;
        }
        catch (OperationCanceledException)
        {
            // Expected cancellation while stopping the tuner relay.
        }
        catch (Exception ex)
        {
            System.Diagnostics.Trace.TraceError($"Tuner relay shutdown: {ex}");
        }
    }

    private void UpdateRelayControls(bool editable, bool available)
    {
        var relay = _viewModel.Tuner.Relay;

        relay.OptionsEditable = editable;

        if (!available)
        {
            relay.CanCopy = false;
        }
    }

    private void ClearTunerRelayStatus()
    {
        var relay = _viewModel.Tuner.Relay;

        relay.CanCopy = false;
        relay.Status = RelayStatusPresentation.Idle(GetTunerRelayOptions().MaxPeers);
    }

    private void RefreshTunerRelayStatus()
    {
        if (_tunerRelay is not { } service || _node is not { } node)
        {
            return;
        }

        var relay = _viewModel.Tuner.Relay;
        var ready = service.Ready;
        var children = node.Status.Children;

        relay.CanCopy = ready && !IsTransitioning;

        var endpoint = service.Endpoint;

        relay.Status = new RelayStatusPresentation(true, ready, children, service.MaxPeers, node.Port,
            string.Create(CultureInfo.InvariantCulture, $"{endpoint.Host}:{endpoint.Port}"),
            endpoint.Description + GetPortFallbackDetail(node.Port));
    }

    private static string GetPortFallbackDetail(int actualPort)
        => actualPort != RadioNodeLimits.DefaultRelayPort
            ? $" Preferred UDP port {RadioNodeLimits.DefaultRelayPort} was unavailable. Using {actualPort}."
            : string.Empty;

    private async Task OnCopyRelayInvitation()
    {
        if (_tunerRelay is not { } service || !service.Ready || _sessionKind != SessionKind.Listening ||
            IsTransitioning)
        {
            return;
        }

        if (await _host.CopyShareTextAsync(service.Invitation))
        {
            _host.ShowNotification("Relay invitation copied", "The invitation works while you relay and your endpoint is reachable.",
                SessionNotificationKind.Success);
        }
    }
}
