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

using System.Diagnostics;
using OpenWave.Media.Files;

namespace OpenWave.Media.Playback;

/// <summary>
/// Single owner of pacing and standby transitions, shared by every playlist consumer.
/// </summary>
internal sealed class PlaylistPlaybackSession(
    Func<RecastTrack, AudioTrackInfo, int, int, CancellationToken, Task> trackStarted,
    Func<short[], CancellationToken, Task> frameReady,
    Func<string, CancellationToken, Task>? standbyStarted,
    Func<short[], CancellationToken, Task>? standbyFrameReady,
    Action<string>? diagnostic,
    Func<RecastTrack, CancellationToken, Task<AudioTrackInfo>>? metadataReader = null,
    Func<string, CancellationToken, IAsyncEnumerable<short[]>>? decoder = null) : IDisposable
{
    private readonly PeriodicTimer _clock = new(TimeSpan.FromMilliseconds(20));
    private readonly short[] _silence = new short[OpusFrameEncoder.FrameSamples];
    private long _lastFrame = Stopwatch.GetTimestamp();
    private bool _standby;
    internal bool Broadcasting => standbyFrameReady is not null;

    internal async Task<bool> PlayAsync(RecastTrack track, int position, int total, CancellationToken ct)
    {
        // Catch only source/decoder failures. A failed encoder, network send or
        // playback callback is not a corrupt file and must propagate to its owner.
        using var decode = CancellationTokenSource.CreateLinkedTokenSource(ct);
        var metadata = (metadataReader ?? AudioTrackMetadataReader.ReadAsync)(track, decode.Token);
        var info = await ReadMetadataAsync(metadata, decode, ct);
        await using var frames = (decoder ?? AudioFileReader.ReadFramesAsync)(track.Path, decode.Token).GetAsyncEnumerator(decode.Token);
        var announced = false;

        while (true)
        {
            var next = await ReadNextAsync(frames, decode);

            if (next is null)
            {
                return false;
            }

            if (!next.Value)
            {
                if (!announced)
                {
                    diagnostic?.Invoke($"Skipping audio file with no decoded samples: {Path.GetFileName(track.Path)}");
                }

                return announced;
            }

            if (!announced || _standby)
            {
                await trackStarted(track, info, position, total, ct);
                announced = true;
                _standby = false;
            }

            await _clock.WaitForNextTickAsync(ct);
            await frameReady(frames.Current, ct);
            _lastFrame = Stopwatch.GetTimestamp();
        }
    }

    private async Task<AudioTrackInfo> ReadMetadataAsync(Task<AudioTrackInfo> pending,
        CancellationTokenSource decode, CancellationToken ct)
    {
        try
        {
            await KeepAliveWhileAsync(pending, "Preparing audio", ct);
        }
        catch
        {
            await decode.CancelAsync();

            try
            {
                await pending;
            }
            catch (Exception error) when (error is OperationCanceledException || IsFileFailure(error))
            {
                // Ignore decode cleanup failures so the original exception is preserved.
            }

            throw;
        }

        return await pending;
    }

    internal void ReportUnavailable(RecastTrack track)
        => diagnostic?.Invoke($"Skipping unavailable audio: {Path.GetFileName(track.Path)}");

    private async Task<bool?> ReadNextAsync(IAsyncEnumerator<short[]> frames, CancellationTokenSource decode)
    {
        // MoveNextAsync may throw synchronously. Separate the decoder await from
        // standby callbacks so a network error cannot be mistaken for bad audio.
        Task<bool> pending;

        try
        {
            pending = frames.MoveNextAsync().AsTask();
        }
        catch (Exception ex) when (IsFileFailure(ex))
        {
            ReportFailure(ex);

            return null;
        }

        try
        {
            await KeepAliveWhileAsync(pending, "Preparing audio", decode.Token);
        }
        catch
        {
            await decode.CancelAsync();

            try
            {
                await pending;
            }
            catch (Exception ex) when (ex is OperationCanceledException || IsFileFailure(ex))
            {
                // Ignore decode cleanup failures so the original exception is preserved.
            }

            throw;
        }

        try
        {
            return await pending;
        }
        catch (Exception ex) when (IsFileFailure(ex))
        {
            ReportFailure(ex);

            return null;
        }
    }

    private static bool IsFileFailure(Exception ex)
        => ex is IOException or UnauthorizedAccessException or TimeoutException;

    private void ReportFailure(Exception ex) => diagnostic?.Invoke($"Skipping unavailable audio: {ex.Message}");

    internal Task PrepareAsync(Task pending, CancellationToken ct)
        => KeepAliveWhileAsync(pending, "Preparing audio", ct);

    internal async Task WaitAsync(Task pending, string reason, CancellationToken ct)
    {
        await EnterStandbyAsync(reason, ct);
        await KeepAliveWhileAsync(pending, reason, ct);
        await pending;
    }

    private async Task KeepAliveWhileAsync(Task pending, string reason, CancellationToken ct)
    {
        if (!Broadcasting || pending.IsCompleted)
        {
            return;
        }

        // A short preparation gap is normal. Longer waits keep the P2P audio
        // sequence and health alive using signed standby frames.
        var remaining = TimeSpan.FromSeconds(1) - Stopwatch.GetElapsedTime(_lastFrame);

        if (!_standby && remaining > TimeSpan.Zero)
        {
            await Task.WhenAny(pending, Task.Delay(remaining, ct));
        }

        while (!pending.IsCompleted)
        {
            ct.ThrowIfCancellationRequested();
            await EnterStandbyAsync(reason, ct);
            await _clock.WaitForNextTickAsync(ct);

            if (pending.IsCompleted)
            {
                break;
            }

            await standbyFrameReady!(_silence, ct);
            _lastFrame = Stopwatch.GetTimestamp();
        }
    }

    private async Task EnterStandbyAsync(string reason, CancellationToken ct)
    {
        if (_standby)
        {
            return;
        }

        _standby = true;

        if (standbyStarted is not null)
        {
            await standbyStarted(reason, ct);
        }
    }

    public void Dispose() => _clock.Dispose();
}
