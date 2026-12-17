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

using System.Security.Cryptography;
using OpenWave.Desktop.Infrastructure;
using OpenWave.Network.Discovery;
using OpenWave.Network.Nodes;

namespace OpenWave.Desktop.Services;

internal sealed partial class DesktopSessionCoordinator
{
    private void OnShowStation() => ShowView(_viewModel.Station);

    private void OnShowDirectoryRegistration()
    {
        OnShowStation();

        if (_viewModel.Station.IsVisible)
        {
            _host.ScrollWorkspaceToDirectoryRegistration();
        }
    }

    private void DisplayRegistrationStatus(string status, RegistrationVisualState state)
    {
        _viewModel.Station.RegistrationStatus = status;

        var visualClass = state switch
        {
            RegistrationVisualState.Ready => "registration-ready",
            RegistrationVisualState.Pending => "registration-pending",
            RegistrationVisualState.Success => "registration-success",
            RegistrationVisualState.Error => "registration-error",
            _ => "registration-disabled"
        };

        _host.SetRegistrationVisualClass(visualClass);
        // Success uses the same outlined check as the Caster STUN/uplink indicators.
        _viewModel.Station.ShowRegistrationStatusDot = state != RegistrationVisualState.Success;
        _viewModel.Station.ShowRegistrationStatusCheck = state == RegistrationVisualState.Success;
    }

    private void StartAnnouncements(StationAnnouncement station, CancellationToken ct, int localPort)
    {
        var node = _node!;

        station = station with { Descriptor = node.PublishStationDescriptor(station.Name) };
        Volatile.Write(ref _liveStationAnnouncement, station);

        // LAN scans substitute the local sender IP. Keep the local UDP port too, even
        // if STUN discovered a different external NAT mapping for public registration.
        var lanAnnouncement = station with { Port = localPort };

        RunBackground(() => LanDiscovery.AdvertiseAsync(() => lanAnnouncement with
            { AvailableSlots = node.AvailableDownstreamSlots }, ct));
    }

    private static string PrivateEndpointRegistrationMessage()
        => string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("OPENWAVE_REVERSE_UPLINK_HOST"))
            ? "Registration skipped: Caster endpoint is not public. Configure a public endpoint or a local directory."
            : "Direct registration skipped: Caster endpoint is not public. Relay registration is managed separately.";

    private void UpdateRegistrationStatus()
    {
        if (_sessionKind is SessionKind.Live or SessionKind.Recast or SessionKind.Listening)
        {
            return;
        }

        if (_viewModel.Station.RegisterInDirectory != true && _viewModel.Station.RegisterTunerRelays != true)
        {
            DisplayRegistrationStatus("Registration disabled.", RegistrationVisualState.Disabled);

            return;
        }

        if (RegistrationDirectorySettings.Parse(_registrationSettings.Applied) is null)
        {
            DisplayRegistrationStatus("Enter a valid HTTPS directory URL (HTTP allowed on localhost).",
                RegistrationVisualState.Error);
        }
        else
        {
            DisplayRegistrationStatus(GetIdleRegistrationMessage(), RegistrationVisualState.Ready);
        }
    }

    private string GetIdleRegistrationMessage()
    {
        if (_viewModel.Station.RegisterInDirectory == true && _viewModel.Station.RegisterTunerRelays == true)
        {
            return "Ready to register when broadcasting or relaying starts.";
        }

        return _viewModel.Station.RegisterInDirectory == true
            ? "Ready to register when broadcasting starts."
            : "Ready to register when peer relaying starts.";
    }

    private AdvertisedEndpoint GetAdvertisedEndpoint()
    {
        var value = string.IsNullOrWhiteSpace(_viewModel.Station.AdvertisedHost)
            ? AdvertisedHostPreference.DetectLanHost() : _viewModel.Station.AdvertisedHost;

        if (AdvertisedEndpoint.TryParse(value, RadioNodeLimits.DefaultCasterPort, out var endpoint))
        {
            return endpoint!;
        }

        throw new FormatException("Enter a valid IPv4 address or hostname, optionally followed by a :port (1–65535).");
    }

    private string GetStationName()
        => string.IsNullOrWhiteSpace(_viewModel.Station.StationName) ? "OpenWave Station" : _viewModel.Station.StationName.Trim();

    private void OnAdvertisedHostChanged()
    {
        _stationAdvertisedHost.OnChanged(_viewModel.Station.AdvertisedHost);

        if (_sessionKind == SessionKind.Idle)
        {
            RefreshInvitePreview();
        }
    }

    private void OnAdvertisedHostLostFocus()
    {
        // Clearing the existing field and leaving it returns to automatic detection.
        _stationAdvertisedHost.ResetIfEmpty(_viewModel.Station.AdvertisedHost,
            value => _viewModel.Station.AdvertisedHost = value);
    }

    private void RefreshInvitePreview()
    {
        try
        {
            var fallback = GetAdvertisedEndpoint();
            var endpoint = AdvertisedEndpoint.Select(fallback, CurrentStunMapping());
            using var identity = _identityStore.LoadOrCreate();

            _viewModel.Station.Invitation = identity.CreateInvite(endpoint.Host, endpoint.Port).ToUri().ToString();
        }
        catch (FormatException ex)
        {
            _viewModel.Station.Invitation = $"Invalid host in invitation link: {ex.Message}";
        }
        catch (Exception ex) when (ex is IOException or CryptographicException or UnauthorizedAccessException)
        {
            _viewModel.Station.Invitation = $"Station identity unavailable: {ex.Message}";
        }
    }

    private async Task OnRegenerateIdentity()
        => await GuardAsync(async () =>
        {
            if (_sessionKind != SessionKind.Idle)
            {
                throw new InvalidOperationException("Stop the current session before regenerating the station identity.");
            }

            if (!await _host.ConfirmIdentityRegenerationAsync())
            {
                return;
            }

            if (_sessionKind != SessionKind.Idle)
            {
                throw new InvalidOperationException("Stop the current session before regenerating the station identity.");
            }

            using var identity = _identityStore.Regenerate();

            RefreshInvitePreview();
            _viewModel.ConnectionStatus = "Station identity regenerated. Replace previously published invitation links.";
        });
}
