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

using System.Collections.Concurrent;
using System.Net;
using System.Net.Sockets;
using System.Runtime.CompilerServices;
using System.Windows.Input;
using OpenWave.Audio;
using OpenWave.Audio.Capture;
using OpenWave.Audio.Microphone;
using OpenWave.Desktop.Infrastructure;
using OpenWave.Desktop.Models;
using OpenWave.Desktop.Services;
using OpenWave.Desktop.ViewModels;
using OpenWave.Media.Playback;
using OpenWave.Network.Discovery;
using OpenWave.Network.Nodes;
using OpenWave.Persistence;
using OpenWave.Tests.Audio;
using Xunit;

namespace OpenWave.Tests.Desktop;

/// <summary>
/// Exercises the real command bindings and storage in a temporary profile.
/// Timers, prompts, device enumeration and the clipboard stay local to each test.
/// </summary>
internal sealed class DesktopSessionFixture : IDesktopSessionHost, IAsyncDisposable
{
    private readonly DirectoryInfo _root = Directory.CreateTempSubdirectory("openwave-session-");
    private readonly DesktopSessionCoordinator _coordinator;
    private readonly DesktopPreferencesStore _store;
    private readonly List<SessionTimer> _timers = [];
    private bool _closed;
    private SessionBadgeState? _badge;

    internal MainWindowViewModel Shell { get; } = new(_ => Task.CompletedTask);
    internal string Root => _root.FullName;
    internal string Recordings => Path.Combine(Root, "recordings");
    internal FavoriteStationStore Favorites { get; }
    internal bool Confirm { get; set; }
    internal bool Starred { get; private set; }
    internal int ScrollResets { get; private set; }
    internal int RegistrationScrolls { get; private set; }
    internal string? Clipboard { get; private set; }
    internal RegistrationVisualState? RegistrationState { get; private set; }
    internal string? WindowMode { get; private set; }
    internal int SpectrumStyle { get; private set; }
    internal int Threshold { get; private set; }
    internal Action<int>? SetThreshold { get; private set; }
    internal Func<Task<string?>> PickSource { get; set; } = () => Task.FromResult<string?>(null);
    internal IReadOnlyList<AudioInputDevice> Devices { get; set; } = [];
    internal Exception? DeviceError { get; set; }

    internal MemoryAudioBackend Audio { get; } = new();
    internal ConcurrentQueue<(string Title, SessionNotificationKind Kind)> Notifications { get; } = new();
    internal List<StationAnnouncement> Nearby { get; } = [];
    internal Exception? ScanError { get; set; }
    internal DesktopSessionNetwork Network { get; }
    internal LinkAction LinkChoice { get; set; } = LinkAction.Cancel;
    internal bool? OfferedCurrentWindow { get; private set; }
    internal int Activations { get; private set; }
    internal string? LaunchedInvitation { get; private set; }

    internal DesktopSessionFixture(DesktopPreferences? preferences = null, DesktopSessionNetwork? network = null)
    {
        _store = new DesktopPreferencesStore(Path.Combine(Root, "settings.json"));
        Favorites = new FavoriteStationStore(Path.Combine(Root, "favorites.json"));
        var identity = new StationIdentityStore(Path.Combine(Root, "identity.txt"));

        preferences ??= new DesktopPreferences();
        preferences.AdvertisedHostOverride ??= "127.0.0.1";
        preferences.TunerRelayAdvertisedHost ??= "127.0.0.1";
        _store.Save(preferences);
        Network = (network ?? new DesktopSessionNetwork()) with
        {
            CasterPort = network?.CasterPort ?? GetAvailablePort(),
            RelayPort = RadioNodeLimits.AutomaticPort,
            RelayIdentityPath = Path.Combine(Root, "relay.txt"),
            AdvertiseAsync = (_, ct, _) => Task.Delay(Timeout.Infinite, ct),
            ListenAsync = ListenAsync
        };
        var storage = new DesktopSessionCoordinator.SessionStorage(identity, _store, Favorites, Recordings);

        _coordinator = new DesktopSessionCoordinator(Shell, this, storage,
            () => DeviceError is { } error
                ? Task.FromException<IReadOnlyList<AudioInputDevice>>(error)
                : Task.FromResult(Devices), () => new AudioEngine(Audio), Network);
        _coordinator.Initialize();
    }

    internal void Open() => _coordinator.OnOpened();
    internal void ReceiveUrl(string url) => _coordinator.ReceiveProtocolUrl(url);

    internal static int GetAvailablePort()
    {
        using var socket = new UdpClient(new IPEndPoint(IPAddress.Any, 0));

        return ((IPEndPoint)socket.Client.LocalEndPoint!).Port;
    }

    private async IAsyncEnumerable<StationAnnouncement> ListenAsync([EnumeratorCancellation] CancellationToken ct)
    {
        await Task.Yield();
        if (ScanError is { } error)
        {
            throw error;
        }

        foreach (var station in Nearby)
        {
            ct.ThrowIfCancellationRequested();
            yield return station;
        }
    }

    internal async Task WaitUntilAsync(Func<bool> ready)
    {
        var ct = TestContext.Current.CancellationToken;
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(ct);

        deadline.CancelAfter(TimeSpan.FromSeconds(15));
        while (!deadline.IsCancellationRequested)
        {
            foreach (var timer in _timers.ToArray())
            {
                timer.Tick();
            }

            if (ready())
            {
                return;
            }

            await Task.Delay(20, ct);
        }

        Assert.Fail($"""
            Timed out waiting for the desktop session.
            {Shell.PlayingMode} {Shell.ConnectionStatus} {Shell.PlayingDetail}
            {Shell.Station.RegistrationStatus}
            """);
    }

    internal async Task<DesktopPreferences> CloseAsync()
    {
        Assert.True(_coordinator.BeginClose());
        Assert.False(_coordinator.BeginClose());
        await _coordinator.ShutdownAsync("Normal");
        _closed = true;

        Assert.All(_timers, timer => Assert.False(timer.Running));

        return _store.Load();
    }

    public async ValueTask DisposeAsync()
    {
        try
        {
            if (!_closed)
            {
                _coordinator.BeginClose();
                await _coordinator.ShutdownAsync("Normal");
            }
        }
        finally
        {
            _root.Delete(true);
        }
    }

    // AsyncRelayCommand signals completion by enabling itself again.
    internal static async Task ExecuteAsync(ICommand command, object? parameter = null)
    {
        var completed = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);

        void OnChanged(object? sender, EventArgs args)
        {
            if (command.CanExecute(parameter))
            {
                completed.TrySetResult();
            }
        }

        Assert.True(command.CanExecute(parameter));
        command.CanExecuteChanged += OnChanged;

        try
        {
            command.Execute(parameter);

            if (!command.CanExecute(parameter))
            {
                await completed.Task.WaitAsync(TimeSpan.FromSeconds(15), TestContext.Current.CancellationToken);
            }
        }
        finally
        {
            command.CanExecuteChanged -= OnChanged;
        }
    }

    private sealed class SessionTimer(Action tick) : ISessionTimer
    {
        internal bool Running { get; private set; }
        public void Tick()
        {
            if (Running)
            {
                tick();
            }
        }

        public void Start() => Running = true;
        public void Stop() => Running = false;
    }

    public ISessionTimer CreateTimer(TimeSpan interval, SessionDispatchPriority priority, Action tick)
    {
        var timer = new SessionTimer(tick);

        _timers.Add(timer);

        return timer;
    }

    public bool CheckAccess() => true;
    public void Post(Action action, SessionDispatchPriority priority = SessionDispatchPriority.Normal) => action();

    public Task InvokeAsync(Action action)
    {
        action();

        return Task.CompletedTask;
    }

    public void ApplyStartupWindowMode(string? mode) => WindowMode = mode;
    public void ResetWorkspaceScroll() => ScrollResets++;
    public void ScrollWorkspaceToDirectoryRegistration() => RegistrationScrolls++;
    public Task<string?> PickAudioSourceAsync(RecastSourceKind kind, string title) => PickSource();
    public Task<bool> ConfirmIdentityRegenerationAsync() => Task.FromResult(Confirm);
    public Task<bool> ConfirmFavoriteRemovalAsync(string stationName) => Task.FromResult(Confirm);
    public Task<LinkAction> AskWhereToPlayAsync(bool canUseCurrent)
    {
        OfferedCurrentWindow = canUseCurrent;

        return Task.FromResult(LinkChoice);
    }

    public Task<bool> CopyShareTextAsync(string? text)
    {
        Clipboard = text;

        return Task.FromResult(true);
    }

    public void SetRegistrationVisualState(RegistrationVisualState state) => RegistrationState = state;
    public void SetTunerFavoriteVisual(bool isFavorite, string tooltip) => Starred = isFavorite;
    public bool HasBadgeState(SessionBadgeState state) => _badge == state;
    public void SetBadgeState(SessionBadgeState state) => _badge = state;
    public void SubscribeMicrophoneThreshold(Action<int> handler) => SetThreshold = handler;
    public void SetMicrophoneGateThreshold(int threshold) => Threshold = threshold;
    public void SetSpectrumStyle(int style) => SpectrumStyle = style;

    public IAsyncDisposable? TryStartUrlReceiver(Action<string> onInvite) => null;
    public void OpenNewInstance(string invitation) => LaunchedInvitation = invitation;
    public void ActivateWindow() => Activations++;
    public void ScrollWorkspaceHome() { }
    public void ShowNotification(string title, string message, SessionNotificationKind kind)
        => Notifications.Enqueue((title, kind));
    public void InitializeShareImages() { }
    public void SetShareSelection(ShareFormat format, MarkdownShareStyle markdownStyle, HtmlShareStyle htmlStyle) { }
    public void SetConnectivityIndicator(bool stun, string tooltip, ConnectivityState state) { }
    public void SetMicrophoneGateEnabled(bool enabled) { }
    public void ClearMicrophoneMeter() { }
    public void SetMicrophoneLevels(MicrophoneInputLevels levels) { }
    public void SetGateDetector(double detectorDb, bool gateOpen) { }
    public void ClearSpectrum() { }
    public void RenderSpectrum(ReadOnlySpan<float> levels) { }
    public void RenderWaveform(ReadOnlySpan<float> levels, ReadOnlySpan<float> envelope) { }
    public void RenderPulse(ReadOnlySpan<float> levels) { }
    public void RenderSheep(ReadOnlySpan<float> levels, ReadOnlySpan<float> envelope) { }
}
