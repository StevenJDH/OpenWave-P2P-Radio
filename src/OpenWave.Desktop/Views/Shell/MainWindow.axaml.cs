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
using Avalonia.VisualTree;
using OpenWave.Desktop.Infrastructure;
using OpenWave.Desktop.Services;
using OpenWave.Desktop.ViewModels;
using OpenWave.Desktop.Workarounds;

namespace OpenWave.Desktop.Views.Shell;

public partial class MainWindow : Window, IDesktopSessionHost
{
    private readonly MainWindowViewModel _viewModel;
    private readonly DesktopSessionCoordinator _coordinator;
    private bool _closing => _coordinator.IsClosing;
    private readonly WindowsScrollInputStabilizer? _scrollInputStabilizer;
    private readonly WindowsScrollInputStabilizer? _navigationScrollInputStabilizer;
    private readonly WindowsScrollInputStabilizer? _statusScrollInputStabilizer;
    private readonly WindowsScrollInputStabilizer? _aboutLicenseScrollInputStabilizer;
    private WindowsScrollInputStabilizer? _favoritesListScrollInputStabilizer;
    private WindowsScrollInputStabilizer? _discoverListScrollInputStabilizer;
    private WindowsScrollInputStabilizer? _inviteOutputScrollInputStabilizer;
    private WindowsScrollInputStabilizer? _shareSnippetScrollInputStabilizer;
    private bool _moreNavigationHintShown;
    private bool _moreStatusHintShown;
    private WindowState _lastNonMinimizedWindowState;

    public MainWindow()
        : this(static (viewModel, host) => new DesktopSessionCoordinator(viewModel, host))
    {
        // Only the application window claims the Caster port and the invitation inbox.
        Opened += (_, _) => _coordinator.OnOpened();
    }

    internal MainWindow(Func<MainWindowViewModel, IDesktopSessionHost, DesktopSessionCoordinator> createSession)
    {
        _viewModel = new MainWindowViewModel(OpenAboutUrlAsync);
        _coordinator = createSession(_viewModel, this);
        InitializeComponent();
        DataContext = _viewModel;
        InitializeViewControls();
        Title = DesktopApplicationMetadata.Instance.Product;
        NavigationScrollViewer.ScrollChanged += OnNavigationScrollChanged;
        StatusPanelScrollViewer.ScrollChanged += OnStatusPanelScrollChanged;

        if (OperatingSystem.IsWindows())
        {
            _scrollInputStabilizer = new WindowsScrollInputStabilizer(this, WorkspaceScrollViewer);
            _navigationScrollInputStabilizer = new WindowsScrollInputStabilizer(this, NavigationScrollViewer);
            _statusScrollInputStabilizer = new WindowsScrollInputStabilizer(this, StatusPanelScrollViewer);
            _aboutLicenseScrollInputStabilizer = new WindowsScrollInputStabilizer(this, AboutLicenseScrollViewer);
            // Favorites, Discover and Station share outputs have independent scroll viewers within their templates.
            FavoritesList.TemplateApplied += (_, _) =>
                _favoritesListScrollInputStabilizer ??= CreateTemplateScrollInputStabilizer(FavoritesList);
            StationsList.TemplateApplied += (_, _) =>
                _discoverListScrollInputStabilizer ??= CreateTemplateScrollInputStabilizer(StationsList);
            InviteOutput.TemplateApplied += (_, _) =>
                _inviteOutputScrollInputStabilizer ??= CreateTemplateScrollInputStabilizer(InviteOutput);
            ShareSnippetOutput.TemplateApplied += (_, _) =>
                _shareSnippetScrollInputStabilizer ??= CreateTemplateScrollInputStabilizer(ShareSnippetOutput);
            _favoritesListScrollInputStabilizer = CreateTemplateScrollInputStabilizer(FavoritesList);
            _discoverListScrollInputStabilizer = CreateTemplateScrollInputStabilizer(StationsList);
            _inviteOutputScrollInputStabilizer = CreateTemplateScrollInputStabilizer(InviteOutput);
            _shareSnippetScrollInputStabilizer = CreateTemplateScrollInputStabilizer(ShareSnippetOutput);
        }

        _coordinator.Initialize();
        Opened += (_, _) => InitializeNotifications();
        Closing += OnClosing;
    }

    void IDesktopSessionHost.ApplyStartupWindowMode(string? mode)
    {
        WindowStartupLocation = WindowStartupLocation.CenterScreen;
        WindowState = string.Equals(mode, "Centered",
            StringComparison.OrdinalIgnoreCase) ? WindowState.Normal : WindowState.Maximized;
        // Remember the last visible mode. Minimizing must not change the next startup mode.
        _lastNonMinimizedWindowState = WindowState;
        PropertyChanged += (_, change) =>
        {
            if (change.Property == WindowStateProperty &&
                WindowState is WindowState.Normal or WindowState.Maximized)
            {
                _lastNonMinimizedWindowState = WindowState;
            }
        };
    }

    private WindowsScrollInputStabilizer? CreateTemplateScrollInputStabilizer(Control control)
    {
        // Match only the scroll viewer owned by this control's template, not one
        // nested within its content (such as a station row or expanded tree item).
        var viewer = control.GetVisualDescendants().OfType<ScrollViewer>()
            .FirstOrDefault(candidate => ReferenceEquals(candidate.TemplatedParent, control));

        return viewer is null ? null : new WindowsScrollInputStabilizer(this, viewer);
    }

    private async void OnClosing(object? sender, WindowClosingEventArgs e)
    {
        if (!_coordinator.BeginClose())
        {
            return;
        }

        e.Cancel = true;
        _scrollInputStabilizer?.Reset();
        _navigationScrollInputStabilizer?.Reset();
        _statusScrollInputStabilizer?.Reset();
        _aboutLicenseScrollInputStabilizer?.Reset();
        _favoritesListScrollInputStabilizer?.Reset();
        _discoverListScrollInputStabilizer?.Reset();
        _inviteOutputScrollInputStabilizer?.Reset();
        _shareSnippetScrollInputStabilizer?.Reset();

        // Centered is a startup placement choice, not an Avalonia WindowState.
        // If closed while minimized, retain the last normal/maximized state.
        var closingState = WindowState is WindowState.Normal or WindowState.Maximized
            ? WindowState : _lastNonMinimizedWindowState;
        string startupMode = closingState == WindowState.Maximized
            ? "Maximized" : "Centered";

        await _coordinator.ShutdownAsync(startupMode);
        Close();
    }

    /// <summary>
    /// Called by Avalonia's macOS OpenUri event, including while the window opens.
    /// </summary>
    internal void ReceiveProtocolUrl(string url) => _coordinator.ReceiveProtocolUrl(url);

    private void OnNavigationScrollChanged(object? sender, ScrollChangedEventArgs e)
        => UpdateMoreContentHint(sender, MoreNavigationContentHint, ref _moreNavigationHintShown);

    private void OnStatusPanelScrollChanged(object? sender, ScrollChangedEventArgs e)
        => UpdateMoreContentHint(sender, MoreStatusContentHint, ref _moreStatusHintShown);

    private static void UpdateMoreContentHint(object? sender, Border hint, ref bool hintShown)
    {
        if (sender is not ScrollViewer scrollViewer)
        {
            return;
        }

        // ScrollChanged also runs when the content or viewport size changes.
        // Do not imply additional content when the panel fits or is at the bottom.
        var remainingBelow = scrollViewer.Extent.Height - scrollViewer.Viewport.Height - scrollViewer.Offset.Y;
        var hasMoreBelow = remainingBelow > 1;

        if (hintShown != hasMoreBelow)
        {
            // Only update the target when it changes, not on every wheel event during the fade.
            hintShown = hasMoreBelow;
            hint.Opacity = hasMoreBelow ? 1.0 : 0.0;
        }
    }

    private static void SetNavigationState(Button button, bool selected)
    {
        if (selected && !button.Classes.Contains("active"))
        {
            button.Classes.Add("active");
        }

        if (!selected && button.Classes.Contains("active"))
        {
            button.Classes.Remove("active");
        }
    }
}
