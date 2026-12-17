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
using OpenWave.Network.Transport;

namespace OpenWave.Desktop.Services;

internal sealed partial class DesktopSessionCoordinator
{
    private static readonly TimeSpan StunRefreshInterval = TimeSpan.FromSeconds(30);
    private static readonly TimeSpan StunMappingLifetime = TimeSpan.FromMinutes(2);
    private static readonly TimeSpan PortRetryInterval = TimeSpan.FromSeconds(10);

    private readonly bool _persistentStunEnabled =
        Environment.GetEnvironmentVariable("OPENWAVE_STUN_ADVERTISE") == "1" &&
        !string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("OPENWAVE_STUN_HOST"));
    private CasterUdpSocket? _persistentCasterSocket;
    private bool _casterPortUnavailable;
    private CancellationTokenSource? _portMonitorCancellation;
    private Task? _portMonitorTask;
    private CancellationTokenSource? _idleStunCancellation;
    private Task? _idleStunTask;
    private IPEndPoint? _lastStunMapping;
    private DateTimeOffset _stunMappingVerifiedAt;
    // Written by the UI thread, read by the directory registration worker.
    private StationAnnouncement? _liveStationAnnouncement;
    private bool _liveStationAnnouncementUsesStun;

    private void ApplyCasterNavigationAvailability()
        => _viewModel.CanNavCaster = CasterNavigationPolicy.CanOpen(_casterPortUnavailable,
            _lockedView is not null, ReferenceEquals(_lockedView, _viewModel.Caster));

    private void InitializeCasterPortOwnership()
    {
        if (!_persistentStunEnabled)
        {
            return;
        }

        try
        {
            _persistentCasterSocket = CasterUdpSocket.Bind(RadioNodeLimits.DefaultCasterPort);
            ResumeIdleStun();
        }
        catch (SocketException error) when (CasterUdpSocket.IsUnavailable(error))
        {
            ReportCasterPortConflict();
        }
        catch (SocketException error)
        {
            ShowNotification("Caster socket error", error.Message, SessionNotificationKind.Warning);
        }
    }

    private void ReportCasterPortConflict()
    {
        if (_casterPortUnavailable || _closing)
        {
            return;
        }

        _casterPortUnavailable = true;

        if (_viewModel.Caster.IsVisible)
        {
            ShowView(_viewModel.Tuner);
        }

        ApplyCasterNavigationAvailability();
        ShowNotification("Caster unavailable",
            $"UDP port {RadioNodeLimits.DefaultCasterPort} is already in use. " +
            "Caster is disabled. Tuner remains available.", SessionNotificationKind.Warning);
        _portMonitorCancellation = new CancellationTokenSource();
        _portMonitorTask = MonitorCasterPortAsync(_portMonitorCancellation.Token);
    }

    private async Task MonitorCasterPortAsync(CancellationToken ct)
    {
        using var timer = new PeriodicTimer(PortRetryInterval);

        try
        {
            while (await timer.WaitForNextTickAsync(ct))
            {
                try
                {
                    var acquired = CasterUdpSocket.Bind(RadioNodeLimits.DefaultCasterPort);

                    if (_persistentStunEnabled)
                    {
                        _persistentCasterSocket = acquired;
                    }
                    else
                    {
                        acquired.Dispose();
                    }

                    if (_closing)
                    {
                        break;
                    }

                    _casterPortUnavailable = false;
                    ApplyCasterNavigationAvailability();
                    ShowNotification("Caster available",
                        $"UDP port {RadioNodeLimits.DefaultCasterPort} is available again. " +
                        "Caster is enabled when the current session permits it.", SessionNotificationKind.Success);
                    ResumeIdleStun();
                    break;
                }
                catch (SocketException error) when (CasterUdpSocket.IsUnavailable(error))
                {
                    // Only a contested port is retried. Never show repeated toasts.
                }
            }
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            // Expected when shutdown cancels the port-availability monitor.
        }
        finally
        {
            _portMonitorCancellation?.Dispose();
            _portMonitorCancellation = null;
            _portMonitorTask = null;
        }
    }

    private IPEndPoint? CurrentStunMapping()
        => _persistentCasterSocket is not null &&
            DateTimeOffset.UtcNow - _stunMappingVerifiedAt < StunMappingLifetime
            ? _lastStunMapping : null;

    private void SetStunMapping(IPEndPoint mapping)
    {
        if (!_persistentStunEnabled || _closing)
        {
            return;
        }

        var previous = CurrentStunMapping();
        var changed = previous is null || !previous.Equals(mapping);

        _lastStunMapping = mapping;
        _stunMappingVerifiedAt = DateTimeOffset.UtcNow;

        if (changed)
        {
            PublishCasterEndpoint();
        }
    }

    private void ExpireStunMapping()
    {
        if (_lastStunMapping is null || CurrentStunMapping() is not null)
        {
            return;
        }

        _lastStunMapping = null;
        PublishCasterEndpoint();
    }

    private void PublishCasterEndpoint()
    {
        if (_closing)
        {
            return;
        }

        try
        {
            var fallback = GetAdvertisedEndpoint();
            var selected = AdvertisedEndpoint.Select(fallback, CurrentStunMapping());
            var live = Volatile.Read(ref _liveStationAnnouncement);

            if (live is null)
            {
                RefreshInvitePreview();

                return;
            }

            var updated = live with { Host = selected.Host, Port = selected.Port };

            Volatile.Write(ref _liveStationAnnouncement, updated);
            Volatile.Write(ref _liveStationAnnouncementUsesStun, CurrentStunMapping() is not null);
            _viewModel.Station.Invitation = updated.ToInvite().ToUri().ToString();
        }
        catch (FormatException)
        {
            RefreshInvitePreview();
        }
    }

    private void ResumeIdleStun()
    {
        if (_closing || !_persistentStunEnabled || _persistentCasterSocket is null ||
            _idleStunTask is not null || _node is { IsCaster: true })
        {
            return;
        }

        _idleStunCancellation = new CancellationTokenSource();

        var socket = _persistentCasterSocket.Socket;
        var ct = _idleStunCancellation.Token;

        _idleStunTask = Task.Run(() => RefreshIdleStunAsync(socket, ct), ct);
    }

    private async Task RefreshIdleStunAsync(UdpClient socket, CancellationToken ct)
    {
        using var timer = new PeriodicTimer(StunRefreshInterval);

        do
        {
            try
            {
                var mapped = await IdleStunProbe.ProbeAsync(socket,
                    Environment.GetEnvironmentVariable("OPENWAVE_STUN_HOST")!, GetStunPort(), ct);

                await _host.InvokeAsync(() =>
                {
                    if (_closing || ct.IsCancellationRequested)
                    {
                        return;
                    }

                    if (mapped is not null && DirectoryRegistrationPolicy.IsPublicAddress(mapped.Address))
                    {
                        SetStunMapping(mapped);
                    }
                    else
                    {
                        ExpireStunMapping();
                    }
                });
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested)
            {
                break;
            }
            catch (Exception error) when (error is SocketException or ArgumentException or
                InvalidOperationException)
            {
                System.Diagnostics.Trace.TraceWarning($"Idle STUN refresh failed: {error.Message}");
                await _host.InvokeAsync(ExpireStunMapping);
            }
        }
        while (await timer.WaitForNextTickAsync(ct));
    }

    private static int GetStunPort()
    {
        var configured = Environment.GetEnvironmentVariable("OPENWAVE_STUN_PORT") ?? RadioNodeLimits.DefaultStunPort.ToString(System.Globalization.CultureInfo.InvariantCulture);

        if (!int.TryParse(configured, out var port) || port is < RadioNodeLimits.MinimumPort or > RadioNodeLimits.MaximumPort)
        {
            throw new ArgumentException("OPENWAVE_STUN_PORT must be between 1 and 65535.");
        }

        return port;
    }

    private async Task SuspendIdleStunAsync()
    {
        _idleStunCancellation?.Cancel();

        if (_idleStunTask is not null)
        {
            try
            {
                await _idleStunTask;
            }
            catch (OperationCanceledException)
            {
                // Expected when stopping idle STUN probing before a broadcast or shutdown.
            }
        }

        _idleStunCancellation?.Dispose();
        _idleStunCancellation = null;
        _idleStunTask = null;
    }

    private void StartLiveStunRefresh(CancellationToken ct)
    {
        if (!_persistentStunEnabled || _persistentCasterSocket is null || _node is null)
        {
            return;
        }

        var node = _node;

        RunBackground(async () =>
        {
            using var timer = new PeriodicTimer(StunRefreshInterval);

            while (await timer.WaitForNextTickAsync(ct))
            {
                try
                {
                    var mapped = await node.ProbePublicEndpointAsync(
                        Environment.GetEnvironmentVariable("OPENWAVE_STUN_HOST")!, GetStunPort(), ct);

                    await _host.InvokeAsync(() =>
                    {
                        if (_closing || ct.IsCancellationRequested || !ReferenceEquals(_node, node))
                        {
                            return;
                        }

                        if (mapped is not null && DirectoryRegistrationPolicy.IsPublicAddress(mapped.Address))
                        {
                            SetStunMapping(mapped);
                        }
                        else
                        {
                            ExpireStunMapping();
                        }
                    });
                }
                catch (OperationCanceledException) when (ct.IsCancellationRequested)
                {
                    break;
                }
                catch (Exception error) when (error is SocketException or ArgumentException or
                    InvalidOperationException)
                {
                    System.Diagnostics.Trace.TraceWarning($"Active STUN refresh failed: {error.Message}");
                    await _host.InvokeAsync(ExpireStunMapping);
                }
            }
        });
    }

    private async Task ShutdownCasterSocketAsync()
    {
        _portMonitorCancellation?.Cancel();

        if (_portMonitorTask is not null)
        {
            await _portMonitorTask;
        }

        await SuspendIdleStunAsync();
        _persistentCasterSocket?.Dispose();
        _persistentCasterSocket = null;
    }
}
