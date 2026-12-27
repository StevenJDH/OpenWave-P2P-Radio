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
using OpenWave.Desktop.Models;
using OpenWave.Desktop.Services;
using OpenWave.Network.Nodes;
using OpenWave.Protocol.Identity;
using Xunit;
using static OpenWave.Tests.Desktop.DesktopSessionFixture;

namespace OpenWave.Tests.Desktop;

public sealed class DesktopSessionTests
{
    [Fact]
    public async Task WorkspaceSwitchesOnlyResetScrollOnAChange()
    {
        await using var session = new DesktopSessionFixture();
        var shell = session.Shell;

        shell.ShowCasterCommand.Execute(null);
        shell.ShowCasterCommand.Execute(null);
        Assert.True(shell.Caster.IsVisible);
        Assert.Equal(1, session.ScrollResets);

        shell.ShowTunerCommand.Execute(null);
        Assert.True(shell.Tuner.IsVisible);
        Assert.False(shell.Caster.IsVisible);
        shell.ShowDiscoverCommand.Execute(null);
        Assert.True(shell.Discover.IsVisible);
        shell.ShowFavoritesCommand.Execute(null);
        Assert.True(shell.Favorites.IsVisible);
        shell.ShowAboutCommand.Execute(null);
        Assert.True(shell.About.IsVisible);
        Assert.True(shell.About.OpenRepositoryCommand.CanExecute(null));

        shell.ShowDirectoryRegistrationCommand.Execute(null);
        Assert.True(shell.Station.IsVisible);
        Assert.Equal(6, session.ScrollResets);
        Assert.Equal(1, session.RegistrationScrolls);
        shell.ShowStationCommand.Execute(null);
        Assert.Equal(6, session.ScrollResets);
    }

    [Fact]
    public async Task ChangingEndpointRetainsIdentityUntilRegenerationIsConfirmed()
    {
        await using var session = new DesktopSessionFixture();
        var station = session.Shell.Station;

        Assert.True(StationInvite.TryParse(station.Invitation, out var initial));
        Assert.NotNull(initial);

        station.AdvertisedHost = "radio.example:45000";
        Assert.True(StationInvite.TryParse(station.Invitation, out var moved));
        Assert.Equal(initial with { Host = "radio.example", Port = 45000 }, moved);
        await ExecuteAsync(station.RegenerateIdentityCommand);
        Assert.True(StationInvite.TryParse(station.Invitation, out var unchanged));
        Assert.Equal(moved, unchanged);

        session.Confirm = true;
        await ExecuteAsync(station.RegenerateIdentityCommand);
        Assert.True(StationInvite.TryParse(station.Invitation, out var replacement));
        Assert.NotNull(replacement);
        Assert.NotEqual(initial.StationId, replacement.StationId);
        Assert.NotEqual(initial.PublicKey, replacement.PublicKey);
        Assert.Equal(45000, replacement.Port);
    }

    [Fact]
    public async Task SharingTracksSelectedFormatAndRejectsAnInvalidEndpoint()
    {
        await using var session = new DesktopSessionFixture();
        var station = session.Shell.Station;

        await ExecuteAsync(station.CopyShareCommand);
        Assert.Equal(station.Invitation, session.Clipboard);
        station.StationName = "Radio & Music";
        station.SelectMarkdownCommand.Execute(null);
        Assert.True(station.ShowShareMarkdownPreview);
        station.SelectMarkdownButton2Command.Execute(null);
        Assert.Contains("openwave-listen-st.svg", station.ShareSnippet);
        station.SelectMarkdownBannerCommand.Execute(null);
        Assert.Contains("openwave-listen-banner.svg", station.ShareSnippet);
        station.SelectMarkdownBanner2Command.Execute(null);
        Assert.Contains("openwave-listen-banner-st.svg", station.ShareSnippet);
        station.SelectMarkdownButtonCommand.Execute(null);
        Assert.Contains("openwave-listen.svg", station.ShareSnippet);

        station.SelectHtmlCommand.Execute(null);
        station.SelectHtmlCompactButtonCommand.Execute(null);
        Assert.True(station.ShowShareHtmlCompactPreview);
        Assert.Contains("openwave-listen-compact.svg", station.ShareSnippet);
        station.SelectHtmlCompact2Command.Execute(null);
        Assert.Contains("openwave-listen-compact-st.svg", station.ShareSnippet);
        station.SelectHtmlCardCommand.Execute(null);
        Assert.True(station.ShowShareHtmlCardPreview);
        Assert.False(station.ShowShareMarkdownPreview);
        await ExecuteAsync(station.CopyShareCommand);
        string? copied = session.Clipboard;

        Assert.Equal(station.ShareSnippet, copied);
        station.AdvertisedHost = "localhost:65536";
        Assert.False(station.CanCopyStationShare);
        Assert.False(station.ShowSharePreviewPanel);
        await ExecuteAsync(station.CopyShareCommand);
        Assert.Equal(copied, session.Clipboard);

        station.AdvertisedHost = "127.0.0.1";
        station.SelectUrlCommand.Execute(null);
        Assert.True(station.ShowInviteOutput);
        Assert.True(station.CanCopyStationShare);
    }

    [Fact]
    public async Task IdleRegistrationTracksConsentAndDirectoryValidity()
    {
        await using var session = new DesktopSessionFixture();
        var station = session.Shell.Station;

        Assert.Equal(RegistrationVisualState.Disabled, session.RegistrationState);
        station.RegisterInDirectory = true;
        station.RegistrationDirectoryUrl = "http://directory.example";
        Assert.Equal(RegistrationVisualState.Error, session.RegistrationState);
        station.RegistrationDirectoryUrl = "https://directory.example";
        Assert.Equal(RegistrationVisualState.Ready, session.RegistrationState);
        Assert.Contains("broadcasting starts", station.RegistrationStatus);
        station.RegisterTunerRelays = true;
        Assert.Contains("broadcasting or relaying", station.RegistrationStatus);
        station.RegisterInDirectory = false;
        Assert.Contains("peer relaying", station.RegistrationStatus);
        Assert.False(station.ShowApplyRegistrationDirectoryUrl);

        var saved = await session.CloseAsync();
        Assert.False(saved.RegisterInDirectory);
        Assert.True(saved.RegisterTunerRelays);
        Assert.Equal("https://directory.example", saved.RegistrationDirectoryUrl);
    }

    [Fact]
    public async Task InvalidSavedSettingsFallBackToSupportedValues()
    {
        await using var session = new DesktopSessionFixture(new DesktopPreferences
        {
            StartupWindowMode = "Normal",
            AudioVisualizationStyle = 10,
            DiscoverPageSizeIndex = -1,
            CasterMaxPeers = -1,
            TunerRelayPeerKiBPerSecond = int.MaxValue,
            LocalPlaybackSourceIndex = 99,
            RecastSourceIndex = -1,
            MicrophoneNoiseSuppressionStrengthPercent = 120,
            MicrophoneNoiseGateThresholdDb = -100
        });
        var shell = session.Shell;

        Assert.Equal("Normal", session.WindowMode);
        Assert.Equal(0, shell.Tuner.VisualizationIndex);
        Assert.Equal(1, shell.Discover.PageSizeIndex);
        Assert.Equal(0, shell.Caster.RecastSourceIndex);
        Assert.Equal(0, shell.Tuner.LocalSourceIndex);
        Assert.Equal(MicrophoneNoiseGate.MinimumThresholdDb, session.Threshold);
        Assert.Equal(100d, shell.Caster.NoiseSuppressionStrength);

        var saved = await session.CloseAsync();
        Assert.Equal(RadioNodeLimits.DefaultDesktopPeers, saved.CasterMaxPeers);
        Assert.Equal(RadioNodeLimits.DefaultPeerKiBPerSecond, saved.TunerRelayPeerKiBPerSecond);
    }

    [Fact]
    public async Task MissingInputCanRecoverAfterAnEnumerationFailure()
    {
        await using var session = new DesktopSessionFixture(new DesktopPreferences { AudioInputDeviceId = "studio" });
        var caster = session.Shell.Caster;

        Assert.Contains("Saved input unavailable", caster.SelectedInputDevice?.ToString());
        session.DeviceError = new IOException("Device busy");
        await ExecuteAsync(caster.RefreshInputDevicesCommand);
        Assert.Contains("Device busy", caster.CasterInputDeviceStatusText);
        Assert.True(caster.CanRefreshCasterInputDevices);

        session.DeviceError = null;
        session.Devices = [new("default", "Built-in", "Test", true), new("studio", "Studio", "Test", false)];
        await ExecuteAsync(caster.RefreshInputDevicesCommand);
        Assert.Equal("Studio", caster.SelectedInputDevice?.ToString());
        Assert.False(caster.ShowCasterInputDeviceStatus);
        caster.SelectedInputDevice = caster.InputDevices!.Cast<object>().First();

        var saved = await session.CloseAsync();
        Assert.Null(saved.AudioInputDeviceId);
    }

    [Fact]
    public async Task RecordingQualityAndAudioControlsSurviveShutdownIndependently()
    {
        await using var session = new DesktopSessionFixture();
        var caster = session.Shell.Caster;
        var tuner = session.Shell.Tuner;

        caster.RecordingQualityIndex = 3;
        tuner.RecordingQualityIndex = 0;
        caster.RecordingFormatIndex = 1;
        caster.RecordingQualityIndex = 0;
        caster.RecordingFormatIndex = 0;
        Assert.Equal(3, caster.RecordingQualityIndex);
        Assert.Equal(0, tuner.RecordingQualityIndex);
        caster.NoiseGateEnabled = true;
        Assert.NotNull(session.SetThreshold);
        session.SetThreshold(-35);
        Assert.True(caster.CanMicrophoneGateThreshold);
        Assert.Equal(-35, session.Threshold);
        caster.NoiseSuppressionEnabled = true;
        caster.NoiseSuppressionStrength = 45;
        Assert.True(caster.CanMicrophoneSuppressionStrength);
        tuner.VisualizationIndex = 3;
        Assert.Equal(3, session.SpectrumStyle);
        Assert.False(tuner.ShowSpectrumFrequencyLabels);

        var saved = await session.CloseAsync();
        Assert.Equal(3, saved.CasterRecordingQualities[".mp3"]);
        Assert.Equal(0, saved.TunerRecordingQualities[".mp3"]);
        Assert.Equal(-35, saved.MicrophoneNoiseGateThresholdDb);
        Assert.Equal(45, saved.MicrophoneNoiseSuppressionStrengthPercent);
        Assert.Equal(3, saved.AudioVisualizationStyle);
    }

    [Fact]
    public async Task SourcePickerDoesNotOverwriteANewerSelection()
    {
        await using var session = new DesktopSessionFixture();
        var shell = session.Shell;
        var picker = new TaskCompletionSource<string?>(TaskCreationOptions.RunContinuationsAsynchronously);

        session.PickSource = () => picker.Task;
        var pending = ExecuteAsync(shell.Caster.BrowseRecastCommand);

        shell.Caster.RecastSourceIndex = 1;
        shell.Caster.RecastPath = "changed-folder";
        picker.SetResult("stale.mp3");
        await pending;
        Assert.Equal("changed-folder", shell.Caster.RecastPath);

        session.PickSource = () => Task.FromResult<string?>("local.flac");
        await ExecuteAsync(shell.Tuner.BrowseLocalCommand);
        Assert.Equal("local.flac", shell.Tuner.LocalFilePath);
        session.PickSource = () => Task.FromResult<string?>(null);
        await ExecuteAsync(shell.Tuner.BrowseLocalCommand);
        Assert.Equal("local.flac", shell.Tuner.LocalFilePath);
    }

    [Fact]
    public async Task InvalidBroadcastEndpointLeavesBothRolesAvailable()
    {
        await using var session = new DesktopSessionFixture();
        var shell = session.Shell;

        shell.Station.AdvertisedHost = "127.0.0.1:65536";
        await ExecuteAsync(shell.Caster.GoLiveCommand);
        Assert.Contains("valid IPv4 address", shell.ConnectionStatus);
        Assert.True(shell.Caster.CanGoLive);
        Assert.True(shell.Caster.CanRecast);
        Assert.True(shell.Tuner.CanJoin);
        Assert.False(shell.CanStopSession);

        shell.Station.AdvertisedHost = "127.0.0.1";
        Assert.True(StationInvite.TryParse(shell.Station.Invitation, out _));
    }

    [Fact]
    public async Task MissingSourceReleasesTheRecastAndLocalPlaybackControls()
    {
        await using var session = new DesktopSessionFixture();
        var shell = session.Shell;
        string path = Path.Combine(session.Root, "missing.wav");

        shell.Caster.RecastPath = path;
        await ExecuteAsync(shell.Caster.RecastCommand);
        Assert.Contains("Playlist audio file is missing", shell.ConnectionStatus);
        Assert.True(shell.Caster.CanBrowseRecast);
        Assert.True(shell.Caster.CanRecast);

        shell.Tuner.LocalFilePath = path;
        await ExecuteAsync(shell.Tuner.PlayLocalCommand);
        Assert.Contains("Playlist audio file is missing", shell.ConnectionStatus);
        Assert.True(shell.Tuner.CanPlayLocal);
        Assert.True(shell.Tuner.CanJoin);
        Assert.False(shell.CanStopSession);
    }

    [Fact]
    public async Task ChangingPlaybackOptionsWhileIdleOnlyUpdatesTheSavedPreferences()
    {
        await using var session = new DesktopSessionFixture();
        var shell = session.Shell;

        shell.Caster.RecordingEnabled = true;
        await ExecuteAsync(shell.Caster.ToggleRecordingCommand);
        shell.Tuner.RecordingEnabled = true;
        await ExecuteAsync(shell.Tuner.ToggleRecordingCommand);
        shell.Caster.ShuffleRecast = true;
        shell.Caster.RepeatRecast = false;
        shell.Caster.UpdateRecastOptionsCommand.Execute(null);
        shell.Caster.MonitorRecastLocally = true;
        shell.Caster.UpdateRecastMonitorCommand.Execute(null);
        shell.Tuner.ShuffleLocal = true;
        shell.Tuner.RepeatLocal = true;
        shell.Tuner.UpdateLocalOptionsCommand.Execute(null);

        Assert.False(shell.CanStopSession);
        Assert.Empty(Directory.EnumerateFiles(session.Root, "*.openwave.json"));
        var saved = await session.CloseAsync();

        Assert.True(saved.CasterRecordEnabled);
        Assert.True(saved.TunerRecordEnabled);
        Assert.True(saved.ShuffleRecast);
        Assert.False(saved.RepeatRecast);
        Assert.True(saved.MonitorRecastLocally);
        Assert.True(saved.ShuffleLocalPlayback);
        Assert.True(saved.RepeatLocalPlayback);
    }

    [Fact]
    public async Task RecastPreviewReadsTheFolderWithoutStartingAudio()
    {
        await using var session = new DesktopSessionFixture();
        var caster = session.Shell.Caster;
        var folder = Directory.CreateDirectory(Path.Combine(session.Root, "playlist"));

        caster.RecastSourceIndex = 1;
        caster.RecastPath = folder.FullName;
        await ExecuteAsync(caster.PreviewRecastCommand);
        Assert.Contains("No audio files", caster.RecastQueueInfoText);
        await File.WriteAllBytesAsync(Path.Combine(folder.FullName, "song.mp3"), [1, 2, 3], TestContext.Current.CancellationToken);
        await ExecuteAsync(caster.PreviewRecastCommand);
        Assert.Contains("song.mp3", caster.RecastQueueInfoText);
        Assert.True(caster.CanGoLive);
    }
}
