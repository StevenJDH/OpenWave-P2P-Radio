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
using OpenWave.Audio;
using OpenWave.Desktop.Infrastructure;
using OpenWave.Media.Files;
using OpenWave.Media.Playback;
using OpenWave.Network.Directory;
using OpenWave.Network.Discovery;
using OpenWave.Network.Nodes;
using OpenWave.Network.Transport;
using OpenWave.Protocol.Wire;

namespace OpenWave.Desktop.Services;

internal sealed partial class DesktopSessionCoordinator
{
    private bool _startingLive;
    private bool _browsingRecastSource;
    // Published by the UI thread. The streaming worker never touches Avalonia controls.
    private int _recastMonitorRequested;
    private int _recastMonitorReady;
    private Task? _recastMonitorStartTask;

    private void OnShowCaster() => ShowView(_viewModel.Caster);

    private async Task OnBroadcast()
    {
        if (IsTransitioning)
        {
            return;
        }

        // GuardAsync updates the UI before invoking its action, so flag LIVE startup first.
        _startingLive = true;

        try
        {
            await GuardAsync(() => BeginCasterAsync(false));
        }
        finally
        {
            _startingLive = false;
            UpdateSessionUi();
        }
    }

    private async Task OnRecast()
        => await GuardAsync(() => BeginCasterAsync(true));

    private void OnMonitorRecastChanged()
    {
        Volatile.Write(ref _recastMonitorRequested, _viewModel.Caster.MonitorRecastLocally == true ? 1 : 0);
        _viewModel.Caster.ShowRecastMonitorError = false;
    }

    private async Task BeginCasterAsync(bool recast)
    {
        var target = recast ? SessionKind.Recast : SessionKind.Live;

        if (_sessionKind == target || _casterPortUnavailable)
        {
            return;
        }

        // Validate the fallback before starting anything, even when STUN might override it.
        var fallbackEndpoint = GetAdvertisedEndpoint();
        RecastPlaylist? playlist = null;

        if (recast)
        {
            // Avalonia controls are thread-affine. Snapshot values before queuing work.
            playlist = await CreateRecastPlaylistAsync();
            await EnsureFfmpegAvailableAsync();
        }

        if (_closing)
        {
            return;
        }

        if (recast)
        {
            OnRecastPlaybackOptionsChanged();
        }

        string? inputDeviceId = recast ? null :
            (_viewModel.Caster.SelectedInputDevice as CasterInputDeviceOption)?.DeviceId;

        await StopAsync();

        if (recast)
        {
            OnMonitorRecastChanged();
        }

        await SuspendIdleStunAsync();
        await StartCasterSessionAsync(fallbackEndpoint, playlist, inputDeviceId);
    }

    private async Task StartCasterSessionAsync(AdvertisedEndpoint fallbackEndpoint,
        RecastPlaylist? playlist, string? inputDeviceId)
    {
        var recast = playlist is not null;
        _session = new CancellationTokenSource();

        var ct = _session.Token;

        _identity = _identityStore.LoadOrCreate();

        try
        {
            _node = new RadioNode(_identity, port: _network.CasterPort,
                maxChildren: GetCasterMaxPeers(),
                maxOutboundBytesPerSecond: GetCasterPeerBandwidth() * RadioNodeLimits.BytesPerKiB,
                borrowedSocket: _persistentCasterSocket?.Socket);
        }
        catch (System.Net.Sockets.SocketException error) when (CasterUdpSocket.IsUnavailable(error))
        {
            await StopAsync();
            ReportCasterPortConflict();

            return;
        }

        _node.Diagnostic += SetNetworkStatus;
        _node.Start();

        var mappedEndpoint = await ProbeCasterPublicEndpointAsync(ct) ?? CurrentStunMapping();

        _audio = _createAudioEngine();
        await StartCasterAudioAsync(_audio, recast, inputDeviceId, ct);

        string name = GetStationName();
        var advertisedEndpoint = AdvertisedEndpoint.Select(fallbackEndpoint, mappedEndpoint);
        var announcement = new StationAnnouncement(_identity.StationId, name,
            advertisedEndpoint.Host, advertisedEndpoint.Port, _identity.PublicKey, recast, "caster");

        Volatile.Write(ref _liveStationAnnouncement, announcement);
        Volatile.Write(ref _liveStationAnnouncementUsesStun, mappedEndpoint is not null);
        _viewModel.Station.Invitation = announcement.ToInvite().ToUri().ToString();
        _viewModel.ConnectionStatus = $"Broadcasting {name} · UDP {_node.Port}";
        _viewModel.PlayingMode = recast ? "↻ RECAST" : "● LIVE";
        _viewModel.PlayingDetail = recast
            ? "Streaming a local audio file, explicitly marked RECAST."
            : "Streaming the selected audio input device.";

        if (!recast && _audio.InputDeviceFallbackUsed)
        {
            SetCasterInputDeviceStatus("Selected input unavailable. Using the system default. Refresh to retry.");
        }

        InitializeSessionRecording(name, _identity.StationId, caster: true);

        // The Caster recording preference applies only to LIVE microphone audio.
        if (!recast && _viewModel.Caster.RecordingEnabled == true)
        {
            StartSessionRecording(caster: true, recast: false);
        }

        StartCasterStream(_node, _audio, playlist, ct);
        StartAnnouncements(announcement, _node.Port, ct);
        StartReverseUplink(ct);
        StartLiveStunRefresh(ct);
        SetSessionKind(recast ? SessionKind.Recast : SessionKind.Live);
        LockNavigation(_viewModel.Caster);

        if (!recast)
        {
            StartMicrophoneMeter();
        }
    }

    private async Task StartCasterAudioAsync(AudioEngine audio, bool recast,
        string? inputDeviceId, CancellationToken ct)
    {
        if (!recast)
        {
            audio.ConfigureNoiseGate(_viewModel.Caster.NoiseGateEnabled == true,
                (int)_viewModel.Caster.NoiseGateThreshold);
            audio.ConfigureNoiseSuppression(_viewModel.Caster.NoiseSuppressionEnabled == true,
                (int)_viewModel.Caster.NoiseSuppressionStrength);
        }

        var monitorRecast = recast && Volatile.Read(ref _recastMonitorRequested) != 0;

        try
        {
            if (!recast || monitorRecast)
            {
                await audio.StartAsync(capture: !recast, inputDeviceId: inputDeviceId, ct: ct);
            }

            if (monitorRecast)
            {
                Volatile.Write(ref _recastMonitorReady, 1);
            }
        }
        catch
        {
            await StopAsync();

            throw;
        }
    }

    private void StartCasterStream(RadioNode node, AudioEngine audio, RecastPlaylist? playlist,
        CancellationToken ct)
    {
        if (playlist is not null)
        {
            RunBackground(() => BroadcastPlaylistAsync(playlist, ct),
                () => FinishPlaylistAsync(ct), error => FinishRecastFailureAsync(error, ct));

            return;
        }

        RunBackground(() => audio.CaptureAsync(
            frame => node.BroadcastAsync(frame, false, ct),
            samples => _recording.Current?.TryAppend(samples), ct));
    }

    private Task<RecastPlaylist> CreateRecastPlaylistAsync()
    {
        var mode = (RecastSourceKind)_viewModel.Caster.RecastSourceIndex;
        string? path = _viewModel.Caster.RecastPath?.Trim();

        // Preview and startup validation are independent of the current session.
        return Task.Run(() => RecastPlaylist.LoadForBroadcast(path, mode), CancellationToken.None);
    }

    private async Task OnBrowseRecastSource()
    {
        if (_browsingRecastSource || (IsTransitioning && !_startingLive))
        {
            return;
        }

        _browsingRecastSource = true;

        try
        {
            // A file picker is not a session transition. Do not disable the entire UI.
            var revision = _viewModel.Caster.RecastSourceRevision;
            string? path = await _host.PickAudioSourceAsync(
                (RecastSourceKind)_viewModel.Caster.RecastSourceIndex, "Choose an OpenWave recast source");

            if (path is not null && !_closing &&
                (_sessionKind is SessionKind.Idle or SessionKind.Live) &&
                (!IsTransitioning || _startingLive) && revision == _viewModel.Caster.RecastSourceRevision)
            {
                _viewModel.Caster.RecastPath = path;
            }
        }
        catch (Exception error)
        {
            _viewModel.ConnectionStatus = $"Error: {error.Message}";
        }
        finally
        {
            _browsingRecastSource = false;
        }
    }

    private async Task OnPreviewRecast()
    {
        var revision = _viewModel.Caster.RecastSourceRevision;
        string? path = _viewModel.Caster.RecastPath;
        bool IsCurrentSource() => !_closing && revision == _viewModel.Caster.RecastSourceRevision &&
            string.Equals(path, _viewModel.Caster.RecastPath, StringComparison.Ordinal);

        try
        {
            var playlist = await CreateRecastPlaylistAsync();

            if (!IsCurrentSource())
            {
                return;
            }

            if (playlist.Count == 0)
            {
                _viewModel.Caster.RecastQueueInfoText = "No audio files yet · RECAST will wait for audio.";

                return;
            }

            string preview = string.Join(" · ", playlist.Entries.Take(3)
                .Select(track => track.PlaylistTitle ?? Path.GetFileName(track.Path)));

            _viewModel.Caster.RecastQueueInfoText = $"{playlist.Count} audio track(s): {preview}{(playlist.Count > 3 ? " · …" : string.Empty)}";
        }
        catch (Exception error) when (error is IOException or InvalidDataException or ArgumentException or UnauthorizedAccessException or NotSupportedException)
        {
            if (IsCurrentSource())
            {
                _viewModel.Caster.RecastQueueInfoText = $"Playlist error: {error.Message}";
            }
        }
    }

    private Task BroadcastPlaylistAsync(RecastPlaylist playlist, CancellationToken ct)
        => RecastPlayback.RunAsync(playlist,
            () => Volatile.Read(ref _recastShuffleEnabled) != 0,
            () => Volatile.Read(ref _recastRepeatEnabled) != 0,
            new RecastPlaybackCallbacks(BroadcastTrackMetadataAsync,
                (samples, token) => BroadcastRecastFrameAsync(samples, false, token),
                StandbyStarted: BroadcastStandbyAsync,
                StandbyFrameReady: (samples, token) => BroadcastRecastFrameAsync(samples, true, token),
                Diagnostic: message => System.Diagnostics.Trace.TraceWarning(message)), ct);

    private async Task BroadcastStandbyAsync(string reason, CancellationToken ct)
    {
        await _node!.BroadcastTrackMetadataAsync(TrackMetadataWire.StandbyTitle, null, ct, isStandby: true);
        _host.Post(() =>
        {
            if (ct.IsCancellationRequested || _sessionKind != SessionKind.Recast)
            {
                return;
            }

            _viewModel.PlayingMode = "↻ RECAST · STANDBY";
            _viewModel.PlayingDetail = $"{reason} · broadcasting resumes automatically.";
            ShowStandbyTitle();
            _viewModel.ConnectionStatus = "Broadcasting · standby";
        });
    }

    private async Task BroadcastTrackMetadataAsync(RecastTrack track, AudioTrackInfo info,
        int position, int total, CancellationToken ct)
    {
        await _node!.BroadcastTrackMetadataAsync(info.Title, info.Artist, ct, info.Album);
        _host.Post(() =>
        {
            if (ct.IsCancellationRequested || _sessionKind != SessionKind.Recast)
            {
                return;
            }

            if (_viewModel.PlayingMode == "↻ RECAST · STANDBY")
            {
                _viewModel.ConnectionStatus = $"Broadcasting {GetStationName()} · UDP {_node.Port}";
            }

            _viewModel.PlayingMode = "↻ RECAST";
            _viewModel.PlayingTrackTitle = info.Title;
            _viewModel.PlayingTrackArtist = info.Artist ?? string.Empty;
            _viewModel.ShowPlayingTrackArtist = !string.IsNullOrWhiteSpace(info.Artist);

            var showAlbum = AudioTrackMetadataReader.ShouldDisplayAlbum(info.Title, info.Artist, info.Album);

            _viewModel.PlayingTrackAlbum = showAlbum ? $"Album: {info.Album}" : string.Empty;
            _viewModel.ShowPlayingTrackAlbum = showAlbum;
            _viewModel.ShowPlayingTrackPanel = true;
            _viewModel.PlayingDetail = $"Track {position} of {total}";
        });
    }

    private async Task BroadcastRecastFrameAsync(short[] samples, bool standby, CancellationToken ct)
    {
        var opus = _audio!.Encode(samples);

        await _node!.BroadcastAsync(opus, true, ct, isStandby: standby);

        if (Volatile.Read(ref _recastMonitorRequested) != 0)
        {
            if (Volatile.Read(ref _recastMonitorReady) != 0)
            {
                await _audio.RefreshPlaybackOutputAsync(ct);

                if (Volatile.Read(ref _recastMonitorRequested) != 0)
                {
                    _audio.Play(samples);
                }
            }
            else if (!ct.IsCancellationRequested &&
                     (_recastMonitorStartTask is null || _recastMonitorStartTask.IsCompleted))
            {
                // Opening a playback device can take time. Do it without holding up
                // signed Opus frames sent to listeners. A failed attempt can be retried.
                var audio = _audio;

                _recastMonitorStartTask = Task.Run(() => StartRecastMonitorAsync(audio, ct), ct);
            }
        }
    }

    private async Task StartRecastMonitorAsync(AudioEngine audio, CancellationToken ct)
    {
        try
        {
            await audio.StartAsync(capture: false, ct: ct);
            Volatile.Write(ref _recastMonitorReady, 1);
        }
        catch (Exception error)
        {
            // The local speaker must never determine whether the broadcast continues.
            if (ct.IsCancellationRequested || Volatile.Read(ref _recastMonitorRequested) == 0)
            {
                return;
            }

            Volatile.Write(ref _recastMonitorRequested, 0);
            _host.Post(() =>
            {
                if (ct.IsCancellationRequested || _sessionKind != SessionKind.Recast)
                {
                    return;
                }

                _viewModel.Caster.MonitorRecastLocally = false;
                _viewModel.Caster.RecastMonitorErrorText = $"Local playback unavailable: {error.Message}. RECAST is still broadcasting.";
                _viewModel.Caster.ShowRecastMonitorError = true;
            });
        }
    }

    private async Task StopRecastMonitorAsync()
    {
        // A local output device may still be opening when RECAST is stopped.
        // Wait before disposing the audio engine or starting a different session.
        if (_recastMonitorStartTask is { } monitorStart)
        {
            try
            {
                await monitorStart;
            }
            catch (OperationCanceledException) when (monitorStart.IsCanceled)
            {
                // Cancellation can prevent the queued monitor from starting.
            }

            _recastMonitorStartTask = null;
        }

        Volatile.Write(ref _recastMonitorReady, 0);
        Volatile.Write(ref _recastMonitorRequested, 0);
    }

    private async Task FinishRecastFailureAsync(Exception error, CancellationToken ct)
    {
        try
        {
            await WaitForTransitionAsync(ct);
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            return;
        }

        if (ct.IsCancellationRequested || _sessionKind != SessionKind.Recast)
        {
            return;
        }

        await GuardAsync(StopAsync);
        _viewModel.ConnectionStatus = $"Recast failed: {error.Message}";
    }

    private async Task FinishPlaylistAsync(CancellationToken ct)
    {
        // An in-flight session transition may finish as the last RECAST track ends.
        try
        {
            await WaitForTransitionAsync(ct);
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            return;
        }

        if (ct.IsCancellationRequested || _sessionKind != SessionKind.Recast)
        {
            return;
        }

        await GuardAsync(StopAsync);
        _viewModel.PlayingMode = "Recast complete";
        _viewModel.PlayingDetail = "The final track finished. Enable Repeat for continuous broadcasting.";
        _viewModel.ConnectionStatus = "Playlist completed · ready to connect";
    }

    private async Task<IPEndPoint?> ProbeCasterPublicEndpointAsync(CancellationToken ct)
    {
        string? stunHost = _network.StunHost;

        if (string.IsNullOrWhiteSpace(stunHost))
        {
            return null;
        }

        string server = $"{stunHost.Trim()}:{_network.StunPort}";
        var advertise = _network.AdvertiseStun;
        IPEndPoint? mappedEndpoint = null;

        SetStunIndicator(ConnectivityState.Pending, "Checking mapping",
            $"STUN server: {server}\nProbing the Caster UDP socket.");

        try
        {
            if (!_network.TryGetStunPort(out var stunPort))
            {
                throw new ArgumentException("OPENWAVE_STUN_PORT must be a valid UDP port between 1 and 65535.");
            }

            var mapped = await _node!.ProbePublicEndpointAsync(stunHost, stunPort, ct);

            if (mapped is null)
            {
                SetStunIndicator(ConnectivityState.Error, "Mapping unavailable",
                    $"STUN server: {server}\nNo public UDP mapping was returned.\nDirect internet reachability has not been verified.");

                return null;
            }

            System.Diagnostics.Trace.TraceInformation($"STUN public UDP mapping: {mapped}");

            // Only advertise a public mapping when the operator explicitly opts in.
            var useMapping = advertise && DirectoryRegistrationPolicy.IsPublicAddress(mapped.Address);

            if (useMapping)
            {
                mappedEndpoint = mapped;

                if (_persistentCasterSocket is not null)
                {
                    SetStunMapping(mapped);
                }
            }

            ShowCasterStunMapping(server, mapped, advertise, useMapping);
        }
        catch (Exception ex) when (ex is System.Net.Sockets.SocketException or
            TimeoutException or ArgumentException or InvalidOperationException)
        {
            System.Diagnostics.Trace.TraceWarning($"STUN probe failed: {ex.Message}");
            SetStunIndicator(ConnectivityState.Error, "Mapping unavailable",
                $"STUN server: {server}\nProbe failed: {ex.Message}");
        }

        return mappedEndpoint;
    }

    private void ShowCasterStunMapping(string server, IPEndPoint mapped, bool advertise, bool useMapping)
    {
        var (state, label, detail) = (advertise, useMapping) switch
        {
            (true, true) => (ConnectivityState.Success, "Mapping advertised",
                "Selected for the Caster invitation and directory registration (if enabled)."),
            (true, false) => (ConnectivityState.Error, "Mapping not public",
                "Not advertised because the STUN address is not publicly routable."),
            _ => (ConnectivityState.Info, "Mapping discovered",
                "Advertisement disabled (OPENWAVE_STUN_ADVERTISE is not 1).")
        };

        SetStunIndicator(state, label,
            $"STUN server: {server}\nObserved public UDP mapping: {mapped}\n{detail}\n" +
            "STUN does not prove that external listeners can reach this mapping.");
    }

    private void StartReverseUplink(CancellationToken ct)
    {
        // Reverse uplink is opt-in and independent of STUN/direct listeners.
        // It runs throughout the live/recast session without delaying audio startup.
        string? reverseHost = _network.ReverseUplinkHost;

        if (!string.IsNullOrWhiteSpace(reverseHost))
        {
            string configuredReversePort = _network.ReverseUplinkPort
                ?? RadioNodeLimits.DefaultRelayPort.ToString(System.Globalization.CultureInfo.InvariantCulture);

            if (int.TryParse(configuredReversePort, out var reversePort) &&
                reversePort is >= 1 and <= 65535)
            {
                var casterNode = _node!;
                string targetHost = reverseHost.Trim();

                _reverseUplinkTarget = $"{targetHost}:{reversePort}";
                SetReverseUplinkIndicator(ConnectivityState.Pending, "Connecting to relay",
                    $"Relay: {_reverseUplinkTarget}\nWaiting for the authenticated reverse uplink handshake.");
                RunBackground(() => casterNode.RunReverseUplinkAsync(targetHost, reversePort, ct));
            }
            else
            {
                System.Diagnostics.Trace.TraceWarning(
                    "OPENWAVE_REVERSE_UPLINK_PORT must be a valid UDP port between 1 and 65535.");
                SetReverseUplinkIndicator(ConnectivityState.Error, "Configuration error",
                    $"Relay: {reverseHost.Trim()}:{configuredReversePort}\n" +
                    "OPENWAVE_REVERSE_UPLINK_PORT must be between 1 and 65535.");
            }
        }
    }
}
