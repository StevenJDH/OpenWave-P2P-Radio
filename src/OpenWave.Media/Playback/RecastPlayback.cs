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

using OpenWave.Media.Files;

namespace OpenWave.Media.Playback;

public sealed record RecastPlaybackCallbacks(
    Func<RecastTrack, AudioTrackInfo, int, int, CancellationToken, Task> TrackStarted,
    Func<short[], CancellationToken, Task> FrameReady,
    Func<string, CancellationToken, Task>? StandbyStarted = null,
    Func<short[], CancellationToken, Task>? StandbyFrameReady = null,
    Action<string>? Diagnostic = null);

/// <summary>
/// Device-independent, paced playlist playback for broadcasters and offline Tuner.
/// </summary>
public static class RecastPlayback
{
    public static async Task RunAsync(RecastPlaylist playlist, Func<bool> shuffleEnabled,
        Func<bool> repeatEnabled, RecastPlaybackCallbacks callbacks, CancellationToken ct)
    {
        using var playback = new PlaylistPlaybackSession(callbacks.TrackStarted, callbacks.FrameReady,
            callbacks.StandbyStarted, callbacks.StandbyFrameReady, callbacks.Diagnostic);

        await RunCoreAsync(playlist, playback, shuffleEnabled, repeatEnabled, callbacks.Diagnostic, ct);
    }

    internal static Task RunCoreAsync(RecastPlaylist playlist, PlaylistPlaybackSession playback,
        Func<bool> shuffleEnabled, Func<bool> repeatEnabled, Action<string>? diagnostic, CancellationToken ct)
        => playlist.FolderPath is { } folder
            ? PlayFolderAsync(folder, playback, shuffleEnabled, repeatEnabled, diagnostic, ct)
            : PlayFixedAsync(playlist, playback, shuffleEnabled, repeatEnabled, ct);

    private static async Task PlayFolderAsync(string folder, PlaylistPlaybackSession playback,
        Func<bool> shuffle, Func<bool> repeat, Action<string>? diagnostic, CancellationToken ct)
    {
        await using var source = new FolderPlaybackSource(folder, diagnostic, ct);

        await playback.PrepareAsync(source.InitialScan, ct);
        await source.InitialScan;

        var queue = new FolderPassQueue();

        while (true)
        {
            ct.ThrowIfCancellationRequested();
            await source.CheckHealthAsync();

            var snapshot = source.Snapshot;

            queue.Reconcile(snapshot, shuffle());

            if (queue.Take() is { } track)
            {
                await PlayFolderTrackAsync(track, source, queue, playback, ct);
                continue;
            }

            if (queue.HasPlayable)
            {
                if (!repeat())
                {
                    return;
                }

                queue.NextPass();
                continue;
            }

            if (!playback.Broadcasting && !repeat())
            {
                return;
            }

            queue.NextPass();
            await WaitForFolderAsync(source, snapshot, playback, repeat, ct);
        }
    }

    private static async Task PlayFolderTrackAsync(FolderTrack track, FolderPlaybackSource source,
        FolderPassQueue queue, PlaylistPlaybackSession playback, CancellationToken ct)
    {
        // A short quiet period helps avoid starting a file that is still being copied.
        // The temporary-extension/rename workflow is still the reliable handoff.
        var quiet = TimeSpan.FromSeconds(1) - (DateTime.UtcNow - track.LastWriteUtc);

        if (quiet > TimeSpan.Zero && quiet <= TimeSpan.FromSeconds(1))
        {
            var delay = Task.Delay(quiet, ct);

            await playback.PrepareAsync(delay, ct);
            await delay;
        }

        var current = FolderTrack.Read(track.Track);

        if (current == track && await playback.PlayAsync(track.Track, queue.Position, queue.Total, ct))
        {
            return;
        }

        if (current != track)
        {
            playback.ReportUnavailable(track.Track);
        }

        queue.Reject(track);
        source.RequestRefresh();
    }

    private static async Task WaitForFolderAsync(FolderPlaybackSource source, FolderSnapshot snapshot,
        PlaylistPlaybackSession playback, Func<bool> repeat, CancellationToken ct)
    {
        if (playback.Broadcasting)
        {
            await playback.WaitAsync(source.WaitForChangeAsync(snapshot, ct), "Waiting for audio", ct);

            return;
        }

        // Recheck the offline Continuous play option while idle. This does not scan files.
        using var wait = CancellationTokenSource.CreateLinkedTokenSource(ct);
        var changed = source.WaitForChangeAsync(snapshot, wait.Token);

        try
        {
            await playback.WaitAsync(Task.WhenAny(changed, Task.Delay(1000, ct)), "Waiting for audio", ct);

            while (repeat() && !changed.IsCompleted)
            {
                ct.ThrowIfCancellationRequested();
                await Task.WhenAny(changed, Task.Delay(1000, ct));
            }

            if (changed.IsCompleted)
            {
                await changed;
            }
        }
        finally
        {
            await wait.CancelAsync();

            try
            {
                await changed;
            }
            catch (OperationCanceledException) when (wait.IsCancellationRequested)
            {
                // Expected cancellation when abandoning the change notification wait.
            }
        }
    }

    // M3U occurrence order and duplicate entries remain fixed. A failed file is
    // retried only after its file version changes, and no new playlist entries are read.
    private static async Task PlayFixedAsync(RecastPlaylist playlist, PlaylistPlaybackSession playback,
        Func<bool> shuffleEnabled, Func<bool> repeatEnabled, CancellationToken ct)
    {
        var failed = new Dictionary<int, FolderTrack?>();

        do
        {
            ct.ThrowIfCancellationRequested();

            var successes = await PlayFixedPassAsync(playlist.Entries, failed, playback, shuffleEnabled, ct);

            if (successes > 0)
            {
                if (!repeatEnabled())
                {
                    return;
                }

                continue;
            }

            if (!playback.Broadcasting)
            {
                return;
            }

            // Fixed sources have no dynamic folder queue. Recover changed/missing
            // entries at a bounded interval without reloading the M3U itself.
            await playback.WaitAsync(Task.Delay(FolderPlaybackSource.PollInterval, ct), "Waiting for audio", ct);
        }
        while (!ct.IsCancellationRequested);
    }

    private static async Task<int> PlayFixedPassAsync(IReadOnlyList<RecastTrack> tracks,
        Dictionary<int, FolderTrack?> failed, PlaylistPlaybackSession playback, Func<bool> shuffleEnabled, CancellationToken ct)
    {
        var order = Enumerable.Range(0, tracks.Count).ToArray();
        var shuffled = shuffleEnabled();

        if (shuffled)
        {
            ReorderPendingTracks(order, 0, true);
        }

        var successes = 0;

        for (var index = 0; index < order.Length; index++)
        {
            ct.ThrowIfCancellationRequested();

            var shuffle = shuffleEnabled();

            if (shuffle != shuffled)
            {
                ReorderPendingTracks(order, index, shuffle);
                shuffled = shuffle;
            }

            var entry = order[index];
            var version = FolderTrack.Read(tracks[entry]);

            if (failed.TryGetValue(entry, out var previous) && previous == version)
            {
                continue;
            }

            if (version is null)
            {
                playback.ReportUnavailable(tracks[entry]);
                failed[entry] = null;
                continue;
            }

            if (await playback.PlayAsync(tracks[entry], index + 1, order.Length, ct))
            {
                failed.Remove(entry);
                successes++;
            }
            else
            {
                failed[entry] = version;
            }
        }

        return successes;
    }

    // Reorder only tracks that have not started. Sorting by original index restores
    // source order without replaying tracks, including duplicate playlist entries.
    public static void ReorderPendingTracks(int[] order, int nextIndex, bool shuffle)
    {
        var remaining = order.AsSpan(nextIndex);

        if (shuffle)
        {
            Random.Shared.Shuffle(remaining);
        }
        else
        {
            remaining.Sort();
        }
    }
}
