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


// Ignore Spelling: Remux

using System.Buffers.Binary;
using System.Diagnostics;
using System.Text.Json;
using System.Threading.Channels;
using OpenWave.Media.FFmpeg;
using OpenWave.Persistence.Infrastructure;
using OpenWave.Protocol.Wire;

namespace OpenWave.Recording;

/// <summary>
/// Asynchronous, bounded FFmpeg recording with crash-resilient temporary output.
/// </summary>
public sealed class AudioRecorder : IAsyncDisposable
{
    private readonly Process _process;
    private readonly Channel<short[]> _queue;
    private readonly Task _writer;
    private readonly Task<string> _errors;
    private readonly IAudioRecordingFormat _format;
    private readonly string _file;
    private readonly string _partialFile;
    private readonly object _metadataLock = new();
    private readonly RecordingTrackTimeline _trackTimeline;
    private long _submittedSamples;
    private RecordingInfo _info;
    private bool _stopped;

    private AudioRecorder(Process process, string file, string partialFile,
        IAudioRecordingFormat format, RecordingInfo info)
    {
        _process = process;
        _file = file;
        _partialFile = partialFile;
        _format = format;
        _info = info;
        _trackTimeline = new RecordingTrackTimeline(info.StationId);
        _queue = Channel.CreateBounded<short[]>(new BoundedChannelOptions(150)
        {
            SingleReader = true,
            SingleWriter = false,
            FullMode = BoundedChannelFullMode.DropOldest
        });
        _writer = WriteFramesAsync();
        _errors = process.StandardError.ReadToEndAsync();
    }

    public static AudioRecorder Start(string outputFile, RecordingInfo info, int qualityIndex = -1)
    {
        var format = AudioRecordingFormats.GetRecordingFormat(outputFile)
            ?? throw new ArgumentException("Recording must use MP3, M4A, WAV or FLAC.", nameof(outputFile));
        string file = Path.GetFullPath(outputFile);

        Directory.CreateDirectory(Path.GetDirectoryName(file)!);

        if (File.Exists(file))
        {
            throw new IOException("Recording file already exists.");
        }

        // Same-directory staging keeps successful moves on one filesystem. Never overwrite a previous recording.
        string partial = Path.Combine(Path.GetDirectoryName(file)!,
            $".{Path.GetFileNameWithoutExtension(file)}.{Guid.NewGuid():N}.partial{format.Extension}");
        var process = Process.Start(CreateRecordingStartInfo(partial, format, qualityIndex))
            ?? throw new InvalidOperationException("FFmpeg failed to start.");

        return new AudioRecorder(process, file, partial, format, info);
    }

    /// <summary>
    /// Creates an FFmpeg command with explicit muxer selection despite the temporary filename.
    /// </summary>
    public static ProcessStartInfo CreateRecordingStartInfo(
        string file,
        IAudioRecordingFormat format,
        int qualityIndex = -1)
    {
        var start = CreateFfmpegStartInfo();

        start.RedirectStandardInput = true;

        foreach (var argument in new[]
        {
            "-hide_banner", "-loglevel", "error", "-nostdin", "-n", "-f", "s16le",
            "-ar", "48000", "-ac", "1", "-i", "pipe:0"
        })
        {
            start.ArgumentList.Add(argument);
        }

        foreach (var argument in format.EncodingArguments)
        {
            start.ArgumentList.Add(argument);
        }

        foreach (var argument in AudioRecordingFormats.GetRecordingQuality(format, qualityIndex).EncodingArguments)
        {
            start.ArgumentList.Add(argument);
        }

        start.ArgumentList.Add("-f");
        start.ArgumentList.Add(format.Muxer);
        start.ArgumentList.Add(file);

        return start;
    }

    /// <summary>
    /// Remuxes crash-recoverable fragmented AAC into widely compatible, ordinary M4A.
    /// </summary>
    public static ProcessStartInfo CreateCompatibilityRemuxStartInfo(string input, string output)
    {
        var start = CreateFfmpegStartInfo();

        foreach (var argument in new[]
        {
            "-hide_banner", "-loglevel", "error", "-nostdin", "-n", "-i", input,
            "-map", "0:a:0", "-c:a", "copy", "-movflags", "+faststart", "-f", "ipod", output
        })
        {
            start.ArgumentList.Add(argument);
        }

        return start;
    }

    private static ProcessStartInfo CreateFfmpegStartInfo() => new(FfmpegRuntime.ExecutablePath)
    {
        UseShellExecute = false,
        RedirectStandardError = true,
        CreateNoWindow = true
    };

    /// <summary>
    /// Removes abandoned metadata-save files left by interrupted sessions.
    /// </summary>
    public static void CleanupStaleRecordingMetadataFiles(string directory)
        => AtomicFileStorage.CleanupStaleTemporaryFilesInDirectory(directory, name =>
            AudioRecordingFormats.RecordingFormats.Any(format => IsMetadataTemporaryFile(name, format.Extension)));

    private static bool IsMetadataTemporaryFile(string name, string extension)
    {
        string marker = $"{extension}.openwave.json.";
        var index = name.IndexOf(marker, StringComparison.OrdinalIgnoreCase);
        var offset = index + marker.Length;

        return index > 0 && name.Length == offset + 36 &&
            name.EndsWith(".tmp", StringComparison.Ordinal) &&
            Guid.TryParseExact(name.AsSpan(offset, 32), "N", out _);
    }

    // FFmpeg can fail after it starts (for example, a full disk or a missing encoder).
    // The UI checks this periodically without blocking the audio callback.
    public bool HasFailed => _writer.IsFaulted || _process.HasExited;

    public bool TryAppend(short[] samples, TrackMetadataFrame? metadata = null, bool isRecast = false,
        bool isStandby = false)
    {
        // Capture the track at the same PCM submission boundary as its offset.
        // Nothing in this lock performs I/O or signature verification.
        lock (_metadataLock)
        {
            if (_stopped)
            {
                return false;
            }

            if (isStandby && _info.Source == RecordingSource.Listener)
            {
                _trackTimeline.ObserveStandby(_submittedSamples);

                return true; // Keep the encoder/session open without adding PCM or advancing offsets.
            }

            if (!_queue.Writer.TryWrite((short[])samples.Clone()))
            {
                return false;
            }

            if (_info.Source == RecordingSource.Listener)
            {
                _trackTimeline.Observe(metadata, isRecast, _submittedSamples);
            }

            _submittedSamples += samples.Length;

            return true;
        }
    }

    public void SetWasRecast(bool wasRecast)
    {
        lock (_metadataLock)
        {
            _info = _info.WithObservedRecast(wasRecast);
        }
    }

    private async Task WriteFramesAsync()
    {
        await foreach (var frame in _queue.Reader.ReadAllAsync())
        {
            var bytes = new byte[frame.Length * 2];

            for (var index = 0; index < frame.Length; index++)
            {
                BinaryPrimitives.WriteInt16LittleEndian(bytes.AsSpan(index * 2, 2), frame[index]);
            }

            await _process.StandardInput.BaseStream.WriteAsync(bytes);
        }

        _process.StandardInput.Close();
    }

    private async Task StopEmptyRecordingAsync(CancellationToken ct)
    {
        // Stop a healthy encoder intentionally before EOF, rather than asking it
        // to finalize/remux a stream that never received real PCM. Preserve errors
        // if FFmpeg exited on its own before the intentional stop.
        var terminated = false;

        try
        {
            if (!_process.HasExited)
            {
                _process.Kill(entireProcessTree: true);
                terminated = true;
            }
        }
        catch (InvalidOperationException) when (_process.HasExited)
        {
            // The recording process exited before it could be stopped.
        }
        finally
        {
            _queue.Writer.TryComplete();
        }

        await _writer;
        await _process.WaitForExitAsync(ct);

        string error = await _errors;

        if (!terminated && _process.ExitCode != 0)
        {
            throw new IOException($"FFmpeg encoding failed: {error[..Math.Min(400, error.Length)]}");
        }

        File.Delete(_partialFile);
    }

    public async Task StopAsync(CancellationToken ct = default)
    {
        bool emptyRecording;

        lock (_metadataLock)
        {
            if (_stopped)
            {
                return;
            }

            _stopped = true;
            emptyRecording = _submittedSamples == 0 && !HasFailed;

            if (!emptyRecording)
            {
                _queue.Writer.TryComplete();
            }
        }

        try
        {
            if (emptyRecording)
            {
                await StopEmptyRecordingAsync(ct);

                return;
            }

            await _writer;
            await _process.WaitForExitAsync(ct);

            string error = await _errors;

            if (_process.ExitCode != 0)
            {
                throw new IOException($"FFmpeg encoding failed: {error[..Math.Min(400, error.Length)]}");
            }

            if (_format.RequiresCompatibilityRemux)
            {
                await FinalizeM4aAsync(ct);
            }
            else
            {
                File.Move(_partialFile, _file);
            }
        }
        catch (Exception error)
        {
            if (!_process.HasExited)
            {
                _process.Kill(entireProcessTree: true);
                await _process.WaitForExitAsync(CancellationToken.None);
            }

            throw new IOException($"Recording was not finalized. Check the partial file: {_partialFile}", error);
        }

        // A metadata failure must not discard already committed audio.
        // Freeze an independent snapshot after the PCM queue has been drained.
        RecordingInfo info;

        lock (_metadataLock)
        {
            info = _info with
            {
                Tracks = _trackTimeline.Snapshot(),
                TrackTimelineTruncated = _trackTimeline.IsTruncated
            };
        }

        var json = JsonSerializer.SerializeToUtf8Bytes(info,
            RecordingJsonContext.Default.RecordingInfo);

        await AtomicFileStorage.WriteAllBytesAsync($"{_file}.openwave.json", json, ct);
    }

    private async Task FinalizeM4aAsync(CancellationToken ct)
    {
        string staging = Path.Combine(Path.GetDirectoryName(_file)!,
            $".{Path.GetFileNameWithoutExtension(_file)}.{Guid.NewGuid():N}.finalizing.m4a");

        try
        {
            using var remux = Process.Start(CreateCompatibilityRemuxStartInfo(_partialFile, staging))
                ?? throw new InvalidOperationException("FFmpeg failed to start M4A finalization.");
            var errors = remux.StandardError.ReadToEndAsync(ct);

            try
            {
                await remux.WaitForExitAsync(ct);

                string error = await errors;

                if (remux.ExitCode != 0)
                {
                    throw new IOException($"FFmpeg M4A finalization failed: {error[..Math.Min(400, error.Length)]}");
                }

                File.Move(staging, _file);
            }
            finally
            {
                if (!remux.HasExited)
                {
                    remux.Kill(entireProcessTree: true);
                    await remux.WaitForExitAsync(CancellationToken.None);
                }
            }

            // Keep a successful final recording even if removing its staging source fails.
            try
            {
                File.Delete(_partialFile);
            }
            catch (IOException error)
            {
                Trace.TraceWarning($"M4A staging cleanup failed: {error.Message}");
            }
            catch (UnauthorizedAccessException error)
            {
                Trace.TraceWarning($"M4A staging cleanup failed: {error.Message}");
            }
        }
        finally
        {
            // An incomplete remux cannot replace the recoverable fragmented recording.
            try
            {
                File.Delete(staging);
            }
            catch (IOException error)
            {
                Trace.TraceWarning($"M4A finalization cleanup failed: {error.Message}");
            }
            catch (UnauthorizedAccessException error)
            {
                Trace.TraceWarning($"M4A finalization cleanup failed: {error.Message}");
            }
        }
    }

    public async ValueTask DisposeAsync()
    {
        try
        {
            await StopAsync();
        }
        finally
        {
            if (!_process.HasExited)
            {
                _process.Kill(entireProcessTree: true);
            }

            _process.Dispose();
        }
    }
}
