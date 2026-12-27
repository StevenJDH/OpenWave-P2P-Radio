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

using System.Text.Json;
using OpenWave.Media.FFmpeg;
using OpenWave.Media.Files;
using OpenWave.Media.Playback;
using OpenWave.Recording;
using OpenWave.Tests.Media;
using Xunit;
using static OpenWave.Tests.Desktop.DesktopSessionFixture;

namespace OpenWave.Tests.Desktop;

public sealed class DesktopPlaybackTests
{
    [Fact]
    public async Task OfflinePlaybackCanRepeatFinishAndRestartWithOnlyOneRuntimeWarning()
    {
        await using var session = new DesktopSessionFixture();
        var shell = session.Shell;
        var tuner = shell.Tuner;

        tuner.LocalFilePath = await FfmpegTestRuntime.CreateTrackAsync(session.Root);
        tuner.RepeatLocal = true;
        await ExecuteAsync(tuner.PlayLocalCommand);
        await session.WaitUntilAsync(() => session.Audio.Audible > 24);

        Assert.Equal("OFFLINE RECORDING", shell.PlayingMode);
        Assert.Equal("Track 1 of 1", shell.PlayingDetail);
        Assert.Equal("Local playback. No network connection required.", shell.ConnectionStatus);
        Assert.True(shell.ShowPlayingTrackPanel);
        Assert.Contains("Opening", shell.PlayingTrackTitle);
        Assert.False(tuner.Relay.CanCopy);
        tuner.RepeatLocal = false;
        tuner.UpdateLocalOptionsCommand.Execute(null);
        await session.WaitUntilAsync(() => shell.ModeBadgeText == "PLAYBACK FINISHED");
        await ExecuteAsync(shell.StopCommand);
        Assert.False(shell.ShowPlayingTrackPanel);

        var frames = session.Audio.Audible;

        await ExecuteAsync(tuner.PlayLocalCommand);
        await session.WaitUntilAsync(() => session.Audio.Audible > frames);
        await ExecuteAsync(shell.StopCommand);
        Assert.Equal(FfmpegRuntime.UsesSystemFfmpeg ? 1 : 0,
            session.Notifications.Count(item => item.Title == "Using system FFmpeg"));
    }

    [Fact]
    public async Task AFailedMonitorCanBeRetriedWithoutInterruptingRecast()
    {
        await using var session = new DesktopSessionFixture();
        var shell = session.Shell;
        var caster = shell.Caster;

        caster.RecastPath = await FfmpegTestRuntime.CreateTrackAsync(session.Root);
        caster.MonitorRecastLocally = false;
        caster.RepeatRecast = true;
        await ExecuteAsync(caster.RecastCommand);
        await session.WaitUntilAsync(() => shell.ShowPlayingTrackPanel);
        Assert.Empty(session.Audio.Attempts);

        session.Audio.Failures.Enqueue(new IOException("No speakers"));
        caster.MonitorRecastLocally = true;
        caster.UpdateRecastMonitorCommand.Execute(null);
        await session.WaitUntilAsync(() => caster.ShowRecastMonitorError);
        Assert.Contains("No speakers", caster.RecastMonitorErrorText);
        Assert.Contains("RECAST", shell.PlayingMode);
        Assert.True(shell.CanStopSession);

        caster.MonitorRecastLocally = true;
        caster.UpdateRecastMonitorCommand.Execute(null);
        await session.WaitUntilAsync(() => session.Audio.Audible > 0);
        Assert.False(caster.ShowRecastMonitorError);
        caster.RepeatRecast = false;
        caster.UpdateRecastOptionsCommand.Execute(null);
        await session.WaitUntilAsync(() => shell.PlayingMode == "Recast complete");
        Assert.False(shell.CanStopSession);
        Assert.True(shell.CanNavTuner);
    }

    [Fact]
    public async Task RecordingAnActiveRecastPreservesTheTrackAndLeavesPlaybackRunning()
    {
        await using var session = new DesktopSessionFixture();
        await using var listener = new DesktopSessionFixture();
        var caster = session.Shell.Caster;
        var tuner = listener.Shell.Tuner;

        caster.RecastPath = await FfmpegTestRuntime.CreateTrackAsync(session.Root);
        caster.RepeatRecast = true;
        await ExecuteAsync(caster.RecastCommand);
        await session.WaitUntilAsync(() => session.Shell.ShowPlayingTrackPanel);
        tuner.Invitation = session.Shell.Station.Invitation;
        tuner.RecordingFormatIndex = 2;
        await ExecuteAsync(tuner.JoinCommand);
        await listener.WaitUntilAsync(() => listener.Audio.Audible > 0 &&
            listener.Shell.PlayingTrackTitle == session.Shell.PlayingTrackTitle);

        tuner.RecordingEnabled = true;
        await ExecuteAsync(tuner.ToggleRecordingCommand);
        var before = listener.Audio.Audible;

        await listener.WaitUntilAsync(() => listener.Audio.Audible >= before + 12);
        var tracks = await StopAndReadRecastRecordingAsync(listener);

        Assert.False(tracks[0].IsStandby);
        Assert.Equal(session.Shell.PlayingTrackTitle, tracks[0].Title);
        Assert.Equal(session.Shell.PlayingTrackArtist, tracks[0].Artist);

        var after = listener.Audio.Audible;

        await listener.WaitUntilAsync(() => listener.Audio.Audible > after);
    }

    [Fact]
    public async Task ListeningToAnEmptyFolderRecastResumesWithTheNewTrackAndItsMetadata()
    {
        await using var session = new DesktopSessionFixture();
        await using var listener = new DesktopSessionFixture();
        string track = await FfmpegTestRuntime.CreateTrackAsync(session.Root);
        string queue = Directory.CreateDirectory(Path.Combine(session.Root, "incoming")).FullName;
        var caster = session.Shell.Caster;
        var tuner = listener.Shell;

        caster.RecastSourceIndex = (int)RecastSourceKind.Folder;
        caster.RecastPath = queue;
        caster.RepeatRecast = true;
        caster.MonitorRecastLocally = true;
        await ExecuteAsync(caster.RecastCommand);
        await session.WaitUntilAsync(() => session.Shell.PlayingMode?.Contains("STANDBY", StringComparison.Ordinal) == true);
        tuner.Tuner.Invitation = session.Shell.Station.Invitation;
        tuner.Tuner.RecordingFormatIndex = 2;
        tuner.Tuner.RecordingEnabled = true;
        await ExecuteAsync(tuner.Tuner.JoinCommand);
        await listener.WaitUntilAsync(() => tuner.ModeBadgeText == "CONNECTED · STANDBY" &&
            listener.Audio.Played >= 12);
        Assert.Equal("Connected. Station in standby. Recording paused.", tuner.ConnectionStatus);
        Assert.Equal("Playback will resume automatically.", tuner.PlayingDetail);
        Assert.Contains("Verified packets:", tuner.PeerDetails);
        Assert.Contains("Played:", tuner.PeerDetails);
        Assert.Contains("Concealed:", tuner.PeerDetails);
        Assert.True(tuner.ShowPlayingTrackPanel);
        Assert.False(tuner.ShowPlayingTrackArtist);
        Assert.True(tuner.Tuner.RecordingEnabled);

        var standbyFrames = listener.Audio.Played;
        File.Move(track, Path.Combine(queue, Path.GetFileName(track)));
        await listener.WaitUntilAsync(() => listener.Audio.Audible >= 12 && session.Audio.Audible > 0 &&
            tuner.ShowPlayingTrackPanel && tuner.ModeBadgeText == "CONNECTED · PLAYING" &&
            tuner.PlayingTrackTitle == session.Shell.PlayingTrackTitle);
        Assert.Equal("↻ RECAST", tuner.PlayingMode);
        Assert.Equal("Connected. Receiving verified audio and playing.", tuner.ConnectionStatus);
        Assert.Null(tuner.PlayingDetail);
        Assert.Contains("Played:", tuner.PeerDetails);
        Assert.Contains("Opening", tuner.PlayingTrackTitle);
        Assert.Equal(session.Shell.PlayingTrackArtist, tuner.PlayingTrackArtist);

        var tracks = await StopAndReadRecastRecordingAsync(listener, standbyFrames);

        Assert.Single(tracks, entry => entry.IsStandby);
        Assert.True(tracks[0].IsStandby);
        Assert.Equal(0, tracks[0].OffsetMilliseconds);
        Assert.Contains(tracks, entry => !entry.IsStandby &&
            entry.Title == tuner.PlayingTrackTitle && entry.Artist == tuner.PlayingTrackArtist);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task OfflinePlaybackCanResumeOrFinishWhileWaitingForPlayableAudio(bool replace)
    {
        await using var session = new DesktopSessionFixture();
        var shell = session.Shell;
        var tuner = shell.Tuner;
        string track = await FfmpegTestRuntime.CreateTrackAsync(session.Root);
        string folder = Directory.CreateDirectory(Path.Combine(session.Root, "playlist")).FullName;
        string broken = Path.Combine(folder, "broken.wav");

        await File.WriteAllTextAsync(broken, "Invalid audio", TestContext.Current.CancellationToken);
        tuner.LocalSourceIndex = (int)RecastSourceKind.Folder;
        tuner.LocalFilePath = folder;
        tuner.RepeatLocal = true;
        await ExecuteAsync(tuner.PlayLocalCommand);
        await session.WaitUntilAsync(() => shell.ModeBadgeText == "PLAYBACK WAITING");
        Assert.Equal("OFFLINE RECORDING", shell.PlayingMode);
        Assert.Equal("Local playback is paused.", shell.ConnectionStatus);
        Assert.Equal(0, session.Audio.Played);
        Assert.False(tuner.Relay.CanCopy);

        if (replace)
        {
            File.Move(track, Path.Combine(folder, Path.GetFileName(track)));
            await session.WaitUntilAsync(() => session.Audio.Audible > 0);
            Assert.Contains("Opening", shell.PlayingTrackTitle);
        }

        tuner.RepeatLocal = false;
        tuner.UpdateLocalOptionsCommand.Execute(null);
        await session.WaitUntilAsync(() => shell.ModeBadgeText == "PLAYBACK FINISHED");
        await ExecuteAsync(shell.StopCommand);
        Assert.False(shell.CanStopSession);
    }

    [Fact]
    public async Task PickerErrorsAndAnUnreadablePlaylistCanBeCorrectedBeforeBroadcast()
    {
        await using var session = new DesktopSessionFixture();
        var shell = session.Shell;
        var caster = shell.Caster;

        session.PickSource = () => throw new IOException("Unable to browse");
        await ExecuteAsync(caster.BrowseRecastCommand);
        Assert.Contains("Unable to browse", shell.ConnectionStatus);
        await ExecuteAsync(shell.Tuner.BrowseLocalCommand);
        Assert.Contains("Unable to browse", shell.ConnectionStatus);

        caster.RecastSourceIndex = (int)RecastSourceKind.M3uPlaylist;
        caster.RecastPath = Path.Combine(session.Root, "missing.m3u");
        await ExecuteAsync(caster.PreviewRecastCommand);
        Assert.StartsWith("Playlist error:", caster.RecastQueueInfoText);

        session.PickSource = () => Task.FromResult<string?>(session.Root);
        caster.RecastSourceIndex = (int)RecastSourceKind.Folder;
        await ExecuteAsync(caster.BrowseRecastCommand);
        Assert.Equal(session.Root, caster.RecastPath);
        await ExecuteAsync(caster.PreviewRecastCommand);
        Assert.Contains("No audio files", caster.RecastQueueInfoText);
        Assert.Empty(session.Audio.Attempts);
    }

    private static async Task<IReadOnlyList<RecordingTrack>> StopAndReadRecastRecordingAsync(
        DesktopSessionFixture listener, int standbyFrames = 0)
    {
        var ct = TestContext.Current.CancellationToken;
        var tuner = listener.Shell.Tuner;

        tuner.RecordingEnabled = false;
        await ExecuteAsync(tuner.ToggleRecordingCommand);
        Assert.False(tuner.HasRecordingError, tuner.RecordingError);

        // Standby is played as silence but must not consume space in the saved audio.
        var maximumFrames = listener.Audio.Played - standbyFrames;
        string file = Assert.Single(Directory.GetFiles(listener.Recordings, "*.wav"));
        var frames = 0;
        var audible = false;

        await foreach (var samples in AudioFileReader.ReadFramesAsync(file, ct))
        {
            frames++;
            audible |= Array.Exists(samples, sample => sample != 0);
        }

        Assert.InRange(frames, 1, maximumFrames);
        Assert.True(audible);

        var bytes = await File.ReadAllBytesAsync($"{file}.openwave.json", ct);
        var info = JsonSerializer.Deserialize(bytes, RecordingJsonContext.Default.RecordingInfo);

        Assert.NotNull(info);
        Assert.Equal(RecordingSource.Listener, info.Source);
        Assert.True(info.WasRecast);
        Assert.NotNull(info.Tracks);
        Assert.NotEmpty(info.Tracks);

        return info.Tracks;
    }
}
