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

using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Input.Raw;
using Avalonia.Interactivity;
using Avalonia.Media.Imaging;
using Avalonia.VisualTree;
using OpenWave.Audio.Microphone;
using OpenWave.Audio.Visualization;
using OpenWave.Desktop.Controls;
using OpenWave.Desktop.Infrastructure;
using OpenWave.Desktop.ViewModels;
using OpenWave.Desktop.Views;
using OpenWave.Network.Discovery;
using OpenWave.Protocol.Identity;
using OpenWave.Tests.Discovery;
using Xunit;

namespace OpenWave.Tests.Desktop;

[Collection("Desktop rendering")]
public sealed class DesktopRenderingTests(DesktopRenderingFixture fixture)
{
    [Fact]
    public async Task SettingsOffersUpdateOnlyForAnOpenWaveHandlerAtAnotherLocation()
    {
        await using var profile = new DesktopSessionFixture();
        await fixture.Session.Dispatch<bool>(async () =>
        {
            var settings = profile.Shell.Settings;
            var stale = new UrlHandlerRegistration(UrlHandlerState.DifferentPath, "old");
            var registration = stale;
            var notifications = new List<string>();
            UrlHandlerRegistration? updated = null;

            settings.Configure(() => registration, expected =>
            {
                updated = expected;
                registration = new(UrlHandlerState.Current);
            }, _ => throw new InvalidOperationException(), () => false, (title, _, _) => notifications.Add(title));

            var view = new SettingsView { DataContext = profile.Shell };
            var window = new Window { Content = view, Width = 800, Height = 600 };

            try
            {
                window.Show();
                var primary = view.FindControl<Button>("RegisterUrlHandlerButton")!;
                var remove = view.FindControl<Button>("UnregisterUrlHandlerButton")!;

                await settings.RefreshAsync();
                Assert.Equal("Update URL handler", primary.Content);
                Assert.True(primary.IsEnabled);
                Assert.False(remove.IsEnabled);
                await settings.ChangeAsync(false);
                Assert.Empty(notifications);

                await settings.ChangeAsync(true);
                Assert.Equal(stale, updated);
                Assert.Equal("URL handler updated", Assert.Single(notifications));
                Assert.Equal("Register URL handler", primary.Content);
                Assert.False(primary.IsEnabled);
                Assert.True(remove.IsEnabled);
            }
            finally
            {
                window.Close();
            }

            return true;
        }, TestContext.Current.CancellationToken);
    }

    [Fact]
    public async Task WorkspaceButtonsUseSessionCommandsAndStationFieldsTrackTheInvitation()
    {
        await using var profile = new DesktopSessionFixture();
        await fixture.Session.Dispatch(() =>
        {
            var shell = profile.Shell;
            var station = new StationView();
            var caster = new CasterView();
            var tuner = new TunerView();
            var favorites = new FavoritesView();
            var discover = new DiscoverView();
            var settings = new SettingsView();
            var about = new AboutView();
            var window = new Window
            {
                DataContext = shell,
                Width = 1100,
                Height = 720,
                Content = new Grid { Children = { station, caster, tuner, favorites, discover, settings, about } }
            };

            try
            {
                window.Show();
                Assert.Same(shell.Station.SelectMarkdownCommand, station.FindControl<Button>("ShareMarkdownButton")?.Command);
                Assert.Same(shell.Caster.GoLiveCommand, caster.FindControl<Button>("GoLiveButton")?.Command);
                Assert.Same(shell.Tuner.JoinCommand, tuner.FindControl<Button>("JoinButton")?.Command);
                Assert.Same(shell.Favorites.AddCommand, favorites.FindControl<Button>("FavoriteAddButton")?.Command);
                Assert.Same(shell.Discover.ScanDirectoryCommand, discover.FindControl<Button>("ScanDirectoryButton")?.Command);
                Assert.Same(shell.Settings.RegisterCommand, settings.FindControl<Button>("RegisterUrlHandlerButton")?.Command);
                Assert.Same(shell.About.OpenRepositoryCommand, about.FindControl<Button>("AboutRepositoryButton")?.Command);

                var output = station.FindControl<TextBox>("InviteOutput");

                Assert.NotNull(output);
                Assert.True(output.IsReadOnly);
                Assert.Equal(shell.Station.Invitation, output.Text);
                shell.Station.AdvertisedHost = "127.0.0.1:45000";
                Assert.Contains("45000", output.Text);
                shell.Station.SelectMarkdownCommand.Execute(null);
                Assert.False(output.IsVisible);
                Assert.Equal(shell.Station.ShareSnippet, station.FindControl<TextBox>("ShareSnippetOutput")?.Text);
            }
            finally
            {
                window.DataContext = null;
                window.Close();
            }
        }, TestContext.Current.CancellationToken);
    }

    [Fact]
    public async Task PlaybackControlsRespondToAudioAndResetBetweenSessions()
    {
        await fixture.Session.Dispatch(() =>
        {
            var bands = new float[AudioSpectrumAnalyzer.BandCount];
            var envelope = new float[AudioSpectrumAnalyzer.WaveformPointCount];

            Array.Fill(envelope, 0.75f);
            bands[3] = 1f;
            bands[14] = 0.8f;
            bands[27] = 0.9f;

            var spectrum = new AudioSpectrumControl();
            var waveform = new AudioWaveformControl();
            var pulse = new AudioPulseControl();
            var sheep = new AudioSheepControl();

            CheckReset(spectrum, () => spectrum.SetLevels(bands), spectrum.Clear);
            CheckReset(waveform, () => waveform.SetAudio(bands, envelope), waveform.Clear);
            CheckReset(pulse, () => pulse.SetAudio(bands), pulse.Clear);
            CheckReset(sheep, () => sheep.SetAudio(bands, envelope), sheep.Clear);

            Assert.Throws<ArgumentException>(() => spectrum.SetLevels([]));
            Assert.Throws<ArgumentException>(() => waveform.SetAudio(bands, []));
            Assert.Throws<ArgumentException>(() => waveform.SetAudio([], envelope));
        }, TestContext.Current.CancellationToken);
    }

    [Fact]
    public async Task MicrophoneMeterClampsThresholdAndClearsPeakAndGateState()
    {
        await fixture.Session.Dispatch(() =>
        {
            var meter = new AudioMicrophoneLevelControl { GateEnabled = true, GateThresholdDb = -100 };

            Assert.Equal(MicrophoneNoiseGate.MinimumThresholdDb, meter.GateThresholdDb);
            meter.GateThresholdDb = 0;
            Assert.Equal(MicrophoneNoiseGate.MaximumThresholdDb, meter.GateThresholdDb);
            meter.GateThresholdDb = -35;
            CheckReset(meter, () =>
            {
                meter.SetLevels(new MicrophoneInputLevels(0.35f, 0.1f, 1f, 0.5f, true));
                meter.SetGateDetector(-20, true);
            }, meter.Clear);
            Assert.Equal(-35, meter.GateThresholdDb);
        }, TestContext.Current.CancellationToken);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task FavoriteStarKeepsRightClicksAndDoubleTapsOutOfTheStationTree(bool expanded)
    {
        await fixture.Session.Dispatch(() =>
        {
            var shell = new MainWindowViewModel(_ => Task.CompletedTask);
            var first = CreateStationRow();
            var second = CreateStationRow();
            var clicks = 0;

            shell.Discover.ToggleDiscoveredFavoriteCommand = new RelayCommand(() => clicks++);
            shell.Discover.Stations = new[] { first, second };
            shell.Discover.ShowStationEmptyMessage = false;

            var view = new DiscoverView { DataContext = shell };
            var window = new Window { Width = 1100, Height = 1000, Content = view };

            try
            {
                window.Show();
                var tree = Assert.IsType<TreeView>(view.FindControl<TreeView>("StationsList"));

                shell.Discover.SelectedStation = first;
                window.UpdateLayout();

                Assert.Same(first, tree.SelectedItem);
                var row = Assert.Single(tree.GetVisualDescendants().OfType<TreeViewItem>(),
                    item => ReferenceEquals(item.DataContext, second));

                row.IsExpanded = expanded;
                window.UpdateLayout();

                var star = Assert.Single(row.GetVisualDescendants().OfType<Button>(),
                    button => ReferenceEquals(button.CommandParameter, second));
                var center = star.TranslatePoint(new Point(star.Bounds.Width / 2, star.Bounds.Height / 2), window)!.Value;
                PointerPressedEventArgs? press = null;
                PointerReleasedEventArgs? release = null;

                star.AddHandler(InputElement.PointerPressedEvent, (_, e) => press = e, RoutingStrategies.Bubble, true);
                star.AddHandler(InputElement.PointerReleasedEvent, (_, e) => release = e, RoutingStrategies.Bubble, true);
                window.MouseMove(center);
                window.MouseDown(center, MouseButton.Right);
                window.MouseUp(center, MouseButton.Right);

                Assert.NotNull(press);
                Assert.NotNull(release);
                Assert.True(press.Handled);
                Assert.True(release.Handled);
                Assert.Same(first, tree.SelectedItem);
                Assert.Same(first, shell.Discover.SelectedStation);
                Assert.Equal(0, clicks);

                // Use a real click for hit testing, then route the gesture without relying on double-click timing.
                window.MouseDown(center, MouseButton.Left);
                window.MouseUp(center, MouseButton.Left);
                Assert.Equal(1, clicks);

                var gesture = new TappedEventArgs(InputElement.DoubleTappedEvent, press!);

                star.RaiseEvent(gesture);
                Assert.True(gesture.Handled);
                Assert.Equal(expanded, row.IsExpanded);
            }
            finally
            {
                window.Close();
            }
        }, TestContext.Current.CancellationToken);
    }

    private static DiscoveryTreeItemViewModel CreateStationRow()
    {
        using var station = StationIdentity.Create();
        var announcement = DirectoryRegistrationSecurityTests.Listing(station, "caster");
        var row = new DiscoveryTreeItemViewModel(new StationDiscoveryCatalog().Add(announcement).Group);

        row.Refresh();

        return row;
    }

    [Fact]
    public async Task GateDragChangesTheThresholdOnlyInTheGateRowAndStopsOnRelease()
    {
        await fixture.Session.Dispatch(() =>
        {
            var meter = new AudioMicrophoneLevelControl { GateEnabled = true, GateThresholdDb = -40 };
            var window = new Window { Width = 306, Height = 100, Content = meter };
            var changes = new List<int>();

            meter.GateThresholdDragged += changes.Add;

            try
            {
                window.Show();
                var center = meter.Bounds.Width / 2;
                Point At(double x, double y) => meter.TranslatePoint(new Point(x, y), window)!.Value;

                window.MouseDown(At(center, 10), MouseButton.Left);
                window.MouseUp(At(center, 10), MouseButton.Left);
                Assert.Empty(changes);

                window.MouseDown(At(center, 66), MouseButton.Left);
                Assert.Equal(-30, meter.GateThresholdDb);
                window.MouseMove(At(1, 10), RawInputModifiers.LeftMouseButton);
                Assert.Equal(MicrophoneNoiseGate.MinimumThresholdDb, meter.GateThresholdDb);
                window.MouseUp(At(meter.Bounds.Width - 1, 10), MouseButton.Left);
                window.MouseMove(At(center, 66));

                Assert.Equal(MicrophoneNoiseGate.MaximumThresholdDb, meter.GateThresholdDb);
                Assert.Equal(new[] { -30, MicrophoneNoiseGate.MinimumThresholdDb, MicrophoneNoiseGate.MaximumThresholdDb }, changes);
            }
            finally
            {
                window.Close();
            }
        }, TestContext.Current.CancellationToken);
    }

    [Fact]
    public async Task BundledSharingImagesPreserveTheHostedViewboxes()
    {
        await fixture.Session.Dispatch(() =>
        {
            foreach (var style in new[] { "", "-st", "-banner", "-banner-st", "-compact", "-compact-st" })
            {
                var image = StationSharePreviewImage.Load($"openwave-listen{style}.svg");
                var compact = style.StartsWith("-compact", StringComparison.Ordinal);

                Assert.NotNull(image.Drawing);
                Assert.Equal(compact ? new Size(329, 54) : new Size(509, 120), image.Size);
            }

            var tower = StationSharePreviewImage.Load("openwave-radio-tower.svg");

            Assert.Equal(new Rect(12, 10, 76, 80), tower.Viewbox);
        }, TestContext.Current.CancellationToken);
    }

    // Compare frames within one renderer so the test needs no OS-specific reference images.
    private static void CheckReset(Control control, Action update, Action clear)
    {
        var size = new Size(640, 200);

        control.Measure(size);
        control.Arrange(new Rect(size));
        clear();

        var idle = Capture(control);

        update();
        Assert.NotEqual(idle, Capture(control));
        clear();
        Assert.Equal(idle, Capture(control));
    }

    private static byte[] Capture(Control control)
    {
        using var bitmap = new RenderTargetBitmap(new PixelSize(640, 200));

        using (var context = bitmap.CreateDrawingContext())
        {
            control.Render(context);
        }

        using var output = new MemoryStream();

        bitmap.Save(output, PngBitmapEncoderOptions.Default);

        return output.ToArray();
    }
}
