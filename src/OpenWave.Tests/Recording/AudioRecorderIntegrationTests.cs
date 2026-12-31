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
using OpenWave.Media.Files;
using OpenWave.Media.Playback;
using OpenWave.Protocol.Wire;
using OpenWave.Recording;
using Xunit;
using static OpenWave.Tests.Media.FfmpegTestRuntime;

namespace OpenWave.Tests.Recording;

public sealed class AudioRecorderIntegrationTests : IDisposable
{
    private readonly DirectoryInfo _root = Directory.CreateTempSubdirectory("openwave recording ");
    private readonly RecordingInfo _info = new(Guid.NewGuid(), "Local station", DateTimeOffset.UtcNow,
        RecordingSource.Listener, false);

    [Fact]
    public void InvalidFormatAndExistingOutputAreRejectedBeforeStartingAnEncoder()
    {
        string existing = Path.Combine(_root.FullName, "existing.wav");

        File.WriteAllText(existing, "original");
        Assert.Throws<ArgumentException>(() => AudioRecorder.Start(Path.Combine(_root.FullName, "bad.txt"), _info));
        Assert.Throws<IOException>(() => AudioRecorder.Start(existing, _info));
        Assert.Equal("original", File.ReadAllText(existing));
        Assert.Single(_root.EnumerateFiles());
    }

    [Fact]
    public async Task DecoderDistinguishesUnsupportedFormatsFromMissingFiles()
    {
        var ct = TestContext.Current.CancellationToken;

        await Assert.ThrowsAsync<NotSupportedException>(() => DecodeAsync(Path.Combine(_root.FullName, "sample.txt"), ct));
        await Assert.ThrowsAsync<FileNotFoundException>(() => DecodeAsync(Path.Combine(_root.FullName, "missing.wav"), ct));
    }

    [Theory]
    [InlineData(".wav")]
    [InlineData(".flac")]
    [InlineData(".m4a")]
    [InlineData(".mp3")]
    public async Task CompletedRecordingPlaysBackAndPreservesTrackOffsetsAcrossStandby(string extension)
    {
        var ct = TestContext.Current.CancellationToken;
        await RequireFfmpegAsync(ct);

        string path = Path.Combine(_root.FullName, "radio session" + extension);
        var first = new TrackMetadataFrame(_info.StationId, 42, 1, "Opening", "Artist", "Album");
        var second = first with { Sequence = 2, Title = "Closing" };
        var tone = Tone();
        await using var recorder = AudioRecorder.Start(path, _info);

        recorder.SetWasRecast(true);
        Assert.True(recorder.TryAppend(tone, first, isRecast: true));
        Assert.True(recorder.TryAppend(tone, isStandby: true));
        Assert.True(recorder.TryAppend(tone, isStandby: true));
        Assert.True(recorder.TryAppend(tone, second, isRecast: true));
        recorder.SetWasRecast(false);
        Assert.False(File.Exists(path));
        await recorder.StopAsync(ct);
        Assert.False(recorder.TryAppend(tone));
        await recorder.StopAsync(ct);

        var frames = await DecodeAsync(path, ct);

        Assert.Contains(frames, frame => Array.Exists(frame, sample => sample != 0));
        if (extension is ".wav" or ".flac")
        {
            Assert.Equal(tone.Concat(tone), frames.SelectMany(frame => frame));
        }

        var bytes = await File.ReadAllBytesAsync(path + ".openwave.json", ct);
        var metadata = JsonSerializer.Deserialize(bytes, RecordingJsonContext.Default.RecordingInfo);

        Assert.NotNull(metadata);
        Assert.Equal(_info.StationId, metadata.StationId);
        Assert.True(metadata.WasRecast);
        Assert.NotNull(metadata.Tracks);
        Assert.Collection(metadata.Tracks,
            track => Assert.Equal("Opening", track.Title),
            track =>
            {
                Assert.True(track.IsStandby);
                Assert.Equal(20, track.OffsetMilliseconds);
            },
            track =>
            {
                Assert.Equal("Closing", track.Title);
                Assert.Equal(20, track.OffsetMilliseconds);
            });
        Assert.Empty(_root.EnumerateFiles("*.partial*"));
        Assert.Empty(_root.EnumerateFiles("*.finalizing*"));
    }

    [Theory]
    [InlineData(RecastSourceKind.SingleAudioFile)]
    [InlineData(RecastSourceKind.Folder)]
    public async Task RecordedAudioPlaysTwiceWhenRepeatIsTurnedOffDuringTheSecondPass(RecastSourceKind kind)
    {
        var ct = TestContext.Current.CancellationToken;
        await RequireFfmpegAsync(ct);
        string path = Path.Combine(_root.FullName, "Radio - Opening.wav");
        var tone = Tone();

        await using (var recorder = AudioRecorder.Start(path, _info))
        {
            Assert.True(recorder.TryAppend(tone));
            await recorder.StopAsync(ct);
        }

        string source = kind == RecastSourceKind.Folder ? _root.FullName : path;
        var playlist = RecastPlaylist.Load(source, kind);
        var titles = new List<string>();
        var frames = new List<short[]>();
        var callbacks = new RecastPlaybackCallbacks((_, info, position, total, _) =>
        {
            Assert.Equal(1, position);
            Assert.Equal(1, total);
            Assert.Equal("Radio", info.Artist);
            titles.Add(info.Title);

            return Task.CompletedTask;
        }, (samples, _) =>
        {
            frames.Add(samples);

            return Task.CompletedTask;
        });

        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);

        timeout.CancelAfter(TimeSpan.FromSeconds(20));
        await RecastPlayback.RunAsync(playlist, () => false, () => titles.Count < 2, callbacks, timeout.Token);

        Assert.Equal(new[] { "Opening", "Opening" }, titles);
        Assert.Collection(frames, frame => Assert.Equal(tone, frame), frame => Assert.Equal(tone, frame));
    }

    [Fact]
    public async Task StandbyAloneLeavesNoAudioOrMetadata()
    {
        var ct = TestContext.Current.CancellationToken;
        await RequireFfmpegAsync(ct);
        await using var recorder = AudioRecorder.Start(Path.Combine(_root.FullName, "standby.wav"), _info);

        Assert.True(recorder.TryAppend(Tone(), isStandby: true));
        await recorder.StopAsync(ct);

        Assert.Empty(_root.EnumerateFiles());
    }

    [Theory]
    [InlineData(".wav")]
    [InlineData(".m4a")]
    public async Task ConflictingDestinationPreservesBothTheExistingFileAndRecoverableAudio(string extension)
    {
        var ct = TestContext.Current.CancellationToken;
        await RequireFfmpegAsync(ct);
        string path = Path.Combine(_root.FullName, "recording" + extension);
        await using var recorder = AudioRecorder.Start(path, _info);

        Assert.True(recorder.TryAppend(Tone()));
        await File.WriteAllTextAsync(path, "existing recording", ct);
        var error = await Assert.ThrowsAsync<IOException>(() => recorder.StopAsync(ct));

        Assert.Equal("existing recording", await File.ReadAllTextAsync(path, ct));
        Assert.False(File.Exists(path + ".openwave.json"));
        Assert.Empty(_root.EnumerateFiles("*.finalizing*"));
        var partial = Assert.Single(_root.EnumerateFiles("*.partial" + extension));

        Assert.Contains(partial.FullName, error.Message);
        var frames = await DecodeAsync(partial.FullName, ct);

        if (extension == ".wav")
        {
            Assert.Equal(Tone(), Assert.Single(frames));
        }
        else
        {
            // The fragmented M4A must remain playable even when the final move failed.
            Assert.Contains(frames, frame => Array.Exists(frame, sample => sample != 0));
        }
    }

    [Fact]
    public async Task MetadataSaveFailureKeepsTheCompletedRecordingPlayable()
    {
        var ct = TestContext.Current.CancellationToken;
        await RequireFfmpegAsync(ct);
        string path = Path.Combine(_root.FullName, "recording.wav");
        var tone = Tone();
        await using var recorder = AudioRecorder.Start(path, _info);

        Assert.True(recorder.TryAppend(tone));
        Directory.CreateDirectory(path + ".openwave.json");
        var error = await Record.ExceptionAsync(() => recorder.StopAsync(ct));

        Assert.True(error is IOException or UnauthorizedAccessException, error?.Message);
        Assert.Equal(tone, Assert.Single(await DecodeAsync(path, ct)));
        Assert.Empty(_root.EnumerateFiles("*.partial*"));
        Assert.Empty(_root.EnumerateFiles("*.tmp"));
    }

    [Fact]
    public async Task DecoderReportsInvalidAudioInsteadOfReturningAnEmptyTrack()
    {
        var ct = TestContext.Current.CancellationToken;
        await RequireFfmpegAsync(ct);
        string path = Path.Combine(_root.FullName, "invalid.wav");

        await File.WriteAllTextAsync(path, "invalid wave file", ct);
        var error = await Assert.ThrowsAsync<IOException>(() => DecodeAsync(path, ct));

        Assert.Contains("FFmpeg decode failed", error.Message);
    }

    private static async Task<List<short[]>> DecodeAsync(string path, CancellationToken ct)
    {
        var frames = new List<short[]>();

        await foreach (var frame in AudioFileReader.ReadFramesAsync(path, ct))
        {
            frames.Add(frame);
        }

        return frames;
    }

    public void Dispose() => _root.Delete(recursive: true);
}
