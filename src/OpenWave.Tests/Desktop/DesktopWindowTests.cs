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
using Avalonia.Interactivity;
using Avalonia.LogicalTree;
using OpenWave.Audio.Capture;
using OpenWave.Desktop.Controls;
using OpenWave.Desktop.Models;
using OpenWave.Desktop.Services;
using OpenWave.Desktop.ViewModels;
using OpenWave.Desktop.Views;
using OpenWave.Desktop.Views.Shell;
using OpenWave.Network.Directory;
using OpenWave.Persistence;
using OpenWave.Protocol.Identity;
using OpenWave.Tests.Discovery;
using Xunit;

namespace OpenWave.Tests.Desktop;

[Collection("Desktop rendering")]
public sealed class DesktopWindowTests(DesktopRenderingFixture fixture)
{
    [Fact]
    public Task NavigationUpdatesTheVisibleWorkspaceAndSelectedButton()
        => WithWindowAsync((window, shell) =>
        {
            var station = Find<StationView>(window, "StationView");
            var caster = Find<CasterView>(window, "CasterView");
            var stationButton = Find<Button>(window, "NavStation");
            var casterButton = Find<Button>(window, "NavCaster");

            Assert.Same(shell.ShowCasterCommand, casterButton.Command);
            Assert.True(station.IsVisible);
            Assert.False(caster.IsVisible);
            shell.ShowCasterCommand.Execute(null);
            Assert.True(caster.IsVisible);
            Assert.False(station.IsVisible);
            Assert.Contains("active", casterButton.Classes);
            Assert.DoesNotContain("active", stationButton.Classes);

            shell.Caster.NoiseGateEnabled = true;
            shell.Caster.NoiseGateThreshold = -35;
            var meter = Find<AudioMicrophoneLevelControl>(caster, "AudioMicrophoneLevelDisplay");

            Assert.True(meter.GateEnabled);
            Assert.Equal(-35, meter.GateThresholdDb);

            shell.ShowDirectoryRegistrationCommand.Execute(null);
            Assert.Contains("active", stationButton.Classes);
            Assert.DoesNotContain("active", casterButton.Classes);
            Assert.True(station.IsVisible);
            var card = Find<Border>(station, "RegistrationStatusCard");

            Assert.Contains("registration-disabled", card.Classes);
            shell.Station.RegisterInDirectory = true;
            Assert.Contains("registration-error", card.Classes);
            shell.Station.RegistrationDirectoryUrl = "https://directory.example";
            Assert.Contains("registration-ready", card.Classes);
            Assert.DoesNotContain("registration-error", card.Classes);

            return Task.CompletedTask;
        });

    [Fact]
    public Task PlayingDetailHidesDuringPlaybackAndReturnsWhenBuffering()
        => WithWindowAsync((window, shell) =>
        {
            var detail = Find<TextBlock>(window, "PlayingDetail");

            shell.PlayingDetail = null;
            Assert.False(detail.IsVisible);

            shell.PlayingDetail = "Buffered frames: 3";
            Assert.True(detail.IsVisible);
            Assert.Equal(shell.PlayingDetail, detail.Text);

            return Task.CompletedTask;
        });

    [Fact]
    public Task SwitchingVisualizersLeavesOnlyTheSelectedDisplayVisible()
        => WithWindowAsync((window, shell) =>
        {
            shell.ShowTunerCommand.Execute(null);

            var tuner = Find<TunerView>(window, "TunerView");
            Control[] displays =
            [
                Find<AudioSpectrumControl>(tuner, "AudioSpectrumDisplay"),
                Find<AudioWaveformControl>(tuner, "AudioWaveformDisplay"),
                Find<AudioPulseControl>(tuner, "AudioPulseDisplay"),
                Find<AudioSheepControl>(tuner, "AudioSheepDisplay")
            ];

            foreach (var index in new[] { 1, 2, 3, 0 })
            {
                shell.Tuner.VisualizationIndex = index;
                Assert.Same(displays[index], Assert.Single(displays, display => display.IsVisible));
                Assert.Equal(index == 0, shell.Tuner.ShowSpectrumFrequencyLabels);
            }

            return Task.CompletedTask;
        });

    [Fact]
    public Task ConfirmationDialogsDefaultToCancelAndReturnTheSelectedAction()
        => WithWindowAsync(async (window, _) =>
        {
            IDesktopSessionHost host = window;
            var regeneration = host.ConfirmIdentityRegenerationAsync();
            var cancel = DialogButton(window, "Cancel");

            Assert.True(cancel.IsDefault);
            Assert.True(cancel.IsCancel);
            Click(cancel);
            Assert.False(await regeneration);

            var removal = host.ConfirmFavoriteRemovalAsync("Test station");

            Assert.True(DialogButton(window, "Cancel").IsDefault);
            Click(DialogButton(window, "Remove favorite"));
            Assert.True(await removal);
            Assert.Empty(window.OwnedWindows);
        });

    [Fact]
    public Task InvitationDialogDisablesCurrentInstanceDuringBroadcast()
        => WithWindowAsync(async (window, _) =>
        {
            IDesktopSessionHost host = window;
            var busy = host.AskWhereToPlayAsync(canUseCurrent: false);

            Assert.False(DialogButton(window, "Play in current instance").IsEnabled);
            Click(DialogButton(window, "Play in new instance"));
            Assert.Equal(LinkAction.New, await busy);

            var idle = host.AskWhereToPlayAsync(canUseCurrent: true);
            var current = DialogButton(window, "Play in current instance");

            Assert.True(current.IsEnabled);
            Click(current);
            Assert.Equal(LinkAction.Current, await idle);

            var cancelled = host.AskWhereToPlayAsync(canUseCurrent: true);

            Click(DialogButton(window, "Cancel"));
            Assert.Equal(LinkAction.Cancel, await cancelled);
        });

    [Fact]
    public Task SuccessfulConnectionsReplaceTheStatusDotAndErrorsRestoreIt()
        => WithWindowAsync((window, _) =>
        {
            IDesktopSessionHost host = window;

            foreach (var stun in new[] { true, false })
            {
                string prefix = stun ? "StunIndicator" : "ReverseUplinkIndicator";
                var dot = Find<Control>(window, prefix + "Dot");
                var check = Find<Control>(window, prefix + "Check");

                host.SetConnectivityIndicator(stun, "Connected", ConnectivityState.Success);
                Assert.True(check.IsVisible);
                Assert.False(dot.IsVisible);

                host.SetConnectivityIndicator(stun, "Unavailable", ConnectivityState.Error);
                Assert.False(check.IsVisible);
                Assert.True(dot.IsVisible);
                Assert.Contains("connection-error", dot.Classes);
                Assert.DoesNotContain("connection-success", dot.Classes);
            }

            return Task.CompletedTask;
        });

    [Fact]
    public Task RegistrationStateReplacesTheStyleOnTheCardDotAndText()
        => WithWindowAsync((window, _) =>
        {
            static bool IsRegistrationClass(string name) => name.StartsWith("registration-", StringComparison.Ordinal);

            IDesktopSessionHost host = window;
            var station = Find<StationView>(window, "StationView");
            var card = Find<Border>(station, "RegistrationStatusCard");
            var dot = Find<Control>(station, "RegistrationStatusDot");
            var text = Find<TextBlock>(station, "RegistrationStatus");
            (RegistrationVisualState State, string Style)[] transitions =
            [
                (RegistrationVisualState.Ready, "registration-ready"),
                (RegistrationVisualState.Pending, "registration-pending"),
                (RegistrationVisualState.Success, "registration-success"),
                (RegistrationVisualState.Error, "registration-error"),
                (RegistrationVisualState.Disabled, "registration-disabled")
            ];

            foreach (var (state, style) in transitions)
            {
                host.SetRegistrationVisualState(state);
                Assert.Equal(style, Assert.Single(card.Classes, IsRegistrationClass));
                Assert.Equal(style, Assert.Single(dot.Classes, IsRegistrationClass));
                Assert.Equal(style, Assert.Single(text.Classes, IsRegistrationClass));
            }

            return Task.CompletedTask;
        });

    [Fact]
    public Task SessionBadgeReplacesTheStyleOnBothBorderAndText()
        => WithWindowAsync((window, _) =>
        {
            static bool IsBadgeClass(string name) => name.StartsWith("status-", StringComparison.Ordinal);

            IDesktopSessionHost host = window;
            var border = Find<Border>(window, "ModeBadgeBorder");
            var text = Find<TextBlock>(window, "ModeBadge");
            (SessionBadgeState State, string Style)[] transitions =
            [
                (SessionBadgeState.Live, "status-live"),
                (SessionBadgeState.Recast, "status-recast"),
                (SessionBadgeState.Connecting, "status-connecting"),
                (SessionBadgeState.Connected, "status-connected"),
                (SessionBadgeState.LocalPlayback, "status-local"),
                (SessionBadgeState.Ready, "status-ready")
            ];

            foreach (var (state, style) in transitions)
            {
                host.SetBadgeState(state);
                Assert.True(host.HasBadgeState(state));
                Assert.Equal(style, Assert.Single(border.Classes, IsBadgeClass));
                Assert.Equal(style, Assert.Single(text.Classes, IsBadgeClass));
            }

            Assert.False(host.HasBadgeState(SessionBadgeState.Live));
            Assert.Throws<ArgumentOutOfRangeException>(() => host.SetBadgeState((SessionBadgeState)int.MaxValue));
            Assert.True(host.HasBadgeState(SessionBadgeState.Ready));
            text.Classes.Remove("status-ready");
            Assert.False(host.HasBadgeState(SessionBadgeState.Ready));

            return Task.CompletedTask;
        });

    [Fact]
    public Task DirectoryPagingClearsOffPageSelectionsAndKeepsFavoritesAcrossViews()
        => WithWindowAsync(async (window, shell) =>
        {
            var ct = TestContext.Current.CancellationToken;
            await using var directory = await LoopbackDirectory.StartAsync();

            for (var index = 0; index < 11; index++)
            {
                using var identity = StationIdentity.Create();
                using var publisher = new DirectoryPublisher(directory.Client, identity);
                var listing = DirectoryRegistrationSecurityTests.Listing(identity, "caster", 45000 + index);

                Assert.True(await publisher.PublishAsync(listing, () => true, ct));
            }

            shell.ShowDiscoverCommand.Execute(null);
            var discover = shell.Discover;
            var view = Find<DiscoverView>(window, "DiscoverView");

            discover.DirectoryUrl = directory.Address.AbsoluteUri;
            discover.PageSizeIndex = 0;
            await DesktopSessionFixture.ExecuteAsync(discover.ScanDirectoryCommand);
            Assert.True(discover.ShowStationPager);
            Assert.True(discover.CanStationNextPage);
            Assert.False(discover.CanStationPreviousPage);
            var first = discover.Stations!.Cast<DiscoveryTreeItemViewModel>().First();
            window.UpdateLayout();
            Assert.Equal("Page 1 of 2", Find<TextBlock>(view, "StationPageIndicator").Text);

            discover.SelectedStation = first;
            await DesktopSessionFixture.ExecuteAsync(discover.ToggleDiscoveredFavoriteCommand, first);
            Assert.True(first.IsFavorite);
            discover.NextPageCommand.Execute(null);
            Assert.Null(discover.SelectedStation);
            Assert.False(discover.CanTuneSelectedStation);
            Assert.False(discover.CanStationNextPage);
            Assert.True(discover.CanStationPreviousPage);
            Assert.Single(discover.Stations!.Cast<DiscoveryTreeItemViewModel>());
            Assert.False(Find<Button>(view, "StationNextPageButton").IsEnabled);
            Assert.Equal("Page 2 of 2", Find<TextBlock>(view, "StationPageIndicator").Text);

            discover.PreviousPageCommand.Execute(null);
            Assert.Same(first, discover.Stations!.Cast<DiscoveryTreeItemViewModel>().First());
            Assert.True(first.IsFavorite);
            discover.PageSizeIndex = 2;
            Assert.False(discover.ShowStationPager);

            shell.ShowFavoritesCommand.Execute(null);
            var favorites = Find<FavoritesView>(window, "FavoritesView");
            var list = Find<ListBox>(favorites, "FavoritesList");

            Assert.True(favorites.IsVisible);
            window.UpdateLayout();
            Assert.True(Find<Button>(favorites, "FavoriteRefreshButton").IsEnabled);
            var row = Assert.IsType<FavoriteStationRowViewModel>(Assert.Single(list.Items));
            Assert.Equal(first.Group.StationId, row.Station.StationId);
            Assert.True(row.HasDirectory);
            Assert.Equal(directory.Address.AbsoluteUri, row.Station.DirectoryUrl);
        });

    private static T Find<T>(Control parent, string name) where T : Control
        => Assert.IsAssignableFrom<T>(parent.FindControl<T>(name));

    private static Button DialogButton(Window window, string label)
    {
        var dialog = Assert.Single(window.OwnedWindows);
        var panel = Assert.IsType<StackPanel>(dialog.Content);

        return Assert.Single(panel.GetLogicalDescendants().OfType<Button>(), button => Equals(button.Content, label));
    }

    private static void Click(Button button) => button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));

    private async Task WithWindowAsync(Func<MainWindow, MainWindowViewModel, Task> check)
    {
        var root = Directory.CreateTempSubdirectory("openwave-window-");
        var ct = TestContext.Current.CancellationToken;

        try
        {
            var preferences = new DesktopPreferencesStore(Path.Combine(root.FullName, "settings.json"));

            preferences.Save(new DesktopPreferences
            {
                StartupWindowMode = "Centered",
                AdvertisedHostOverride = "127.0.0.1",
                TunerRelayAdvertisedHost = "127.0.0.1"
            });

            await fixture.Session.Dispatch<bool>(async () =>
            {
                var storage = new DesktopSessionCoordinator.SessionStorage(
                    new StationIdentityStore(Path.Combine(root.FullName, "identity.txt")), preferences,
                    new FavoriteStationStore(Path.Combine(root.FullName, "favorites.json")), root.FullName);

                var window = new MainWindow((model, host) => new DesktopSessionCoordinator(model, host, storage,
                    () => Task.FromResult<IReadOnlyList<AudioInputDevice>>([])));
                var closed = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);

                window.Closed += (_, _) => closed.TrySetResult();
                window.Show();

                try
                {
                    await check(window, Assert.IsType<MainWindowViewModel>(window.DataContext));
                }
                finally
                {
                    foreach (var dialog in window.OwnedWindows.ToArray())
                    {
                        dialog.Close();
                    }

                    window.Close();
                    await closed.Task.WaitAsync(TimeSpan.FromSeconds(10), ct);
                }

                return true;
            }, ct);
        }
        finally
        {
            root.Delete(recursive: true);
        }
    }
}
