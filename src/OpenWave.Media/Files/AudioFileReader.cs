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

using System.Buffers.Binary;
using System.Diagnostics;
using System.Runtime.CompilerServices;
using OpenWave.Media.FFmpeg;

namespace OpenWave.Media.Files;

/// <summary>
/// Decodes supported local audio files into 48-kHz mono 20-ms PCM frames via FFmpeg.
/// </summary>
public static class AudioFileReader
{
    private static readonly TimeSpan DecodeDeadline = TimeSpan.FromSeconds(8);

    public static async Task EnsureAvailableAsync(CancellationToken ct)
    {
        using var process = Process.Start(new ProcessStartInfo(FfmpegRuntime.ExecutablePath, "-version")
        {
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true
        }) ?? throw new InvalidOperationException("FFmpeg failed to start.");
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(ct);

        deadline.CancelAfter(TimeSpan.FromSeconds(4));

        try
        {
            var output = process.StandardOutput.ReadToEndAsync(deadline.Token);
            var errors = process.StandardError.ReadToEndAsync(deadline.Token);

            await process.WaitForExitAsync(deadline.Token);
            await Task.WhenAll(output, errors);

            if (process.ExitCode != 0)
            {
                throw new InvalidOperationException("FFmpeg is unavailable.");
            }
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested)
        {
            throw new InvalidOperationException("FFmpeg availability check timed out.");
        }
        finally
        {
            StopProcess(process);
        }
    }

    public static async IAsyncEnumerable<short[]> ReadFramesAsync(string file,
        [EnumeratorCancellation] CancellationToken ct)
    {
        if (!AudioInputFormats.IsSupportedInput(file))
        {
            throw new NotSupportedException("Supported audio files: MP3, M4A, WAV and FLAC.");
        }

        if (!File.Exists(file))
        {
            throw new FileNotFoundException("Audio file not found.", file);
        }

        var start = new ProcessStartInfo(FfmpegRuntime.ExecutablePath)
        {
            UseShellExecute = false,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            CreateNoWindow = true
        };

        foreach (var item in new[]
        {
            "-hide_banner", "-loglevel", "error", "-nostdin", "-i", Path.GetFullPath(file),
            "-f", "s16le", "-ac", "1", "-ar", "48000", "pipe:1"
        })
        {
            start.ArgumentList.Add(item);
        }

        using var process = Process.Start(start)
            ?? throw new InvalidOperationException("FFmpeg failed to start.");
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(ct);
        var errors = process.StandardError.ReadToEndAsync(ct);

        try
        {
            while (!ct.IsCancellationRequested)
            {
                var bytes = new byte[960 * 2];
                var size = await ReadFrameAsync(process.StandardOutput.BaseStream, bytes, deadline, ct);

                if (size == 0)
                {
                    break;
                }

                var frame = new short[960];

                for (var index = 0; index < size / 2; index++)
                {
                    frame[index] = BinaryPrimitives.ReadInt16LittleEndian(bytes.AsSpan(index * 2, 2));
                }

                yield return frame;

                if (size < bytes.Length)
                {
                    break;
                }
            }

            await WaitForDecoderAsync(process, deadline, ct);

            string error = await errors.WaitAsync(DecodeDeadline, ct);

            if (process.ExitCode != 0)
            {
                throw new IOException($"FFmpeg decode failed: {error[..Math.Min(400, error.Length)]}");
            }
        }
        finally
        {
            StopProcess(process);
        }
    }

    private static async Task<int> ReadFrameAsync(Stream stream, byte[] bytes,
        CancellationTokenSource deadline, CancellationToken ct)
    {
        deadline.CancelAfter(DecodeDeadline);

        try
        {
            return await stream.ReadAtLeastAsync(bytes, bytes.Length, false, deadline.Token);
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested)
        {
            throw new IOException("FFmpeg did not produce audio within the decode deadline.");
        }
        finally
        {
            deadline.CancelAfter(Timeout.InfiniteTimeSpan);
        }
    }

    private static async Task WaitForDecoderAsync(
        Process process,
        CancellationTokenSource deadline,
        CancellationToken ct)
    {
        deadline.CancelAfter(DecodeDeadline);

        try
        {
            await process.WaitForExitAsync(deadline.Token);
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested)
        {
            throw new IOException("FFmpeg did not finish within the decode deadline.");
        }
        finally
        {
            deadline.CancelAfter(Timeout.InfiniteTimeSpan);
        }
    }

    private static void StopProcess(Process process)
    {
        try
        {
            if (!process.HasExited)
            {
                process.Kill(entireProcessTree: true);
            }
        }
        catch (InvalidOperationException)
        {
            // The decoder may have exited before it could be stopped.
        }
    }
}
