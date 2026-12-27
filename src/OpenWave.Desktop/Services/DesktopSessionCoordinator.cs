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

using OpenWave.Audio;
using OpenWave.Audio.Capture;
using OpenWave.Audio.Playback;
using OpenWave.Desktop.Infrastructure;
using OpenWave.Desktop.Models;
using OpenWave.Desktop.ViewModels;
using OpenWave.Media.FFmpeg;
using OpenWave.Media.Files;
using OpenWave.Network.Directory;
using OpenWave.Network.Nodes;
using OpenWave.Persistence;
using OpenWave.Persistence.Infrastructure;
using OpenWave.Protocol.Identity;
using OpenWave.Recording;

namespace OpenWave.Desktop.Services;

internal sealed partial class DesktopSessionCoordinator
{
    private enum SessionKind
    {
        Idle, Live, Recast, Listening, LocalPlayback
    }

    private readonly MainWindowViewModel _viewModel;
    private readonly StationIdentityStore _identityStore;
    private readonly DesktopPreferencesStore _preferencesStore;
    private readonly string _recordingsDirectory;
    private readonly Func<Task<IReadOnlyList<AudioInputDevice>>> _getInputDevices;
    private DesktopPreferences _preferences = new();
    private readonly AdvertisedHostPreference _stationAdvertisedHost = new();
    private SessionKind _sessionKind;
    private readonly SessionTransitionGate _transitions = new();
    // Checkbox state is published to playback workers without accessing Avalonia controls off-thread.
    private int _recastShuffleEnabled;
    private int _recastRepeatEnabled;
    private int _localShuffleEnabled;
    private int _localRepeatEnabled;
    private long _lastVerifiedAudioUtcTicks;
    private long _lastPlayoutUtcTicks;
    private readonly PlayoutCounters _playoutCounters = new();
    private int _lastAnnouncedAudioMode;
    private int _playoutStandby;
    private CancellationTokenSource? _session;
    private StationIdentity? _identity;
    private RadioNode? _node;
    private readonly DesktopSessionNetwork _network;
    private readonly Func<AudioEngine> _createAudioEngine;
    private AudioEngine? _audio;
    private AdaptiveJitterBuffer? _jitter;
    private readonly SessionRecordingService _recording = new();
    private readonly Dictionary<string, int> _casterRecordingQualities = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, int> _listenerRecordingQualities = new(StringComparer.OrdinalIgnoreCase);
    private readonly List<Task> _background = [];
    private ISessionTimer? _timer;
    private bool _closing;
    private bool _systemFfmpegWarningShown;
    private WorkspaceViewModel? _lockedView;
    private readonly IDesktopSessionHost _host;
    private DesktopPreferencesLoadWarning? _preferencesLoadWarning;
    private static readonly HttpClient SharedHttp = new() { Timeout = TimeSpan.FromSeconds(5) };

    internal sealed record SessionStorage(StationIdentityStore Identity, DesktopPreferencesStore Preferences,
        FavoriteStationStore Favorites, string RecordingsDirectory);

    internal DesktopSessionCoordinator(MainWindowViewModel viewModel, IDesktopSessionHost host)
        : this(viewModel, host, new SessionStorage(new StationIdentityStore(), new DesktopPreferencesStore(),
            new FavoriteStationStore(), ApplicationPaths.DesktopRecordingsDirectory), AudioEngine.GetInputDevicesAsync)
    {
        // Use the current user's stores and audio backend.
    }

    internal DesktopSessionCoordinator(MainWindowViewModel viewModel, IDesktopSessionHost host, SessionStorage storage,
        Func<Task<IReadOnlyList<AudioInputDevice>>> getInputDevices,
        Func<AudioEngine>? createAudioEngine = null, DesktopSessionNetwork? network = null)
    {
        _identityStore = storage.Identity;
        _preferencesStore = storage.Preferences;
        _favoriteStore = storage.Favorites;
        _recordingsDirectory = storage.RecordingsDirectory;
        _getInputDevices = getInputDevices;
        _createAudioEngine = createAudioEngine ?? (() => new AudioEngine());
        _network = network ?? DesktopSessionNetwork.FromEnvironment();
        _viewModel = viewModel;
        _host = host;
        InitializeViewCommands();
    }

    internal void Initialize()
    {
        InitializeSpectrum();
        InitializeMicrophoneMeter();
        InitializeSessionBindings();
        RefreshStationBrowsePage();
        InitializeFavorites();
        AudioRecorder.CleanupStaleRecordingMetadataFiles(_recordingsDirectory);
        _preferences = _preferencesStore.Load(out _preferencesLoadWarning);
        RestoreRelayPreferences();
        RestoreCasterBroadcastPreferences();
        // Source indexes are validated before restoring selections from existing settings.
        _viewModel.Caster.RecastSourceIndex = _preferences.RecastSourceIndex is >= 0 and <= 2
            ? _preferences.RecastSourceIndex : 0;
        _viewModel.Caster.RecastPath = _preferences.RecastSourcePath;
        _viewModel.Caster.ShuffleRecast = _preferences.ShuffleRecast;
        _viewModel.Caster.RepeatRecast = _preferences.RepeatRecast;
        _viewModel.Caster.MonitorRecastLocally = _preferences.MonitorRecastLocally;
        _viewModel.Caster.RecordingEnabled = _preferences.CasterRecordEnabled;
        _viewModel.Tuner.LocalSourceIndex = _preferences.LocalPlaybackSourceIndex is >= 0 and <= 2
            ? _preferences.LocalPlaybackSourceIndex : 0;
        _viewModel.Tuner.LocalFilePath = _preferences.LocalPlaybackSourcePath;
        _viewModel.Tuner.ShuffleLocal = _preferences.ShuffleLocalPlayback;
        _viewModel.Tuner.RepeatLocal = _preferences.RepeatLocalPlayback;
        _viewModel.Tuner.RecordingEnabled = _preferences.TunerRecordEnabled;
        _viewModel.Favorites.IncludeLanScan = _preferences.FavoritesIncludeLanScan;
        _viewModel.Discover.PageSizeIndex = _preferences.DiscoverPageSizeIndex is >= 0 and <= 2
            ? _preferences.DiscoverPageSizeIndex : 1;
        RestoreMicrophoneNoiseGatePreferences();
        RestoreMicrophoneNoiseSuppressionPreferences();
        InitializeCasterInputDevices();
        _viewModel.Caster.RecordingFormatIndex = AudioRecordingFormats.NormalizeRecordingIndex(
            _preferences.CasterRecordingFormatIndex);
        _viewModel.Tuner.RecordingFormatIndex = AudioRecordingFormats.NormalizeRecordingIndex(
            _preferences.TunerRecordingFormatIndex);
        InitializeRecordingQualitySelectors();

        // Restore the last visualizer before the user first opens Tuner.
        var savedStyle = _preferences.AudioVisualizationStyle;

        _viewModel.Tuner.VisualizationIndex = savedStyle is >= 0 and <= 3 ? savedStyle : 0;
        _viewModel.Station.StationName = _preferences.StationName;
        _viewModel.Discover.DirectoryUrl = _preferences.DirectoryUrl;
        _viewModel.Station.RegistrationDirectoryUrl = _preferences.RegistrationDirectoryUrl;
        _viewModel.Station.RegisterInDirectory = _preferences.RegisterInDirectory;
        _viewModel.Station.PropertyChanged += (_, change) =>
        {
            if (change.PropertyName == nameof(StationViewModel.RegistrationDirectoryUrl))
            {
                OnRegistrationUrlChanged();
            }
            else if (change.PropertyName is nameof(StationViewModel.RegisterInDirectory) or
                nameof(StationViewModel.RegisterTunerRelays))
            {
                OnRegistrationSettingsChanged();
            }
        };
        OnRegistrationUrlChanged();
        _host.ApplyStartupWindowMode(_preferences.StartupWindowMode);
        _stationAdvertisedHost.Restore(_preferences.AdvertisedHostOverride,
            value => _viewModel.Station.AdvertisedHost = value);
        // Subscribe before the invitation is generated so every endpoint change updates sharing.
        InitializeStationShare();
        RefreshInvitePreview();
        UpdateSessionUi();
        _timer = _host.CreateTimer(TimeSpan.FromSeconds(1), SessionDispatchPriority.Background,
            RefreshStats);
        _timer.Start();
    }

    private void InitializeSessionBindings()
    {
        _viewModel.Discover.Stations = _visibleStationItems;
        _viewModel.Discover.PropertyChanged += (_, change) =>
        {
            switch (change.PropertyName)
            {
                case nameof(DiscoverViewModel.SelectedStation):
                    UpdateDiscoverSelectionUi();
                    break;
                case nameof(DiscoverViewModel.SearchText):
                    OnStationSearchChanged();
                    break;
                case nameof(DiscoverViewModel.DirectoryUrl):
                    OnDirectoryUrlChanged();
                    break;
                case nameof(DiscoverViewModel.PageSizeIndex):
                    OnStationPageSizeChanged();
                    break;
            }
        };
        _viewModel.Station.PropertyChanged += (_, change) =>
        {
            if (change.PropertyName == nameof(StationViewModel.AdvertisedHost))
            {
                OnAdvertisedHostChanged();
            }
        };
        _viewModel.Tuner.PropertyChanged += (_, change) =>
        {
            if (change.PropertyName == nameof(TunerViewModel.Invitation))
            {
                UpdateTunerFavoriteStar();
            }
        };
    }

    internal bool IsClosing => _closing;
    private bool IsTransitioning => _transitions.IsActive;

    internal void OnOpened()
    {
        if (_preferencesLoadWarning is { } warning)
        {
            ShowNotification(warning.Title, warning.Message, SessionNotificationKind.Warning);
        }

        InitializeCasterPortOwnership();
        InitializeProtocolActivation();
    }

    internal bool BeginClose()
    {
        if (_closing)
        {
            return false;
        }

        _closing = true;

        return true;
    }

    private void ShowNotification(string title, string message, SessionNotificationKind kind)
        => _host.ShowNotification(title, message, kind);

    private async Task EnsureFfmpegAvailableAsync()
    {
        await AudioFileReader.EnsureAvailableAsync(CancellationToken.None);
        WarnIfUsingSystemFfmpeg();
    }

    private void WarnIfUsingSystemFfmpeg()
    {
        if (_closing || _systemFfmpegWarningShown || !FfmpegRuntime.UsesSystemFfmpeg)
        {
            return;
        }

        _systemFfmpegWarningShown = true;
        ShowNotification("Using system FFmpeg",
            "The openwave-ffmpeg build was not found. Format support and audio quality may vary by version.",
            SessionNotificationKind.Warning);
    }

    private static Task CancelAsync(CancellationTokenSource? source)
        => source?.CancelAsync() ?? Task.CompletedTask;

    internal async Task ShutdownAsync(string startupMode)
    {
        _timer?.Stop();

        var cancellation = Task.WhenAll(CancelAsync(_portMonitorCancellation),
            CancelAsync(_scanCancellation), CancelAsync(_favoriteRefreshCancellation));

        CancelDirectoryBrowse();
        await cancellation;

        try
        {
            _preferences.StartupWindowMode = startupMode;
            _preferences.StationName = _viewModel.Station.StationName?.Trim() ?? string.Empty;
            _preferences.DirectoryUrl = _viewModel.Discover.DirectoryUrl?.Trim() ?? string.Empty;
            _preferences.RegistrationDirectoryUrl = _viewModel.Station.RegistrationDirectoryUrl?.Trim() ?? string.Empty;
            _preferences.RegisterInDirectory = _viewModel.Station.RegisterInDirectory == true;
            SaveRelayPreferences();
            SaveCasterBroadcastPreferences();
            _preferences.AdvertisedHostOverride = _stationAdvertisedHost.GetOverride(_viewModel.Station.AdvertisedHost);
            _preferences.RecastSourceIndex = _viewModel.Caster.RecastSourceIndex;
            _preferences.RecastSourcePath = _viewModel.Caster.RecastPath ?? string.Empty;
            _preferences.ShuffleRecast = _viewModel.Caster.ShuffleRecast == true;
            _preferences.RepeatRecast = _viewModel.Caster.RepeatRecast == true;
            _preferences.MonitorRecastLocally = _viewModel.Caster.MonitorRecastLocally == true;
            _preferences.CasterRecordEnabled = _viewModel.Caster.RecordingEnabled == true;
            _preferences.LocalPlaybackSourceIndex = _viewModel.Tuner.LocalSourceIndex;
            _preferences.LocalPlaybackSourcePath = _viewModel.Tuner.LocalFilePath ?? string.Empty;
            _preferences.ShuffleLocalPlayback = _viewModel.Tuner.ShuffleLocal == true;
            _preferences.RepeatLocalPlayback = _viewModel.Tuner.RepeatLocal == true;
            _preferences.TunerRecordEnabled = _viewModel.Tuner.RecordingEnabled == true;
            _preferences.FavoritesIncludeLanScan = _viewModel.Favorites.IncludeLanScan == true;
            _preferences.DiscoverPageSizeIndex = _viewModel.Discover.PageSizeIndex;
            _preferences.CasterRecordingFormatIndex = _viewModel.Caster.RecordingFormatIndex;
            _preferences.TunerRecordingFormatIndex = _viewModel.Tuner.RecordingFormatIndex;
            _preferences.CasterRecordingQualities = new(_casterRecordingQualities, StringComparer.OrdinalIgnoreCase);
            _preferences.TunerRecordingQualities = new(_listenerRecordingQualities, StringComparer.OrdinalIgnoreCase);

            var selectedStyle = _viewModel.Tuner.VisualizationIndex;

            _preferences.AudioVisualizationStyle = selectedStyle is >= 0 and <= 3 ? selectedStyle : 0;
            _preferences.AudioInputDeviceId = _preferredCasterInputDeviceId;
            _preferencesStore.Save(_preferences);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            System.Diagnostics.Trace.TraceWarning($"Settings were not saved: {error.Message}");
        }

        try
        {
            await StopAsync();
        }
        catch (Exception error)
        {
            System.Diagnostics.Trace.TraceError($"Close failed: {error}");
        }

        await ShutdownCasterSocketAsync();
        await ShutdownProtocolActivationAsync();
    }

    // Browse and discover stations without interrupting network or local Tuner playback.
    private bool DiscoverAvailableDuringTunerSession =>
        _sessionKind is SessionKind.Listening or SessionKind.LocalPlayback;

    private void ShowView(WorkspaceViewModel view)
    {
        // Caster keeps Discover locked. Tuner can browse without stopping playback.
        if (_lockedView is not null && !ReferenceEquals(_lockedView, view) &&
            !ReferenceEquals(_viewModel.Station, view) && !ReferenceEquals(_viewModel.Favorites, view) &&
            !(ReferenceEquals(_viewModel.Discover, view) && DiscoverAvailableDuringTunerSession) &&
            !ReferenceEquals(_viewModel.Settings, view) && !ReferenceEquals(_viewModel.About, view))
        {
            return;
        }

        var viewChanged = !view.IsVisible;

        if (viewChanged)
        {
            _host.ResetWorkspaceScroll();
        }

        // ViewModels own screen visibility. The host handles only scroll behavior.
        _viewModel.Select(view);

        // All workspaces share one scroll viewer. Reset only when changing views.
        // LockNavigation also calls ShowView when starting a session in the current view.
        if (viewChanged)
        {
            _host.ScrollWorkspaceHome();
        }
    }

    private void ApplyCasterNavigationAvailability()
    {
        _viewModel.CanNavCaster = CanOpenCaster(_casterPortUnavailable,
            _lockedView is not null, ReferenceEquals(_lockedView, _viewModel.Caster));
    }

    // Port ownership must not override session navigation locks.
    internal static bool CanOpenCaster(bool portUnavailable, bool sessionLocked, bool casterSession)
        => !portUnavailable && (!sessionLocked || casterSession);

    private void LockNavigation(WorkspaceViewModel view)
    {
        ShowView(view);
        _lockedView = view;
        _viewModel.CanNavStation = true;
        ApplyCasterNavigationAvailability();
        _viewModel.CanNavTuner = ReferenceEquals(view, _viewModel.Tuner);
        _viewModel.CanNavFavorites = true;
        _viewModel.CanNavDiscover = ReferenceEquals(view, _viewModel.Discover) || DiscoverAvailableDuringTunerSession;
        _viewModel.CanNavSettings = true;
        _viewModel.CanNavAbout = true;
        _viewModel.IsNavigationHintVisible = true;
    }

    private void UnlockNavigation()
    {
        _lockedView = null;
        _viewModel.CanNavStation = true;
        ApplyCasterNavigationAvailability();
        _viewModel.CanNavTuner = true;
        _viewModel.CanNavFavorites = true;
        _viewModel.CanNavDiscover = true;
        _viewModel.CanNavSettings = true;
        _viewModel.CanNavAbout = true;
        _viewModel.IsNavigationHintVisible = false;
    }

    private static DirectoryClient? CreateDirectoryClient(string? text)
    {
        var uri = RegistrationDirectorySettings.Parse(text);

        return uri is null ? null : new DirectoryClient(SharedHttp, uri);
    }

    private AudioRecorder StartRecording(string name, Guid id, RecordingSource source,
        bool recast, int formatIndex, int qualityIndex)
    {
        var (recorder, description) = SessionRecordingService.Start(_recordingsDirectory, name, id, source, recast,
            formatIndex, qualityIndex);
        _viewModel.ConnectionStatus = description;

        return recorder;
    }

    private void SetNetworkStatus(string value)
        => _host.Post(() => _viewModel.ConnectionStatus = value);

    private void RefreshStats()
    {
        UpdateScanCountdown();
        CheckSessionRecordingHealth();
        RefreshDirectoryRegistration();

        if (_sessionKind == SessionKind.Listening)
        {
            RefreshListeningState();
            RefreshFavoriteListeningStatus();
            RefreshTunerRelayStatus();
        }

        if (_node is null)
        {
            return;
        }

        var stats = _node.Status;

        if (_node.IsCaster)
        {
            RefreshCasterUplinkIndicator();
            // Receive/playout/jitter counters belong to a listener, not the origin.
            _viewModel.PeerDetails = $"Upstream: origin  |  Children: {stats.Children}  |  " +
                $"Depth: {stats.Depth}  |  Originated frames: {stats.OriginatedPackets:N0}  |  " +
                $"Rejected/duplicate: {stats.RejectedPackets}";
        }
        else
        {
            var playout = _playoutCounters.Snapshot();

            _viewModel.PeerDetails = string.Join("  |  ",
                $"Upstream: {stats.Parent ?? "searching"}",
                $"Children: {stats.Children}",
                $"Depth: {stats.Depth}",
                $"Verified packets: {stats.AudioPackets:N0}",
                $"Played: {playout.PlayedFrames:N0}",
                $"Concealed: {playout.ConcealedFrames:N0}",
                $"Rejected/duplicate: {stats.RejectedPackets}",
                $"Failovers: {stats.Failovers}",
                $"Jitter target: {_jitter?.TargetFrames ?? 0} frames");
        }

        var capture = _audio?.CaptureDiagnostics;

        _viewModel.ShowMicDetails = _node.IsCaster && capture is not null;
        _viewModel.MicDetails = capture is null ? string.Empty :
            $"Mic: {capture.SourceRateHz:F0} frames/s  |  " +
            $"Raw: {capture.RawSamplesPerSecond:F0} samples/s  |  " +
            $"Buffer channels: {capture.BufferChannels}  |  Device inputs: {capture.DeviceChannels}  |  " +
            $"Input: {capture.InputRmsDb:F1} dBFS  |  Gain: {capture.MicrophoneGain:F1}×  |  " +
            $"Capture queued: {capture.BufferedMilliseconds:F0} ms  |  " +
            $"Capture underrun frames: {capture.UnderrunFrames}  |  " +
            $"Dropped capture samples: {capture.DroppedSamples}";
    }

    private async Task OnStop()
        => await GuardAsync(StopAsync);

    private async Task StopAsync()
    {
        StopSpectrum();
        StopMicrophoneMeter();

        var cancellation = Task.WhenAll(CancelAsync(_scanCancellation), CancelAsync(_session));

        RetireDirectoryRegistration();
        await cancellation;

        // Finish candidate lookups before disposing the node they belong to.
        await StopDirectoryCandidatesAsync();
        await DrainRetiredCasterCandidatesAsync();
        await StopTunerRelayAsync();

        if (_node is not null)
        {
            await _node.DisposeAsync();
        }

        try
        {
            await Task.WhenAll(_background);
        }
        catch (OperationCanceledException)
        {
            // Expected when stopping background work associated with the session.
        }
        catch (ObjectDisposedException)
        {
            // A background resource may already be disposed during session shutdown.
        }

        _background.Clear();

        await StopRecastMonitorAsync();

        // Even a failed FFmpeg finalization must not leave audio devices or the session running.
        Exception? recordingError = null;
        var recordingWasCaster = _sessionKind is SessionKind.Live or SessionKind.Recast;
        var recording = _recording.Detach();

        if (recording is not null)
        {
            try
            {
                await recording.DisposeAsync();
            }
            catch (Exception error)
            {
                recordingError = error;
                RecordingWorkspace(recordingWasCaster).RecordingEnabled = false;
                ShowRecordingError(recordingWasCaster, error);
            }
        }

        if (_audio is not null)
        {
            await _audio.DisposeAsync();
        }

        _identity?.Dispose();
        _session?.Dispose();
        _node = null;
        Volatile.Write(ref _liveStationAnnouncement, null);
        Volatile.Write(ref _liveStationAnnouncementUsesStun, false);
        _recordingStationName = string.Empty;
        _recordingStationId = Guid.Empty;
        _audio = null;
        _identity = null;
        _session = null;
        _jitter = null;
        Interlocked.Exchange(ref _lastVerifiedAudioUtcTicks, 0);
        Interlocked.Exchange(ref _lastPlayoutUtcTicks, 0);
        _playoutCounters.Reset();
        Interlocked.Exchange(ref _lastAnnouncedAudioMode, 0);
        Interlocked.Exchange(ref _playoutStandby, 0);
        ResetCasterConnectivityIndicators();
        ResetFavoriteListeningStatus();
        SetSessionKind(SessionKind.Idle);
        UpdateRegistrationStatus();
        ResumeIdleStun();
        RefreshInvitePreview();
        _viewModel.PlayingMode = "Not connected";
        _viewModel.ShowPlayingTrackPanel = false;
        _viewModel.PlayingTrackTitle = string.Empty;
        _viewModel.PlayingTrackArtist = string.Empty;
        _viewModel.ShowPlayingTrackArtist = false;
        _viewModel.PlayingDetail = "Listen to a station or broadcast your own signal.";
        _viewModel.PeerDetails = "No peers connected yet.";
        _viewModel.MicDetails = string.Empty;
        _viewModel.ShowMicDetails = false;
        _viewModel.ConnectionStatus = "Idle. No connection.";
        UnlockNavigation();

        if (recordingError is not null)
        {
            throw new IOException($"Recording finalization failed: {recordingError.Message}", recordingError);
        }
    }

    private Task GuardAsync(Func<Task> action)
        => _transitions.RunAsync(action, UpdateSessionUi,
            ex => _viewModel.ConnectionStatus = $"Error: {ex.Message}");

    private Task WaitForTransitionAsync(CancellationToken ct) => _transitions.WaitAsync(ct);

    private void SetSessionKind(SessionKind kind)
    {
        _sessionKind = kind;

        if (HasRegistrationSession)
        {
            UpdateRegistrationLifecycle();
        }
        else if (!HasActiveSession)
        {
            _registrationSettings.SetIdle(_viewModel.Station.RegistrationDirectoryUrl);
        }

        UpdateSessionUi();
    }

    private void OnRecastPlaybackOptionsChanged()
    {
        Volatile.Write(ref _recastShuffleEnabled, _viewModel.Caster.ShuffleRecast == true ? 1 : 0);
        Volatile.Write(ref _recastRepeatEnabled, _viewModel.Caster.RepeatRecast == true ? 1 : 0);
    }

    private void OnLocalPlaybackOptionsChanged()
    {
        Volatile.Write(ref _localShuffleEnabled, _viewModel.Tuner.ShuffleLocal == true ? 1 : 0);
        Volatile.Write(ref _localRepeatEnabled, _viewModel.Tuner.RepeatLocal == true ? 1 : 0);
    }

    private void UpdateSessionUi()
    {
        var idle = _sessionKind == SessionKind.Idle;
        var available = !IsTransitioning;
        var editable = idle && available;

        UpdateCasterSessionControls(available, editable);
        UpdateTunerSessionControls(available, editable);
        _viewModel.CanStopSession = available && !idle;

        UpdateSessionRecordingControls(available, idle);
        _viewModel.Station.CanRegenerateIdentity = editable;
        _viewModel.Station.CanStationName = idle;
        _viewModel.Station.CanAdvertisedHost = idle;
        // Discover controls depend only on active operations. The navigation lock
        // determines whether this view is accessible during a Caster session.
        _viewModel.Discover.CanScanLan = available && _scanCancellation is null;
        _viewModel.Discover.CanScanDirectory = available;
        UpdateDirectoryBrowseControls();
        _viewModel.Station.CanRegisterInDirectory = available && !_closing;
        _viewModel.Station.CanRegistrationDirectoryUrl = available && !_closing;
        UpdateRegistrationEditor();
        UpdateRelayControls(editable, available);
        UpdateFavoritesUi();
        UpdateDiscoverSelectionUi();

        UpdateSessionBadge();
    }

    private void UpdateCasterSessionControls(bool available, bool editable)
    {
        _viewModel.Caster.CanGoLive = available && _sessionKind != SessionKind.Live;
        _viewModel.Caster.CanRecast = (available || _startingLive) && _sessionKind != SessionKind.Recast;
        _viewModel.Caster.BroadcastOptionsEditable = editable;
        _viewModel.Caster.CanCasterInputDevice = CanConfigureCasterInput;
        _viewModel.Caster.CanRefreshCasterInputDevices = CanConfigureCasterInput && !_scanningCasterInputs;

        // Keep future RECAST settings available through LIVE startup, but lock them for
        // all other session transitions (including switching to RECAST and stopping).
        var recastSetupEditable = (_sessionKind is SessionKind.Idle or SessionKind.Live) &&
            (available || _startingLive);

        _viewModel.Caster.CanRecastSource = recastSetupEditable;
        _viewModel.Caster.CanBrowseRecast = recastSetupEditable;
        // Playback options can change mid-pass. The next track boundary picks them up.
        _viewModel.Caster.CanShuffleRecast = true;
        _viewModel.Caster.CanRepeatRecast = true;
        // The local RECAST monitor can be toggled without stopping the broadcast.
        _viewModel.Caster.CanMonitorRecast = true;
        _viewModel.Caster.CanPreviewRecast = recastSetupEditable;
    }

    private void UpdateTunerSessionControls(bool available, bool editable)
    {
        // Starting offline playback must not flash the Join action disabled.
        _viewModel.Tuner.CanJoin = (available || _startingLocalPlayback) &&
            _sessionKind != SessionKind.Listening;
        _viewModel.Tuner.CanPlayLocal = available && _sessionKind != SessionKind.LocalPlayback;
        _viewModel.Tuner.CanLocalSource = editable;
        _viewModel.Tuner.CanBrowseLocal = editable;
        _viewModel.Tuner.CanShuffleLocal = true;
        _viewModel.Tuner.CanRepeatLocal = true;
    }

    private void UpdateSessionRecordingControls(bool available, bool idle)
    {
        var casterStreaming = _sessionKind is SessionKind.Live or SessionKind.Recast;
        var tunerStreaming = _sessionKind == SessionKind.Listening;

        _viewModel.Caster.CanCasterRecord = (available || _startingLive) && (idle || casterStreaming);
        // Offline playback does not use the Tuner recorder. This remains a
        // preference for the next station join, even while local audio plays.
        _viewModel.Tuner.CanListenerRecord = (available || _startingLocalPlayback) &&
            (idle || tunerStreaming || _sessionKind == SessionKind.LocalPlayback);

        // Format and quality are independent of the recording checkbox. Lock them
        // only while a recorder owns its selected format and quality settings.
        var recordingInactive = _recording.Current is null;

        _viewModel.Caster.CanCasterRecordingFormat = recordingInactive;
        _viewModel.Tuner.CanListenerRecordingFormat = recordingInactive;
        _viewModel.Caster.CanCasterRecordingQuality = _viewModel.Caster.CanCasterRecordingFormat;
        _viewModel.Tuner.CanListenerRecordingQuality = _viewModel.Tuner.CanListenerRecordingFormat;
    }

    private void UpdateSessionBadge()
    {
        switch (_sessionKind)
        {
            case SessionKind.Idle:
                SetBadge("READY TO CONNECT", SessionBadgeState.Ready);
                break;
            case SessionKind.Live:
                SetBadge("ON AIR · LIVE", SessionBadgeState.Live);
                break;
            case SessionKind.Recast:
                SetBadge("ON AIR · RECAST", SessionBadgeState.Recast);
                break;
            case SessionKind.Listening:
                // The status timer classifies first packet, buffering, playout and stalls.
                RefreshListeningState();
                break;
            case SessionKind.LocalPlayback:
                SetBadge("PLAYING LOCALLY", SessionBadgeState.LocalPlayback);
                break;
        }
    }

    private void SetBadge(string text, SessionBadgeState state)
    {
        if (_viewModel.ModeBadgeText == text && _host.HasBadgeState(state))
        {
            return;
        }

        _host.SetBadgeState(state);
        _viewModel.ModeBadgeText = text;
    }

    private void RunBackground(Func<Task> action, Func<Task>? onCompleted = null,
        Func<Exception, Task>? onFailed = null)
    {
        var ct = _session?.Token ?? CancellationToken.None;
        var work = Task.Run(() => ExecuteBackgroundAsync(action, onCompleted, onFailed), ct);

        _background.Add(work);
    }

    private async Task ExecuteBackgroundAsync(Func<Task> action, Func<Task>? onCompleted,
        Func<Exception, Task>? onFailed)
    {
        try
        {
            await action();

            if (onCompleted is not null)
            {
                PostBackgroundCompletion(onCompleted);
            }
        }
        catch (OperationCanceledException) when (onFailed is null)
        {
            // Cancellation needs no error notification without a failure callback.
        }
        catch (ObjectDisposedException) when (onFailed is null)
        {
            // Disposal needs no error notification without a failure callback.
        }
        catch (Exception ex)
        {
            if (onFailed is null)
            {
                SetNetworkStatus($"Background error: {ex.Message}");
            }
            else
            {
                PostBackgroundCompletion(() => onFailed(ex));
            }
        }
    }

    private void PostBackgroundCompletion(Func<Task> callback)
    {
        _host.Post(async () =>
        {
            try
            {
                await callback();
            }
            catch (Exception error)
            {
                SetNetworkStatus($"Completion error: {error.Message}");
            }
        });
    }
}
