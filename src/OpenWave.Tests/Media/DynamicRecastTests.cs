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
using System.Runtime.CompilerServices;
using OpenWave.Media.Files;
using OpenWave.Media.Playback;
using OpenWave.Protocol.Identity;
using OpenWave.Protocol.Wire;
using OpenWave.Recording;
using Xunit;

namespace OpenWave.Tests.Media;

public sealed class DynamicRecastTests
{
    [Fact]
    public void EmptyFolderIsValidOnlyForBroadcastStartup()
    {
        using var folder = new TestFolder();

        Assert.Throws<InvalidDataException>(() => RecastPlaylist.Load(folder.Path, RecastSourceKind.Folder));
        Assert.Empty(RecastPlaylist.LoadForBroadcast(folder.Path, RecastSourceKind.Folder).Entries);
        Assert.Throws<DirectoryNotFoundException>(() => RecastPlaylist.LoadForBroadcast(
            System.IO.Path.Combine(folder.Path, "missing"), RecastSourceKind.Folder));
    }

    [Fact]
    public void PendingSuffixChangesWithoutReplayingCompletedTracks()
    {
        var queue = new FolderPassQueue();
        var a = Track("a.mp3");
        var b = Track("b.mp3");
        var c = Track("c.mp3");
        var d = Track("d.mp3");

        queue.Reconcile(new([a, b, d]), false);
        Assert.Equal(a, queue.Take());
        queue.Reconcile(new([a, c, d]), false);
        Assert.Equal(c, queue.Take());
        queue.Reconcile(new([a, b, c, d]), true);
        queue.Reconcile(new([a, b, c, d]), false);
        Assert.Equal(b, queue.Take());
        Assert.Equal(d, queue.Take());
        Assert.Null(queue.Take());
        queue.NextPass();
        queue.Reconcile(new([a, b, c, d]), false);
        Assert.Equal(a, queue.Take());
    }

    [Fact]
    public void FailedFileVersionIsQuarantinedUntilItChanges()
    {
        var queue = new FolderPassQueue();
        var bad = Track("bad.mp3");

        queue.Reconcile(new([bad]), false);
        Assert.Equal(bad, queue.Take());
        queue.Reject(bad);
        queue.NextPass();
        queue.Reconcile(new([bad]), false);
        Assert.False(queue.HasPlayable);
        Assert.Null(queue.Take());

        var fixedFile = bad with { Length = 2 };

        queue.Reconcile(new([fixedFile]), false);
        Assert.Equal(fixedFile, queue.Take());
    }

    [Theory]
    [InlineData(DriveType.Fixed, "ext4", true)]
    [InlineData(DriveType.Fixed, "cifs", false)]
    [InlineData(DriveType.Network, "NTFS", false)]
    [InlineData(DriveType.Unknown, "APFS", false)]
    [InlineData(DriveType.Fixed, "overlay", false)]
    public void UncertainMountsUsePolling(DriveType type, string format, bool supported)
        => Assert.Equal(supported, FolderNotificationPolicy.IsNotificationFormat(type, format));

    [Fact]
    public async Task FolderMonitoringRecoversWhenAnUnavailableDirectoryReturns()
    {
        using var root = new TestFolder();
        string library = Path.Combine(root.Path, "library");
        var messages = new ConcurrentQueue<string>();
        using var stop = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);

        stop.CancelAfter(TimeSpan.FromSeconds(15));
        await using var source = new FolderPlaybackSource(library, messages.Enqueue, stop.Token);

        await source.InitialScan.WaitAsync(stop.Token);
        var before = source.Snapshot;

        Assert.Empty(before.Files);
        Assert.Contains("Audio folder temporarily unavailable.", messages);
        Directory.CreateDirectory(library);
        string track = root.Add(Path.Combine("library", "returned.wav"));

        source.RequestRefresh();
        await source.WaitForChangeAsync(before, stop.Token);
        Assert.Equal(track, Assert.Single(source.Snapshot.Files).Track.Path);
        Assert.Contains("Audio folder available again.", messages);
    }

    [Fact(Timeout = 20000)]
    public async Task WatcherDetectsTemporaryExtensionRenameAndRemoval()
    {
        using var folder = new TestFolder();
        using var stop = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);

        stop.CancelAfter(TimeSpan.FromSeconds(15));

        await using var source = new FolderPlaybackSource(folder.Path, null, stop.Token);

        await source.InitialScan.WaitAsync(stop.Token);
        Assert.Empty(source.Snapshot.Files);

        var before = source.Snapshot;
        string upload = folder.Add("song.mp3.uploading");
        string song = System.IO.Path.Combine(folder.Path, "song.mp3");

        File.Move(upload, song);
        await source.WaitForChangeAsync(before, stop.Token);
        Assert.Equal(song, Assert.Single(source.Snapshot.Files).Track.Path);
        before = source.Snapshot;
        File.Delete(song);
        await source.WaitForChangeAsync(before, stop.Token);
        Assert.Empty(source.Snapshot.Files);
    }

    [Fact(Timeout = 20000)]
    public async Task EmptyBroadcastEmitsStandbyAndResumesWithoutRestart()
    {
        using var folder = new TestFolder();
        using var stop = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);

        stop.CancelAfter(TimeSpan.FromSeconds(15));

        var standby = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var music = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        using var playback = new PlaylistPlaybackSession((_, _, _, _, _) => Task.CompletedTask,
            (_, _) =>
            {
                music.TrySetResult();

                return Task.CompletedTask;
            }, null,
            (samples, _) =>
            {
                Assert.All(samples, sample => Assert.Equal((short)0, sample));
                standby.TrySetResult();

                return Task.CompletedTask;
            },
            null, FakeMetadata, FakeDecode);
        var playlist = RecastPlaylist.LoadForBroadcast(folder.Path, RecastSourceKind.Folder);
        var worker = RecastPlayback.RunCoreAsync(playlist, playback, () => false, () => false, null, stop.Token);

        try
        {
            await standby.Task.WaitAsync(stop.Token);
            folder.Add("new.mp3");
            await music.Task.WaitAsync(stop.Token);
            await worker.WaitAsync(stop.Token);
        }
        finally
        {
            await stop.CancelAsync();

            try
            {
                await worker;
            }
            catch (OperationCanceledException) when (stop.IsCancellationRequested)
            {
                // Expected cancellation when stopping the test worker.
            }
        }
    }

    [Fact(Timeout = 10000)]
    public async Task CorruptAndMissingEntriesDoNotPreventNextTrack()
    {
        using var folder = new TestFolder();

        folder.Add("bad.mp3");

        string good = folder.Add("good.mp3");
        string playlistPath = folder.Add("list.m3u");

        await File.WriteAllLinesAsync(playlistPath, ["missing.mp3", "bad.mp3", "good.mp3"],
            TestContext.Current.CancellationToken);

        var playlist = RecastPlaylist.LoadForBroadcast(playlistPath, RecastSourceKind.M3uPlaylist);
        var announced = new List<string>();
        using var playback = new PlaylistPlaybackSession((track, _, _, _, _) =>
            {
                announced.Add(track.Path);

                return Task.CompletedTask;
            }, (_, _) => Task.CompletedTask,
            null, (_, _) => Task.CompletedTask, null, FakeMetadata, FakeDecode);

        await RecastPlayback.RunCoreAsync(playlist, playback, () => false, () => false, null,
            TestContext.Current.CancellationToken);
        Assert.Equal(good, Assert.Single(announced));
    }

    [Fact]
    public async Task EmptyDecodeSkipsTheTrackWithoutAnnouncingOrPlayingIt()
    {
        var diagnostics = new List<string>();
        using var playback = new PlaylistPlaybackSession(
            (_, _, _, _, _) => throw new InvalidOperationException("Empty track announced."),
            (_, _) => throw new InvalidOperationException("Empty track played."),
            null, null, diagnostics.Add, FakeMetadata, (_, _) => AsyncEnumerable.Empty<short[]>());

        Assert.False(await playback.PlayAsync(new RecastTrack("empty.mp3"), 1, 1, TestContext.Current.CancellationToken));
        Assert.Equal("Skipping audio file with no decoded samples: empty.mp3", Assert.Single(diagnostics));
    }

    [Fact]
    public async Task DecoderErrorsSkipTheTrackButOutputErrorsReachTheCaller()
    {
        var ct = TestContext.Current.CancellationToken;
        var diagnostics = new List<string>();
        var outputError = new IOException("Output unavailable");
        using var playback = new PlaylistPlaybackSession(
            (_, _, _, _, _) => Task.CompletedTask, (_, _) => Task.FromException(outputError),
            null, null, diagnostics.Add, FakeMetadata, FakeDecode);

        Assert.False(await playback.PlayAsync(new RecastTrack("bad.mp3"), 1, 2, ct));
        var error = await Assert.ThrowsAsync<IOException>(() => playback.PlayAsync(new RecastTrack("good.mp3"), 2, 2, ct));

        Assert.Same(outputError, error);
        Assert.Contains("Corrupt test file", Assert.Single(diagnostics), StringComparison.Ordinal);
    }

    [Theory(Timeout = 10000)]
    [InlineData(true)]
    [InlineData(false)]
    public async Task StandbyFailureCancelsPendingWorkAndPreservesTheOriginalError(bool readingMetadata)
    {
        var ct = TestContext.Current.CancellationToken;
        var failure = new IOException("Standby output failed");
        var metadata = new TaskCompletionSource<AudioTrackInfo>(TaskCreationOptions.RunContinuationsAsynchronously);
        Task? pending = null;
        using var playback = new PlaylistPlaybackSession(
            (_, _, _, _, _) => Task.CompletedTask, (_, _) => Task.CompletedTask,
            null, (_, _) => Task.FromException(failure), null,
            (track, token) =>
            {
                if (!readingMetadata)
                {
                    return FakeMetadata(track, token);
                }

                var read = metadata.Task.WaitAsync(token);
                pending = read;
                return read;
            },
            (_, token) =>
            {
                pending = Task.Delay(Timeout.Infinite, token);
                return PendingFrames(pending);
            });

        // Start in standby so the test does not depend on the preparation grace period.
        await playback.WaitAsync(Task.CompletedTask, "Waiting for audio", ct);
        var error = await Assert.ThrowsAsync<IOException>(() => playback.PlayAsync(new RecastTrack("slow.mp3"), 1, 1, ct));

        Assert.Same(failure, error);
        Assert.NotNull(pending);
        Assert.True(pending.IsCanceled);
        Assert.False(ct.IsCancellationRequested);
    }

    private static async IAsyncEnumerable<short[]> PendingFrames(Task pending)
    {
        await pending;
        yield break;
    }

    [Fact]
    public void SignedStandbyFlagsAndMetadataCannotBeChangedByRelays()
    {
        using var origin = StationIdentity.Create();
        using var verifier = AudioWire.CreateVerifier(origin.PublicKey);
        var packet = AudioWire.Encode(origin, 1, [1, 2, 3], true, 123, isStandby: true);

        Assert.True(AudioWire.TryDecode(packet, verifier, out var frame));
        Assert.True(frame.IsRecast);
        Assert.True(frame.IsStandby);
        packet[4] = 1;
        Assert.False(AudioWire.TryDecode(packet, verifier, out _));
        packet[4] = 2;
        Assert.False(AudioWire.TryReadPrefix(packet, out _, out _, out _));

        var metadata = TrackMetadataWire.Encode(origin, 123, 1, TrackMetadataWire.StandbyTitle, isStandby: true);

        Assert.True(TrackMetadataWire.TryDecode(metadata, verifier, out var decoded));
        Assert.True(decoded.IsStandby);
        Assert.Equal(TrackMetadataWire.StandbyTitle, decoded.Title);
        metadata[3] = 1;
        Assert.False(TrackMetadataWire.TryDecode(metadata, verifier, out _));
    }

    [Fact]
    public void RecordingTimelineMarksOneStandbyIntervalAtUnchangedSampleOffset()
    {
        var station = Guid.NewGuid();
        var timeline = new RecordingTrackTimeline(station);

        timeline.Observe(new(station, 1, 1, "First", null), true, 0);
        timeline.ObserveStandby(960);
        timeline.ObserveStandby(960);
        timeline.Observe(new(station, 1, 2, TrackMetadataWire.StandbyTitle, null, IsStandby: true), true, 960);
        timeline.Observe(new(station, 1, 3, "Second", null), true, 960);

        var entries = timeline.Snapshot()!;

        Assert.Equal(3, entries.Length);
        Assert.True(entries[1].IsStandby);
        Assert.Equal(20, entries[1].OffsetMilliseconds);
        Assert.Equal(20, entries[2].OffsetMilliseconds);
    }

    private static FolderTrack Track(string name) => new(new RecastTrack(name), 1, DateTime.UnixEpoch, DateTime.UnixEpoch);

    private static Task<AudioTrackInfo> FakeMetadata(RecastTrack track, CancellationToken ct)
        => Task.FromResult(new AudioTrackInfo(System.IO.Path.GetFileNameWithoutExtension(track.Path) ?? "Track", null, null));

    private static async IAsyncEnumerable<short[]> FakeDecode(
        string path,
        [EnumeratorCancellation] CancellationToken ct)
    {
        await Task.Yield();
        ct.ThrowIfCancellationRequested();

        if (System.IO.Path.GetFileName(path) == "bad.mp3")
        {
            throw new IOException("Corrupt test file");
        }

        yield return new short[960];
    }

    private sealed class TestFolder : IDisposable
    {
        internal string Path { get; } = Directory.CreateDirectory(System.IO.Path.Combine(
            System.IO.Path.GetTempPath(), "OpenWave-tests", Guid.NewGuid().ToString("N"))).FullName;
        internal string Add(string name)
        {
            string path = System.IO.Path.Combine(Path, name);

            File.WriteAllBytes(path, [0]);

            return path;
        }

        public void Dispose() => Directory.Delete(Path, true);
    }
}
