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

using OpenWave.Audio.Microphone;
using OpenWave.Desktop.Infrastructure;
using OpenWave.Media.Playback;

namespace OpenWave.Desktop.Services;

internal enum SessionDispatchPriority
{
    Normal, Background, Render
}

internal enum SessionNotificationKind
{
    Success, Warning, Error
}

internal enum LinkAction
{
    Cancel, Current, New
}

internal enum ConnectivityState
{
    Hidden, Pending, Info, Success, Error
}

internal enum SessionBadgeState
{
    Ready, Live, Recast, Connecting, Connected, LocalPlayback
}

internal enum ShareFormat
{
    Url, Markdown, Html
}

internal enum HtmlShareStyle
{
    Card, Compact, Compact2
}

internal interface ISessionTimer
{
    void Start();
    void Stop();
}

/// <summary>
/// Desktop presentation and UI-context scheduling, supplied by the window.
/// </summary>
internal interface IDesktopSessionHost
{
    bool CheckAccess();
    void Post(Action action, SessionDispatchPriority priority = SessionDispatchPriority.Normal);
    Task InvokeAsync(Action action);
    ISessionTimer CreateTimer(TimeSpan interval, SessionDispatchPriority priority, Action tick);

    void ApplyStartupWindowMode(string? mode);
    IAsyncDisposable? TryStartUrlReceiver(Action<string> onInvite);
    void OpenNewInstance(string invitation);
    void ActivateWindow();
    void ResetWorkspaceScroll();
    void ScrollWorkspaceHome();
    void ScrollWorkspaceToDirectoryRegistration();
    void ShowNotification(string title, string message, SessionNotificationKind kind);
    Task<string?> PickAudioSourceAsync(RecastSourceKind kind, string title);
    Task<bool> CopyShareTextAsync(string? text);
    Task<bool> ConfirmIdentityRegenerationAsync();
    Task<bool> ConfirmFavoriteRemovalAsync(string stationName);
    Task<LinkAction> AskWhereToPlayAsync(bool canUseCurrent);

    void InitializeShareImages();
    void SetShareSelection(ShareFormat format, MarkdownShareStyle markdownStyle, HtmlShareStyle htmlStyle);
    void SetRegistrationVisualState(RegistrationVisualState state);
    void SetConnectivityIndicator(bool stun, string tooltip, ConnectivityState state);
    void SetTunerFavoriteVisual(bool isFavorite, string tooltip);
    bool HasBadgeState(SessionBadgeState state);
    void SetBadgeState(SessionBadgeState state);

    void SubscribeMicrophoneThreshold(Action<int> handler);
    void SetMicrophoneGateThreshold(int threshold);
    void SetMicrophoneGateEnabled(bool enabled);
    void ClearMicrophoneMeter();
    void SetMicrophoneLevels(MicrophoneInputLevels levels);
    void SetGateDetector(double detectorDb, bool gateOpen);
    void SetSpectrumStyle(int style);
    void ClearSpectrum();
    void RenderSpectrum(ReadOnlySpan<float> levels);
    void RenderWaveform(ReadOnlySpan<float> levels, ReadOnlySpan<float> envelope);
    void RenderPulse(ReadOnlySpan<float> levels);
    void RenderSheep(ReadOnlySpan<float> levels, ReadOnlySpan<float> envelope);
}
