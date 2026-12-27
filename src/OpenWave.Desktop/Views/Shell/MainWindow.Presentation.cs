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

using Avalonia.Controls;
using Avalonia.Controls.Notifications;
using Avalonia.Controls.Shapes;
using Avalonia.Input.Platform;
using Avalonia.Media;
using Avalonia.Threading;
using OpenWave.Audio.Microphone;
using OpenWave.Desktop.Infrastructure;
using OpenWave.Desktop.Services;
using OpenWave.Desktop.Styles;
using OpenWave.Desktop.ViewModels;
using OpenWave.Media.Playback;

namespace OpenWave.Desktop.Views.Shell;

public partial class MainWindow
{
    private static readonly string[] BadgeClasses =
        Array.ConvertAll(Enum.GetValues<SessionBadgeState>(), SessionBadgeStyles.ClassFor);
    private static readonly string[] RegistrationVisualClasses =
        Array.ConvertAll(Enum.GetValues<RegistrationVisualState>(), RegistrationStatusStyles.ClassFor);
    private static readonly string[] ConnectivityDotStates =
        ["connection-pending", "connection-info", "connection-success", "connection-error"];
    private static readonly IBrush TunerFavoriteGold = new SolidColorBrush(Color.FromRgb(255, 217, 120));
    private static readonly IBrush TunerFavoriteGray = new SolidColorBrush(Color.FromRgb(160, 176, 201));

    bool IDesktopSessionHost.CheckAccess() => Dispatcher.UIThread.CheckAccess();

    void IDesktopSessionHost.Post(Action action, SessionDispatchPriority priority)
    {
        // Keep the original implicit priority for ordinary posts.
        if (priority == SessionDispatchPriority.Normal)
        {
            Dispatcher.UIThread.Post(action);
        }
        else
        {
            Dispatcher.UIThread.Post(action, ToDispatcherPriority(priority));
        }
    }

    async Task IDesktopSessionHost.InvokeAsync(Action action)
        => await Dispatcher.UIThread.InvokeAsync(action);

    ISessionTimer IDesktopSessionHost.CreateTimer(TimeSpan interval, SessionDispatchPriority priority, Action tick)
        => new AvaloniaSessionTimer(new DispatcherTimer(interval, ToDispatcherPriority(priority), (_, _) => tick()));

    private static DispatcherPriority ToDispatcherPriority(SessionDispatchPriority priority)
        => priority switch
        {
            SessionDispatchPriority.Background => DispatcherPriority.Background,
            SessionDispatchPriority.Render => DispatcherPriority.Render,
            _ => DispatcherPriority.Normal
        };

    private sealed class AvaloniaSessionTimer(DispatcherTimer timer) : ISessionTimer
    {
        public void Start() => timer.Start();
        public void Stop() => timer.Stop();
    }

    IAsyncDisposable? IDesktopSessionHost.TryStartUrlReceiver(Action<string> onInvite)
        => UrlActivationBroker.TryStart(onInvite);

    void IDesktopSessionHost.OpenNewInstance(string invitation)
        => UrlHandlerProcess.StartNewInstance(invitation);

    void IDesktopSessionHost.ActivateWindow()
    {
        if (WindowState == WindowState.Minimized)
        {
            WindowState = WindowState.Normal;
        }

        Activate();
    }

    void IDesktopSessionHost.ResetWorkspaceScroll()
    {
        _scrollInputStabilizer?.Reset();
        _aboutLicenseScrollInputStabilizer?.Reset();
        _favoritesListScrollInputStabilizer?.Reset();
        _discoverListScrollInputStabilizer?.Reset();
        _inviteOutputScrollInputStabilizer?.Reset();
        _shareSnippetScrollInputStabilizer?.Reset();
    }

    void IDesktopSessionHost.ScrollWorkspaceHome() => WorkspaceScrollViewer.ScrollToHome();

    void IDesktopSessionHost.ScrollWorkspaceToDirectoryRegistration()
    {
        // Wait for Station to be measured after switching the shared workspace.
        Dispatcher.UIThread.Post(() =>
        {
            if (StationView.IsVisible)
            {
                StationView.FindControl<Border>("DirectoryRegistrationCard")?.BringIntoView();
            }
        }, DispatcherPriority.Loaded);
    }

    void IDesktopSessionHost.ShowNotification(string title, string message, SessionNotificationKind kind)
        => ShowNotification(title, message, kind switch
        {
            SessionNotificationKind.Success => NotificationType.Success,
            SessionNotificationKind.Error => NotificationType.Error,
            _ => NotificationType.Warning
        });

    Task<string?> IDesktopSessionHost.PickAudioSourceAsync(RecastSourceKind kind, string title)
        => LocalAudioSourcePicker.PickAsync(StorageProvider, kind, title);

    async Task<bool> IDesktopSessionHost.CopyShareTextAsync(string? text)
    {
        var clipboard = TopLevel.GetTopLevel(this)?.Clipboard ??
            throw new InvalidOperationException("The system clipboard is unavailable.");

        if (string.IsNullOrWhiteSpace(text))
        {
            return false;
        }

        await clipboard.SetTextAsync(text);

        return true;
    }

    void IDesktopSessionHost.InitializeShareImages()
    {
        // Draw the same hosted SVG shapes with native Avalonia DrawingImage primitives.
        ShareMarkdownVectorImage.Source = StationSharePreviewImage.Load("openwave-listen.svg");
        ShareMarkdownButton2VectorImage.Source = StationSharePreviewImage.Load("openwave-listen-st.svg");
        ShareMarkdownBannerVectorImage.Source = StationSharePreviewImage.Load("openwave-listen-banner.svg");
        ShareMarkdownBanner2VectorImage.Source = StationSharePreviewImage.Load("openwave-listen-banner-st.svg");
        ShareHtmlCompactVectorImage.Source = StationSharePreviewImage.Load("openwave-listen-compact.svg");
        ShareHtmlCompact2VectorImage.Source = StationSharePreviewImage.Load("openwave-listen-compact-st.svg");
        ShareHtmlCardVectorLogo.Source = StationSharePreviewImage.Load("openwave-radio-tower.svg");
    }

    void IDesktopSessionHost.SetShareSelection(ShareFormat format, MarkdownShareStyle markdownStyle, HtmlShareStyle htmlStyle)
    {
        SetNavigationState(ShareUrlButton, format == ShareFormat.Url);
        SetNavigationState(ShareMarkdownButton, format == ShareFormat.Markdown);
        SetNavigationState(ShareHtmlButton, format == ShareFormat.Html);
        SetNavigationState(ShareMarkdownButtonStyleButton, markdownStyle == MarkdownShareStyle.Button);
        SetNavigationState(ShareMarkdownButton2StyleButton, markdownStyle == MarkdownShareStyle.Button2);
        SetNavigationState(ShareMarkdownBannerStyleButton, markdownStyle == MarkdownShareStyle.Banner);
        SetNavigationState(ShareMarkdownBanner2StyleButton, markdownStyle == MarkdownShareStyle.Banner2);
        SetNavigationState(ShareHtmlCardButton, htmlStyle == HtmlShareStyle.Card);
        SetNavigationState(ShareHtmlCompactButton, htmlStyle == HtmlShareStyle.Compact);
        SetNavigationState(ShareHtmlCompact2Button, htmlStyle == HtmlShareStyle.Compact2);
    }

    void IDesktopSessionHost.SetRegistrationVisualState(RegistrationVisualState state)
    {
        string visualClass = RegistrationStatusStyles.ClassFor(state);

        foreach (var className in RegistrationVisualClasses)
        {
            RegistrationStatusCard.Classes.Remove(className);
            RegistrationStatusDot.Classes.Remove(className);
            RegistrationStatus.Classes.Remove(className);
        }

        RegistrationStatusCard.Classes.Add(visualClass);
        RegistrationStatusDot.Classes.Add(visualClass);
        RegistrationStatus.Classes.Add(visualClass);
    }

    void IDesktopSessionHost.SetConnectivityIndicator(bool stun, string tooltip, ConnectivityState state)
    {
        if (stun)
        {
            ToolTip.SetTip(StunIndicator, tooltip);
            SetConnectivityDot(StunIndicatorDot, StunIndicatorCheck, state);
        }
        else
        {
            ToolTip.SetTip(ReverseUplinkIndicator, tooltip);
            SetConnectivityDot(ReverseUplinkIndicatorDot, ReverseUplinkIndicatorCheck, state);
        }
    }

    private static void SetConnectivityDot(Ellipse dot, Control check, ConnectivityState state)
    {
        // Preserve the existing pending/info/error dots, and show the supplied SVG only for success.
        var success = state == ConnectivityState.Success;

        dot.IsVisible = !success;
        check.IsVisible = success;

        foreach (var dotState in ConnectivityDotStates)
        {
            dot.Classes.Remove(dotState);
        }

        string style = state switch
        {
            ConnectivityState.Info => "connection-info",
            ConnectivityState.Success => "connection-success",
            ConnectivityState.Error => "connection-error",
            _ => "connection-pending"
        };

        dot.Classes.Add(style);
    }

    void IDesktopSessionHost.SetTunerFavoriteVisual(bool isFavorite, string tooltip)
    {
        TunerFavoriteStar.Stroke = isFavorite ? Brushes.Transparent : TunerFavoriteGray;
        TunerFavoriteStar.Fill = isFavorite ? TunerFavoriteGold : Brushes.Transparent;
        ToolTip.SetTip(TunerFavoriteButton, tooltip);
    }

    bool IDesktopSessionHost.HasBadgeState(SessionBadgeState state)
    {
        string style = SessionBadgeStyles.ClassFor(state);

        return ModeBadgeBorder.Classes.Contains(style) && ModeBadge.Classes.Contains(style);
    }

    void IDesktopSessionHost.SetBadgeState(SessionBadgeState state)
    {
        string style = SessionBadgeStyles.ClassFor(state);

        foreach (var badgeClass in BadgeClasses)
        {
            ModeBadgeBorder.Classes.Remove(badgeClass);
            ModeBadge.Classes.Remove(badgeClass);
        }

        ModeBadgeBorder.Classes.Add(style);
        ModeBadge.Classes.Add(style);
    }

    void IDesktopSessionHost.SubscribeMicrophoneThreshold(Action<int> handler)
        => AudioMicrophoneLevelDisplay.GateThresholdDragged += handler;

    void IDesktopSessionHost.SetMicrophoneGateThreshold(int threshold)
        => AudioMicrophoneLevelDisplay.GateThresholdDb = threshold;

    void IDesktopSessionHost.SetMicrophoneGateEnabled(bool enabled)
        => AudioMicrophoneLevelDisplay.GateEnabled = enabled;

    void IDesktopSessionHost.ClearMicrophoneMeter() => AudioMicrophoneLevelDisplay.Clear();
    void IDesktopSessionHost.SetMicrophoneLevels(MicrophoneInputLevels levels) => AudioMicrophoneLevelDisplay.SetLevels(levels);
    void IDesktopSessionHost.SetGateDetector(double detectorDb, bool gateOpen) => AudioMicrophoneLevelDisplay.SetGateDetector(detectorDb, gateOpen);

    void IDesktopSessionHost.SetSpectrumStyle(int style)
    {
        AudioSpectrumDisplay.IsVisible = style == 0;
        AudioWaveformDisplay.IsVisible = style == 1;
        AudioPulseDisplay.IsVisible = style == 2;
        AudioSheepDisplay.IsVisible = style == 3;
    }

    void IDesktopSessionHost.ClearSpectrum()
    {
        AudioSpectrumDisplay.Clear();
        AudioWaveformDisplay.Clear();
        AudioPulseDisplay.Clear();
        AudioSheepDisplay.Clear();
    }

    void IDesktopSessionHost.RenderSpectrum(ReadOnlySpan<float> levels) => AudioSpectrumDisplay.SetLevels(levels);
    void IDesktopSessionHost.RenderWaveform(ReadOnlySpan<float> levels, ReadOnlySpan<float> envelope) => AudioWaveformDisplay.SetAudio(levels, envelope);
    void IDesktopSessionHost.RenderPulse(ReadOnlySpan<float> levels) => AudioPulseDisplay.SetAudio(levels);
    void IDesktopSessionHost.RenderSheep(ReadOnlySpan<float> levels, ReadOnlySpan<float> envelope) => AudioSheepDisplay.SetAudio(levels, envelope);

    private async Task OpenAboutUrlAsync(string address)
    {
        if (!AboutViewModel.IsHttpsUrl(address))
        {
            return;
        }

        try
        {
            if (!await Launcher.LaunchUriAsync(new Uri(address)))
            {
                ShowNotification("Unable to open link", "Your system could not open the link in a browser.",
                    NotificationType.Warning);
            }
        }
        catch (Exception error)
        {
            System.Diagnostics.Trace.TraceWarning($"Unable to open About link: {error}");
            ShowNotification("Unable to open link", error.Message, NotificationType.Warning);
        }
    }
}
