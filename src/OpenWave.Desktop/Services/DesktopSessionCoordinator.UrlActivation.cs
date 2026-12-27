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

using OpenWave.Desktop.Infrastructure;
using OpenWave.Protocol.Identity;

namespace OpenWave.Desktop.Services;

internal sealed partial class DesktopSessionCoordinator
{
    private readonly Queue<(StationInvite Invite, bool Ask)> _pendingLinks = new();
    private readonly SemaphoreSlim _linkActivationLock = new(1, 1);
    private IAsyncDisposable? _urlActivationBroker;
    private ISessionTimer? _urlBrokerElectionTimer;
    private bool _acceptingLinks;

    /// <summary>
    /// Called by Avalonia's macOS OpenUri event, including while the window opens.
    /// </summary>
    internal void ReceiveProtocolUrl(string url)
    {
        if (!_host.CheckAccess())
        {
            _host.Post(() => ReceiveProtocolUrl(url));

            return;
        }

        if (_closing || !UrlActivationArguments.TryParseUrl(url, out var invite))
        {
            return;
        }

        _pendingLinks.Enqueue((invite!, _acceptingLinks));

        if (_acceptingLinks)
        {
            SchedulePendingLinks();
        }
    }

    private void InitializeProtocolActivation()
    {
        TryBecomeUrlReceiver();

        if (_urlActivationBroker is null)
        {
            // Another instance currently owns the URL inbox. Take over if it exits,
            // without making normal multi-instance launches single-instance.
            _urlBrokerElectionTimer = _host.CreateTimer(TimeSpan.FromSeconds(5),
                SessionDispatchPriority.Background, TryBecomeUrlReceiver);
            _urlBrokerElectionTimer.Start();
        }

        // A newly opened protocol process auto-tunes, but forwarded URLs ask the user.
        if (Program.StartupInvitation is { } startup)
        {
            _pendingLinks.Enqueue((startup, false));
        }

        _acceptingLinks = true;
        SchedulePendingLinks();
    }

    private void TryBecomeUrlReceiver()
    {
        if (_closing || _urlActivationBroker is not null)
        {
            return;
        }

        _urlActivationBroker = _host.TryStartUrlReceiver(url =>
            _host.Post(() => ReceiveProtocolUrl(url)));

        if (_urlActivationBroker is not null)
        {
            _urlBrokerElectionTimer?.Stop();
        }
    }

    private void SchedulePendingLinks()
        => _host.Post(async () => await ProcessPendingLinksAsync(), SessionDispatchPriority.Background);

    private async Task ProcessPendingLinksAsync()
    {
        // Queued invitations can replace the current session and must survive its cancellation.
        await _linkActivationLock.WaitAsync(CancellationToken.None);

        try
        {
            while (!_closing && _pendingLinks.TryDequeue(out var pending))
            {
                await HandleProtocolLinkAsync(pending.Invite, pending.Ask);
            }
        }
        finally
        {
            _linkActivationLock.Release();
        }
    }

    private async Task HandleProtocolLinkAsync(StationInvite invite, bool ask)
    {
        try
        {
            if (_closing)
            {
                return;
            }

            _host.ActivateWindow();

            var action = ask ? await _host.AskWhereToPlayAsync(
                _sessionKind is not (SessionKind.Live or SessionKind.Recast) && !IsTransitioning) : LinkAction.Current;

            if (_closing)
            {
                return;
            }

            if (action == LinkAction.New)
            {
                _host.OpenNewInstance(invite.ToUri().ToString());

                return;
            }

            if (action != LinkAction.Current)
            {
                return;
            }

            if (_sessionKind is SessionKind.Live or SessionKind.Recast || IsTransitioning)
            {
                ShowNotification("Caster active", "Stop broadcasting before tuning in this instance, " +
                    "or open the invitation in a new instance.",
                    SessionNotificationKind.Warning);

                return;
            }

            _viewModel.Tuner.Invitation = invite.ToUri().ToString();
            ShowView(_viewModel.Tuner);
            await GuardAsync(() => BeginTunerAsync(invite, "Invited station"));
        }
        catch (Exception error)
        {
            System.Diagnostics.Trace.TraceWarning($"OpenWave P2P Radio link activation failed: {error}");
            ShowNotification("Unable to open invitation", error.Message,
                SessionNotificationKind.Error);
        }
    }

    private async Task ShutdownProtocolActivationAsync()
    {
        _urlBrokerElectionTimer?.Stop();

        if (_urlActivationBroker is not null)
        {
            await _urlActivationBroker.DisposeAsync();
            _urlActivationBroker = null;
        }
    }
}
