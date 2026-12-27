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

using OpenWave.Audio.Playback;
using OpenWave.Desktop.Infrastructure;
using OpenWave.Desktop.Playback;
using OpenWave.Media.Files;
using OpenWave.Media.Playback;
using OpenWave.Network.Directory;
using OpenWave.Protocol.Identity;
using OpenWave.Protocol.Wire;

namespace OpenWave.Desktop.Services;

internal sealed partial class DesktopSessionCoordinator
{
    private bool _tunerWasConnected;
    private Task? _directoryCandidateTask;

    private void OnShowTuner() => ShowView(_viewModel.Tuner);

    private async Task OnJoin()
        => await GuardAsync(async () =>
        {
            if (!StationInvite.TryParse(_viewModel.Tuner.Invitation, out var invite) || invite is null)
            {
                throw new FormatException("Invalid openwave:// invitation link.");
            }

            await BeginTunerAsync(invite, "Invited station");
        });

    private async Task BeginTunerAsync(StationInvite invite, string name,
        IReadOnlyList<StationInvite>? alternativeEndpoints = null,
        string? discoveredDirectory = null, bool useDirectoryCandidates = false)
    {
        EnsureNotBroadcasting();
        await StopAsync();
        SetActiveFavoriteStation(invite, discoveredDirectory);
        _session = new CancellationTokenSource();

        var ct = _session.Token;

        _tunerWasConnected = false;
        Interlocked.Exchange(ref _lastVerifiedAudioUtcTicks, 0);
        Interlocked.Exchange(ref _lastPlayoutUtcTicks, 0);
        _playoutCounters.Reset();
        Interlocked.Exchange(ref _lastAnnouncedAudioMode, 0);
        _viewModel.PlayingMode = "Connecting…";
        _viewModel.PlayingDetail = "Waiting for verified audio from the station.";
        _viewModel.ConnectionStatus = "Tuning in · waiting for signed audio";
        _node = CreateTunerRelayNode(invite, name);
        _node.Diagnostic += SetNetworkStatus;
        _jitter = new AdaptiveJitterBuffer();
        _node.AudioReceived += HandleAudioFrame;
        _node.Start();
        await _tunerRelay!.InitializeAsync(ct);

        var directory = useDirectoryCandidates ? CreateDirectoryClient(discoveredDirectory) : null;
        var candidates = directory is null ? null : new DirectoryCandidateRefreshService(_node, directory, invite,
            (heading, detail) => ReportDirectoryCandidateWarning($"{heading}{detail}", ct),
            (heading, detail) => System.Diagnostics.Trace.TraceInformation($"{heading}{detail}"));

        if (candidates is not null)
        {
            await candidates.RefreshInitialAsync(ct);
        }

        // Directory-sourced alternatives expire unless observed again. LAN and saved alternatives remain available.
        await _node.JoinAsync(invite, ct, alternativeEndpoints, retainAlternatives: directory is null);
        _tunerWasConnected = _node.Status.Connected;

        if (candidates is not null)
        {
            _directoryCandidateTask = RunDirectoryCandidatesAsync(candidates, ct);
        }

        _audio = _createAudioEngine();

        try
        {
            await _audio.StartAsync(capture: false, ct: ct);
        }
        catch
        {
            await StopAsync();

            throw;
        }

        InitializeSessionRecording(name, invite.StationId, caster: false);

        if (_viewModel.Tuner.RecordingEnabled == true)
        {
            StartSessionRecording(caster: false, recast: false);
        }

        RunBackground(() => _audio.PlayBufferedAsync(_jitter,
            RecordAndAnalyzePlayback, ct,
            kind =>
            {
                _playoutCounters.Record(kind);
                Interlocked.Exchange(ref _lastPlayoutUtcTicks, DateTime.UtcNow.Ticks);
            }));
        SetSessionKind(SessionKind.Listening);
        StartTunerRelay(ct);
        StartSpectrum();
        RefreshListeningState();
        LockNavigation(_viewModel.Tuner);
    }

    private void EnsureNotBroadcasting()
    {
        if (_node?.IsCaster != true)
        {
            return;
        }

        throw new InvalidOperationException(
            "This window is still broadcasting. To monitor the network stream, " +
            "open a second OpenWave instance and paste the invite there. " +
            "Alternatively, stop the broadcast before joining another station.");
    }

    private void HandleAudioFrame(AudioFrame frame)
    {
        _jitter?.Push(frame);
        Interlocked.Exchange(ref _lastVerifiedAudioUtcTicks, DateTime.UtcNow.Ticks);
        _recording.Current?.SetWasRecast(frame.IsRecast);

        var mode = frame.IsRecast ? 2 : 1;

        if (Interlocked.Exchange(ref _lastAnnouncedAudioMode, mode) == mode)
        {
            return;
        }

        _host.Post(() =>
        {
            if (_sessionKind != SessionKind.Listening)
            {
                return;
            }

            RefreshListeningState();
        });
    }

    private void RefreshListeningState()
    {
        if (_sessionKind != SessionKind.Listening || _node is null)
        {
            return;
        }

        var status = _node.Status;

        if (status.Connected)
        {
            _tunerWasConnected = true;
        }

        var playout = _playoutCounters.Snapshot();
        var health = PlaybackHealthEvaluator.Evaluate(status.Connected,
            status.AudioPackets,
            Interlocked.Read(ref _lastVerifiedAudioUtcTicks),
            Interlocked.Read(ref _lastPlayoutUtcTicks), DateTime.UtcNow.Ticks);

        if (health != PlaybackHealth.Playing)
        {
            ResetSpectrum();
        }

        if (health == PlaybackHealth.Playing && Volatile.Read(ref _playoutStandby) != 0)
        {
            ShowRemoteStandby();

            return;
        }

        RefreshRemoteTrack(health);

        switch (health)
        {
            case PlaybackHealth.Disconnected:
                ShowDisconnectedState(status.RetryBackoffActive);
                break;
            case PlaybackHealth.WaitingForFirstFrame:
                _viewModel.PlayingMode = "Connected · awaiting first packet";
                _viewModel.PlayingDetail = "No signed audio has arrived from this station yet.";
                _viewModel.ConnectionStatus = "Peer connected · awaiting first verified frame";
                SetBadge("CONNECTED · AWAITING AUDIO", SessionBadgeState.Connecting);
                break;
            case PlaybackHealth.Buffering:
                _viewModel.PlayingMode = "Connected · buffering audio";
                _viewModel.PlayingDetail = $"Verified frames arriving · {_jitter?.BufferedFrames ?? 0} queued, and " +
                    "waiting for the playback buffer to start.";
                _viewModel.ConnectionStatus = $"Connected · {status.AudioPackets:N0} verified frames received";
                SetBadge("CONNECTED · BUFFERING", SessionBadgeState.Connecting);
                break;
            case PlaybackHealth.Playing:
                _viewModel.PlayingMode = Volatile.Read(ref _lastAnnouncedAudioMode) == 2
                    ? "↻ RECAST · PLAYING" : "● LIVE · PLAYING";
                _viewModel.PlayingDetail = $"Verified packets: {status.AudioPackets:N0} · " +
                    $"Played: {playout.PlayedFrames:N0} · Concealed: {playout.ConcealedFrames:N0}";
                _viewModel.ConnectionStatus = "Connected · receiving verified audio and playing";
                SetBadge("CONNECTED · PLAYING", SessionBadgeState.Connected);
                break;
            case PlaybackHealth.Stalled:
                _viewModel.PlayingMode = "Connected · audio stalled";
                _viewModel.PlayingDetail = "No verified audio received recently. Awaiting new packets or upstream recovery.";
                _viewModel.ConnectionStatus = "Peer connected · verified audio stream interrupted";
                SetBadge("CONNECTED · AUDIO STALLED", SessionBadgeState.Connecting);
                break;
        }
    }

    private void ShowDisconnectedState(bool retryBackoffActive)
    {
        _viewModel.PlayingMode = _tunerWasConnected ? "Reconnecting…" : "Connecting…";
        _viewModel.PlayingDetail = retryBackoffActive
            ? "Station unavailable · automatic retries continuing at reduced frequency."
            : "Searching for a reachable upstream peer.";
        _viewModel.ConnectionStatus = _tunerWasConnected
            ? "Upstream disconnected · attempting failover"
            : "No reachable upstream yet · connecting automatically";
        SetBadge(_tunerWasConnected ? "RECONNECTING" : "CONNECTING", SessionBadgeState.Connecting);
    }

    private void ShowStandbyTitle()
    {
        _viewModel.PlayingTrackTitle = TrackMetadataWire.StandbyTitle;
        _viewModel.PlayingTrackArtist = string.Empty;
        _viewModel.PlayingTrackAlbum = string.Empty;
        _viewModel.ShowPlayingTrackArtist = false;
        _viewModel.ShowPlayingTrackAlbum = false;
        _viewModel.ShowPlayingTrackPanel = true;
    }

    private void ShowRemoteStandby()
    {
        ShowStandbyTitle();
        _viewModel.PlayingMode = "↻ RECAST";
        _viewModel.PlayingDetail = "The station is currently in standby. Playback will resume automatically.";
        _viewModel.ConnectionStatus = $"Connected · station in standby{(_recording.Current is null ? string.Empty : " · recording paused")}";
        SetBadge("CONNECTED · STANDBY", SessionBadgeState.Connected);
    }

    private void RefreshRemoteTrack(PlaybackHealth health)
    {
        var metadata = health == PlaybackHealth.Playing &&
            Volatile.Read(ref _lastAnnouncedAudioMode) == 2 ? _node?.CurrentTrackMetadata : null;

        _viewModel.ShowPlayingTrackPanel = metadata is { IsStandby: false };

        if (metadata is not { IsStandby: false } track)
        {
            return;
        }

        _viewModel.PlayingTrackTitle = track.Title;
        _viewModel.PlayingTrackArtist = track.Artist ?? string.Empty;
        _viewModel.ShowPlayingTrackArtist = !string.IsNullOrWhiteSpace(track.Artist);

        var showAlbum = AudioTrackMetadataReader.ShouldDisplayAlbum(track.Title, track.Artist, track.Album);

        _viewModel.PlayingTrackAlbum = showAlbum ? $"Album: {track.Album}" : string.Empty;
        _viewModel.ShowPlayingTrackAlbum = showAlbum;
    }

    private void ReportDirectoryCandidateWarning(string message, CancellationToken ct)
    {
        System.Diagnostics.Trace.TraceWarning(message);
        _host.Post(() =>
        {
            if (!ct.IsCancellationRequested)
            {
                _viewModel.ConnectionStatus = message;
            }
        });
    }

    private async Task RunDirectoryCandidatesAsync(DirectoryCandidateRefreshService candidates, CancellationToken ct)
    {
        try
        {
            // Handle cancellation here even if it happens before the worker starts.
            await Task.Run(() => candidates.RunAsync(ct), ct).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            // Expected cancellation of directory candidate discovery.
        }
        catch (Exception error)
        {
            ReportDirectoryCandidateWarning($"Directory candidate discovery stopped: {error.Message}", ct);
        }
    }

    private async Task StopDirectoryCandidatesAsync()
    {
        if (_directoryCandidateTask is not { } worker)
        {
            return;
        }

        _directoryCandidateTask = null;
        await worker;
    }

    private bool _browsingLocalSource;

    private async Task OnBrowseLocalSource()
    {
        if (_browsingLocalSource || IsTransitioning)
        {
            return;
        }

        _browsingLocalSource = true;

        try
        {
            // Picking a file does not require locking unrelated session controls.
            var revision = _viewModel.Tuner.LocalSourceRevision;
            string? path = await _host.PickAudioSourceAsync(
                (RecastSourceKind)_viewModel.Tuner.LocalSourceIndex, "Choose an OpenWave local playback source");

            if (path is not null && !_closing && _sessionKind == SessionKind.Idle && !IsTransitioning &&
                revision == _viewModel.Tuner.LocalSourceRevision)
            {
                _viewModel.Tuner.LocalFilePath = path;
            }
        }
        catch (Exception error)
        {
            _viewModel.ConnectionStatus = $"Error: {error.Message}";
        }
        finally
        {
            _browsingLocalSource = false;
        }
    }

    private bool _startingLocalPlayback;

    private async Task OnPlayLocal()
    {
        if (IsTransitioning)
        {
            return;
        }

        // Keep station joining and future recording preferences enabled during
        // offline-player startup, before GuardAsync changes the UI state.
        _startingLocalPlayback = true;

        try
        {
            await GuardAsync(async () =>
            {
                // Capture the path on the dispatcher thread, not inside Task.Run.
                string? path = _viewModel.Tuner.LocalFilePath?.Trim();
                var mode = (RecastSourceKind)_viewModel.Tuner.LocalSourceIndex;

                // Validate the new playlist before replacing the current session.
                var playlist = await Task.Run(() => RecastPlaylist.Load(path, mode), CancellationToken.None);

                await EnsureFfmpegAvailableAsync();

                if (_closing)
                {
                    return;
                }

                Volatile.Write(ref _localShuffleEnabled, _viewModel.Tuner.ShuffleLocal == true ? 1 : 0);
                Volatile.Write(ref _localRepeatEnabled, _viewModel.Tuner.RepeatLocal == true ? 1 : 0);
                await StopAsync();
                _session = new CancellationTokenSource();

                var ct = _session.Token;

                _audio = _createAudioEngine();
                await _audio.StartAsync(false, ct: ct);
                _viewModel.PlayingMode = "OFFLINE RECORDING";
                _viewModel.PlayingDetail = $"{playlist.Count} local audio track(s) queued.";
                _viewModel.ConnectionStatus = "Playing locally · no network station";
                SetSessionKind(SessionKind.LocalPlayback);
                LockNavigation(_viewModel.Tuner);
                StartSpectrum();
                RunBackground(() => PlayLocalPlaylistAsync(playlist, ct));
            });
        }
        finally
        {
            _startingLocalPlayback = false;
            UpdateSessionUi();
        }
    }

    private async Task PlayLocalPlaylistAsync(RecastPlaylist playlist, CancellationToken ct)
    {
        try
        {
            await RecastPlayback.RunAsync(playlist,
                () => Volatile.Read(ref _localShuffleEnabled) != 0,
                () => Volatile.Read(ref _localRepeatEnabled) != 0,
                new RecastPlaybackCallbacks(ShowLocalTrackAsync, PlayLocalFrameAsync,
                    StandbyStarted: ShowLocalStandbyAsync,
                    Diagnostic: message => System.Diagnostics.Trace.TraceWarning(message)), ct);

            if (!ct.IsCancellationRequested)
            {
                await _host.InvokeAsync(() =>
                {
                    if (ct.IsCancellationRequested || _sessionKind != SessionKind.LocalPlayback)
                    {
                        return;
                    }

                    _viewModel.ConnectionStatus = "Local playback finished. Stop to close the session.";
                    SetBadge("PLAYBACK FINISHED", SessionBadgeState.Ready);
                });
            }
        }
        finally
        {
            await _host.InvokeAsync(StopSpectrum);
        }
    }

    private Task ShowLocalTrackAsync(
        RecastTrack track,
        AudioTrackInfo info,
        int position,
        int total,
        CancellationToken ct)
    {
        _host.Post(() =>
        {
            if (ct.IsCancellationRequested || _sessionKind != SessionKind.LocalPlayback)
            {
                return;
            }

            _viewModel.PlayingMode = total == 1 ? "OFFLINE RECORDING" : $"OFFLINE RECORDING · {position}/{total}";
            _viewModel.PlayingTrackTitle = info.Title;
            _viewModel.PlayingTrackArtist = info.Artist ?? string.Empty;
            _viewModel.ShowPlayingTrackArtist = !string.IsNullOrWhiteSpace(info.Artist);

            var showAlbum = AudioTrackMetadataReader.ShouldDisplayAlbum(info.Title, info.Artist, info.Album);

            _viewModel.PlayingTrackAlbum = showAlbum ? $"Album: {info.Album}" : string.Empty;
            _viewModel.ShowPlayingTrackAlbum = showAlbum;
            _viewModel.ShowPlayingTrackPanel = true;
            _viewModel.PlayingDetail = $"Local file · Track {position} of {total}";
            _viewModel.ConnectionStatus = "Playing locally · no network station";
            SetBadge("PLAYING LOCALLY", SessionBadgeState.LocalPlayback);
        });

        return Task.CompletedTask;
    }

    private Task ShowLocalStandbyAsync(string reason, CancellationToken ct)
    {
        _host.Post(() =>
        {
            if (ct.IsCancellationRequested || _sessionKind != SessionKind.LocalPlayback)
            {
                return;
            }

            ShowStandbyTitle();
            _viewModel.PlayingMode = "OFFLINE RECORDING · WAITING";
            _viewModel.PlayingDetail = "Waiting for playable audio in the selected folder.";
            _viewModel.ConnectionStatus = "Local playback paused · no network station";
            SetBadge("PLAYBACK WAITING", SessionBadgeState.LocalPlayback);
            ResetSpectrum();
        });

        return Task.CompletedTask;
    }

    private async Task PlayLocalFrameAsync(short[] samples, CancellationToken ct)
    {
        await _audio!.RefreshPlaybackOutputAsync(ct);
        _audio.Play(samples);
        _spectrumAnalyzer.AppendSamples(samples);
    }
}
