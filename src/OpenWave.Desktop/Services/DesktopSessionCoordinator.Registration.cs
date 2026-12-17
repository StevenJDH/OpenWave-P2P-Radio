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
using OpenWave.Network.Directory;
using OpenWave.Network.Discovery;
using OpenWave.Persistence;
using OpenWave.Protocol.Identity;

namespace OpenWave.Desktop.Services;

internal sealed partial class DesktopSessionCoordinator
{
    private readonly RegistrationDirectorySettings _registrationSettings = new();
    private DesktopDirectoryRegistration? _directoryRegistration;
    private Uri? _publicationUrl;
    private CancellationTokenSource? _casterCandidateCancellation;
    private readonly List<Task> _retiredCasterCandidates = [];

    private bool HasActiveSession => _sessionKind != SessionKind.Idle;

    private bool HasRegistrationSession => _sessionKind is SessionKind.Live or SessionKind.Recast or SessionKind.Listening;

    private void OnRegistrationUrlChanged()
    {
        if (!HasActiveSession)
        {
            _registrationSettings.SetIdle(_viewModel.Station.RegistrationDirectoryUrl);
            UpdateRegistrationStatus();
        }

        UpdateRegistrationEditor();
    }

    private void UpdateRegistrationEditor()
    {
        var station = _viewModel.Station;
        var changed = _registrationSettings.ShouldShowApply(HasActiveSession, station.RegistrationDirectoryUrl);

        station.ShowApplyRegistrationDirectoryUrl = changed;
        station.CanApplyRegistrationDirectoryUrl = changed && !_transitioning && !_closing &&
            RegistrationDirectorySettings.Parse(station.RegistrationDirectoryUrl) is not null;
    }

    private void OnApplyRegistrationDirectoryUrl()
    {
        if (!_viewModel.Station.CanApplyRegistrationDirectoryUrl ||
            !_registrationSettings.TryApply(_viewModel.Station.RegistrationDirectoryUrl))
        {
            return;
        }

        UpdateRegistrationEditor();
        OnRegistrationSettingsChanged();
    }

    private void OnRegistrationSettingsChanged()
    {
        if (HasRegistrationSession)
        {
            UpdateRegistrationLifecycle();
        }
        else
        {
            UpdateRegistrationStatus();
        }
    }

    private void UpdateRegistrationLifecycle()
    {
        if (!HasRegistrationSession || _session is not { IsCancellationRequested: false } || _closing)
        {
            return;
        }

        var relay = _sessionKind == SessionKind.Listening;
        var enabled = relay ? _viewModel.Station.RegisterTunerRelays == true
            : _viewModel.Station.RegisterInDirectory == true;
        var url = enabled ? RegistrationDirectorySettings.Parse(_registrationSettings.Applied) : null;

        if (_directoryRegistration is not null && Equals(url, _publicationUrl))
        {
            return;
        }

        RetireDirectoryRegistration();

        if (!enabled || url is null)
        {
            ShowInactiveRegistration(relay, enabled);

            return;
        }

        StartDirectoryRegistration(url, relay);
    }

    private void ShowInactiveRegistration(bool relay, bool enabled)
    {
        if (enabled)
        {
            DisplayRegistrationStatus("Enter a valid HTTPS directory URL (HTTP allowed on localhost).",
                RegistrationVisualState.Error);
        }
        else
        {
            DisplayRegistrationStatus(relay ? "Tuner relay registration disabled." : "Broadcast registration disabled.",
                RegistrationVisualState.Disabled);
        }
    }

    private void StartDirectoryRegistration(Uri url, bool relay)
    {
        var directory = new DirectoryClient(SharedHttp, url);
        var snapshot = CaptureRegistrationSnapshot();

        try
        {
            var identity = relay ? null : CopyCasterRegistrationIdentity();
            var privateMessage = relay
                ? "Public registration unavailable: relay endpoint is not public. Local relaying remains available."
                : PrivateEndpointRegistrationMessage();

            _directoryRegistration = new(directory, url, relay, snapshot, privateMessage,
                LoadRelayRegistrationIdentity, identity);
            _publicationUrl = url;
        }
        catch (Exception error) when (error is CryptographicException or InvalidOperationException)
        {
            DisplayRegistrationStatus($"Registration failed: {error.Message}", RegistrationVisualState.Error);

            return;
        }

        RefreshDirectoryRegistration();

        if (!relay && snapshot.Announcement is { } announcement)
        {
            StartCasterDirectoryCandidates(directory, announcement);
        }
    }

    private StationIdentity CopyCasterRegistrationIdentity()
    {
        var identity = _identity ?? throw new InvalidOperationException("Caster identity is unavailable.");
        var secret = identity.ExportPrivateKey();

        try
        {
            return StationIdentity.Import(identity.StationId, secret);
        }
        finally
        {
            CryptographicOperations.ZeroMemory(secret);
        }
    }

    private static StationIdentity LoadRelayRegistrationIdentity()
        => StationIdentityStore.ForRelay(Environment.GetEnvironmentVariable("OPENWAVE_TUNER_RELAY_IDENTITY_PATH")).LoadOrCreate();

    private DirectoryRegistrationSnapshot CaptureRegistrationSnapshot()
    {
        if (_sessionKind == SessionKind.Listening)
        {
            return new(_tunerRelay?.RegistrationAnnouncement);
        }

        var announcement = Volatile.Read(ref _liveStationAnnouncement);

        return new(announcement is null ? null : announcement with { AvailableSlots = _node?.AvailableDownstreamSlots ?? 0 },
            Volatile.Read(ref _liveStationAnnouncementUsesStun));
    }

    private void RefreshDirectoryRegistration()
    {
        if (_directoryRegistration is not { } registration || _session is not { IsCancellationRequested: false })
        {
            return;
        }

        var snapshot = CaptureRegistrationSnapshot();

        registration.Update(snapshot);

        var status = StatusForSnapshot(registration.Status, snapshot);

        DisplayRegistrationStatus(status.Text, status.State);
    }

    private static DirectoryRegistrationStatus StatusForSnapshot(DirectoryRegistrationStatus status,
        DirectoryRegistrationSnapshot snapshot)
        => snapshot.Announcement is null
            ? new("Waiting for verified station audio or the next registration refresh.", RegistrationVisualState.Pending)
            : status;

    private void RetireDirectoryRegistration()
    {
        var registration = _directoryRegistration;

        _directoryRegistration = null;
        _publicationUrl = null;
        RetireCasterDirectoryCandidates();

        if (registration is not null)
        {
            // The worker owns its publisher and signing key until bounded cleanup finishes.
            _ = registration.RetireAsync();
        }
    }

    private void StartCasterDirectoryCandidates(DirectoryClient directory, StationAnnouncement announcement)
    {
        var cancellation = CancellationTokenSource.CreateLinkedTokenSource(_session!.Token);
        var candidates = new DirectoryCandidateRefreshService(_node!, directory, announcement.ToInvite(),
            (heading, detail) => System.Diagnostics.Trace.TraceWarning(heading + detail),
            (heading, detail) => System.Diagnostics.Trace.TraceInformation(heading + detail));

        _casterCandidateCancellation = cancellation;
        _directoryCandidateTask = Task.Run(() => RunDirectoryCandidatesAsync(candidates, cancellation.Token));
    }

    private void RetireCasterDirectoryCandidates()
    {
        if (_casterCandidateCancellation is not { } cancellation)
        {
            return;
        }

        _casterCandidateCancellation = null;
        var worker = _directoryCandidateTask!;

        _directoryCandidateTask = null;
        _retiredCasterCandidates.RemoveAll(task => task.IsCompletedSuccessfully);
        _retiredCasterCandidates.Add(FinishCasterCandidatesAsync(cancellation, worker));
    }

    private static async Task FinishCasterCandidatesAsync(CancellationTokenSource cancellation, Task worker)
    {
        using (cancellation)
        {
            try
            {
                await cancellation.CancelAsync().ConfigureAwait(false);
            }
            catch (Exception error)
            {
                System.Diagnostics.Trace.TraceError($"Directory candidate cancellation failed: {error}");
            }

            await worker.ConfigureAwait(false);
        }
    }

    private async Task DrainRetiredCasterCandidatesAsync()
    {
        await Task.WhenAll(_retiredCasterCandidates);
        _retiredCasterCandidates.Clear();
    }
}
