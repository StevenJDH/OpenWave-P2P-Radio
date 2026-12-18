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


// Ignore Spelling: Playout

using System.Diagnostics;
using Concentus;
using OpenWave.Audio.Capture;
using OpenWave.Audio.Microphone;
using OpenWave.Audio.Playback;
using OpenWave.Media;
using Ownaudio.Core;
using OwnaudioNET;
using AudioFrame = OpenWave.Protocol.Wire.AudioFrame;
using NativeAudioEngine = Ownaudio.Safe.AudioEngine;

namespace OpenWave.Audio;

/// <summary>
/// 48-kHz mono Opus capture/playback with a paced microphone source.
/// </summary>
public sealed class AudioEngine : IAsyncDisposable
{
    public const int SampleRate = OpusFrameEncoder.SampleRate;
    public const int FrameSamples = OpusFrameEncoder.FrameSamples;
    private readonly OpusFrameEncoder _encoder = new();
    private readonly IOpusDecoder _decoder = OpusCodecFactory.CreateDecoder(SampleRate, 1);
    private AudioCaptureDiagnostics? _captureDiagnostics;
    private CaptureFormatSnapshot? _captureFormat;
    private MicrophoneInputLevels? _inputLevels;
    private bool _started;
    private int _noiseGateEnabled;
    private int _noiseGateThresholdDb = MicrophoneNoiseGate.DefaultThresholdDb;
    private int _noiseGateOpen;
    private double _noiseGateDetectorRmsDb = double.NegativeInfinity;
    private int _noiseSuppressionEnabled;
    private int _noiseSuppressionStrengthPercent = MicrophoneRnnoiseSuppressor.DefaultStrengthPercent;
    private int _noiseSuppressionActive;
    private string? _noiseSuppressionError;
    private int _captureSampleRate = SampleRate;
    private int _requestedCaptureChannels = 1;
    public bool InputDeviceFallbackUsed { get; private set; }
    private static readonly SemaphoreSlim WindowsDevicesLock = new(1, 1);
    private static bool _windowsDeviceIdsLoaded;
    private static int _windowsDeviceGeneration;
    private static string? _windowsInputDeviceId;
    private static string? _windowsOutputDeviceId;
    private WindowsDefaultOutputWatcher? _defaultOutputWatcher;
    private AudioConfig? _playbackConfig;
    private int _outputRebindRequested;
    private long _lastDefaultOutputChangeTicks;
    private DateTime _nextOutputRebindUtc;

    public AudioCaptureDiagnostics? CaptureDiagnostics => Volatile.Read(ref _captureDiagnostics);
    public MicrophoneInputLevels? InputLevels => Volatile.Read(ref _inputLevels);
    public bool NoiseGateOpen => Volatile.Read(ref _noiseGateOpen) != 0;
    public double NoiseGateDetectorRmsDb => Volatile.Read(ref _noiseGateDetectorRmsDb);
    public bool NoiseSuppressionActive => Volatile.Read(ref _noiseSuppressionActive) != 0;
    public string? NoiseSuppressionError => Volatile.Read(ref _noiseSuppressionError);

    /// <summary>
    /// May be changed while capturing. The capture task snapshots each frame.
    /// </summary>
    public void ConfigureNoiseGate(bool enabled, int thresholdDb)
    {
        Volatile.Write(ref _noiseGateThresholdDb, Math.Clamp(thresholdDb,
            MicrophoneNoiseGate.MinimumThresholdDb, MicrophoneNoiseGate.MaximumThresholdDb));
        Volatile.Write(ref _noiseGateEnabled, enabled ? 1 : 0);

        if (!enabled)
        {
            Volatile.Write(ref _noiseGateOpen, 0);
            Volatile.Write(ref _noiseGateDetectorRmsDb, double.NegativeInfinity);
        }
    }

    /// <summary>
    /// Configures optional RNNoise on the live microphone path only.
    /// </summary>
    public void ConfigureNoiseSuppression(bool enabled, int strengthPercent)
    {
        Volatile.Write(ref _noiseSuppressionStrengthPercent, Math.Clamp(strengthPercent, 0, 100));
        Volatile.Write(ref _noiseSuppressionEnabled, enabled ? 1 : 0);

        if (!enabled)
        {
            Volatile.Write(ref _noiseSuppressionActive, 0);
            Volatile.Write(ref _noiseSuppressionError, null);
        }
    }

    /// <summary>
    /// Lists recording devices exposed by the active platform audio backend.
    /// </summary>
    public static Task<IReadOnlyList<AudioInputDevice>> GetInputDevicesAsync()
        => GetInputDevicesAsync(CancellationToken.None);

    private static Task<IReadOnlyList<AudioInputDevice>> GetInputDevicesAsync(CancellationToken ct)
        => Task.Run<IReadOnlyList<AudioInputDevice>>(() =>
        {
            // OwnaudioNet.GetInputDevicesAsync requires an initialized global engine.
            // Query the underlying native device enumerator without starting a stream
            // or interrupting the process-wide playback/capture engine.
            using var enumerator = NativeAudioEngine.Create();

            return enumerator.EnumerateInputDevices()
                .Where(device => device.MaxInputChannels > 0 && !string.IsNullOrWhiteSpace(device.Name))
                .Select(device => new AudioInputDevice(device.Name, device.Name,
                    "RustAudio", device.IsDefaultInput,
                    device.DefaultSampleRate, device.MaxInputChannels))
                .DistinctBy(device => device.DeviceId)
                .ToArray();
        }, ct);

    public async Task StartAsync(bool capture, CancellationToken ct = default,
        string? inputDeviceId = null)
    {
        ct.ThrowIfCancellationRequested();
        InputDeviceFallbackUsed = false;

        var config = OwnaudioNet.CreateDefaultConfig();

        config.SampleRate = SampleRate;
        config.Channels = capture ? 1 : 2;
        // InputChannels is the REQUESTED stream width. ActualInputChannels reports
        // PHYSICAL inputs and does not establish Receive()'s buffer layout.
        config.InputChannels = 1;
        config.OutputChannels = capture ? 1 : 2;
        config.EnableInput = capture;
        config.EnableOutput = !capture;
        config.OutputRingMilliseconds = 100;
        config.FallbackToDefaultOnDisconnect = true;

        if (OperatingSystem.IsWindows())
        {
            // cpal/WASAPI can fail on repeated default-device activation with
            // RPC_E_CHANGED_MODE. Prefer explicit IDs captured before first start.
            try
            {
                var (input, output) = await GetWindowsDefaultDeviceIdsAsync(ct);
                config.InputDeviceId = input;
                config.OutputDeviceId = output;
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                // Do not prevent audio startup when device enumeration is unavailable.
                Trace.TraceWarning($"Windows audio device selection: {ex.Message}");
            }
        }

        if (capture)
        {
            var selectedInput = await ConfigureCaptureInputAsync(config, inputDeviceId, ct);
            await StartCaptureAsync(config, selectedInput, ct);

            return;
        }

        _playbackConfig = config;
        await StartConfiguredEngineAsync(config, ct);

        if (OperatingSystem.IsWindows())
        {
            _defaultOutputWatcher = WindowsDefaultOutputWatcher.TryStart(OnDefaultOutputChanged);
        }
    }

    private async Task<AudioInputDevice?> ConfigureCaptureInputAsync(AudioConfig config, string? inputDeviceId,
        CancellationToken ct)
    {
        // Read the selected/default device's preferred rate and channel capacity
        // before starting audio. Enumeration does not open a capture stream.
        try
        {
            var devices = await GetInputDevicesAsync(ct);

            if (!string.IsNullOrWhiteSpace(inputDeviceId))
            {
                var availableId = AudioInputDeviceSelection.Resolve(inputDeviceId, devices);

                if (availableId is not null)
                {
                    config.InputDeviceId = availableId;
                }
                else
                {
                    InputDeviceFallbackUsed = true;
                    Trace.TraceWarning("Selected audio input is unavailable, so the system default is being used.");
                }
            }

            return devices.FirstOrDefault(device =>
                string.Equals(device.DeviceId, config.InputDeviceId, StringComparison.Ordinal))
                ?? devices.FirstOrDefault(device => device.IsDefault);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            InputDeviceFallbackUsed = !string.IsNullOrWhiteSpace(inputDeviceId);

            Trace.TraceWarning($"Audio input discovery failed, so the system default is being used: {ex.Message}");

            return null;
        }
    }

    private async Task StartCaptureAsync(AudioConfig config, AudioInputDevice? selectedInput, CancellationToken ct)
    {
        // The native device reports its preferred rate and maximum channel count,
        // not a complete matrix of formats. Probe compatible widths/rates only when
        // the backend explicitly rejects a stream configuration.
        Exception? lastFormatError = null;

        foreach (var format in AudioCaptureFormatSelection.CreateCandidates(
            selectedInput?.PreferredSampleRate ?? 0, selectedInput?.MaxInputChannels ?? 0))
        {
            ct.ThrowIfCancellationRequested();
            config.SampleRate = format.SampleRate;
            config.Channels = format.Channels;
            config.InputChannels = format.Channels;

            try
            {
                await StartConfiguredEngineAsync(config, ct);
                _captureSampleRate = format.SampleRate;
                _requestedCaptureChannels = format.Channels;
                Trace.TraceInformation($"Microphone capture opened: {format.Channels}ch " +
                    $"{format.SampleRate}Hz F32, but Opus remains 1ch {SampleRate}Hz.");

                return;
            }
            catch (Exception ex) when (AudioCaptureFormatSelection.IsUnsupportedFormatError(ex))
            {
                lastFormatError = ex;
                Trace.TraceWarning($"Microphone capture format {format.Channels}ch " +
                    $"{format.SampleRate}Hz was rejected: {ex.Message}");
            }
        }

        throw new InvalidOperationException(
            $"No supported microphone capture format could be opened. Last error: {lastFormatError?.Message}",
            lastFormatError);
    }

    private async Task StartConfiguredEngineAsync(AudioConfig config, CancellationToken ct)
    {
        try
        {
            await OwnaudioNet.InitializeAsync(config, useMockEngine: false, cancellationToken: ct);
            OwnaudioNet.Start();
            _started = true;
        }
        catch
        {
            // Failed candidates must not leave a partially opened global engine
            // behind for the next attempt or a later playback session.
            await ShutdownEngineAsync();

            throw;
        }
    }

    private static Task ShutdownEngineAsync()
    {
        // Finish releasing the shared engine even when the session has been cancelled.
        return OwnaudioNet.IsInitialized
            ? OwnaudioNet.ShutdownAsync(CancellationToken.None)
            : Task.CompletedTask;
    }

    private static void InvalidateWindowsDeviceIds()
    {
        Interlocked.Increment(ref _windowsDeviceGeneration);
        Volatile.Write(ref _windowsDeviceIdsLoaded, false);
    }

    private void OnDefaultOutputChanged()
    {
        // Called by Core Audio on a COM callback thread. Never stop/reopen here.
        InvalidateWindowsDeviceIds();
        Volatile.Write(ref _lastDefaultOutputChangeTicks, Stopwatch.GetTimestamp());
        Interlocked.Exchange(ref _outputRebindRequested, 1);
    }

    private static async Task<(string? Input, string? Output)> GetWindowsDefaultDeviceIdsAsync(CancellationToken ct)
    {
        await WindowsDevicesLock.WaitAsync(ct);

        try
        {
            if (!Volatile.Read(ref _windowsDeviceIdsLoaded))
            {
                // Capture a generation so a device change during enumeration cannot
                // accidentally mark stale IDs as valid. Enumerate only when the
                // native engine is stopped, preserving the WASAPI workaround.
                var generation = Volatile.Read(ref _windowsDeviceGeneration);
                var defaults = await Task.Run(() =>
                {
                    using var enumerator = NativeAudioEngine.Create();
                    var input = enumerator.EnumerateInputDevices()
                        .FirstOrDefault(device => device.IsDefaultInput)?.Name;
                    var output = enumerator.EnumerateOutputDevices()
                        .FirstOrDefault(device => device.IsDefaultOutput)?.Name;

                    return (Input: input, Output: output);
                }, ct);

                _windowsInputDeviceId = defaults.Input;
                _windowsOutputDeviceId = defaults.Output;
                Volatile.Write(ref _windowsDeviceIdsLoaded,
                    generation == Volatile.Read(ref _windowsDeviceGeneration));
            }

            return (_windowsInputDeviceId, _windowsOutputDeviceId);
        }
        finally
        {
            WindowsDevicesLock.Release();
        }
    }

    /// <summary>
    /// Rebinds playback to the Windows-selected device, outside the native callback.
    /// </summary>
    public async Task RefreshPlaybackOutputAsync(CancellationToken ct)
    {
        if (_playbackConfig is null || !OperatingSystem.IsWindows() ||
            Volatile.Read(ref _outputRebindRequested) == 0 ||
            DateTime.UtcNow < _nextOutputRebindUtc)
        {
            return;
        }

        // Windows may notify separately for console/multimedia roles. Coalesce
        // the burst before reopening a stream. The 20-ms playback loop is the
        // only caller of this method within a session.
        var changedAt = Volatile.Read(ref _lastDefaultOutputChangeTicks);

        if (changedAt > 0 && Stopwatch.GetElapsedTime(changedAt) < TimeSpan.FromMilliseconds(250))
        {
            return;
        }

        ct.ThrowIfCancellationRequested();
        Interlocked.Exchange(ref _outputRebindRequested, 0);

        try
        {
            _started = false;

            await ShutdownEngineAsync();

            var (input, output) = await GetWindowsDefaultDeviceIdsAsync(ct);

            if (output is null)
            {
                throw new InvalidOperationException("No default output device is available.");
            }

            _playbackConfig.InputDeviceId = input;
            _playbackConfig.OutputDeviceId = output;
            await OwnaudioNet.InitializeAsync(_playbackConfig, useMockEngine: false, cancellationToken: ct);
            OwnaudioNet.Start();
            _started = true;
            _nextOutputRebindUtc = default;
            Trace.TraceInformation($"Playback switched to Windows output: {output}");
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            _started = false;

            try
            {
                await ShutdownEngineAsync();
            }
            catch (Exception cleanupError)
            {
                Trace.TraceWarning($"Audio recovery cleanup failed: {cleanupError.Message}");
            }

            _nextOutputRebindUtc = DateTime.UtcNow.AddSeconds(2);
            Interlocked.Exchange(ref _outputRebindRequested, 1);
            Trace.TraceWarning($"Audio output rebind failed. Retrying: {ex.Message}");
        }
    }

    public byte[] Encode(short[] mono) => _encoder.Encode(mono);

    public short[] Decode(byte[]? opus)
    {
        var output = new short[FrameSamples];

        try
        {
            var input = opus ?? [];
            var samples = _decoder.Decode(input.AsSpan(), output.AsSpan(), FrameSamples, false);

            if (samples < FrameSamples)
            {
                Array.Clear(output, samples, FrameSamples - samples);
            }
        }
        catch (Exception ex) when (ex is ArgumentException or InvalidOperationException or OpusException)
        {
            Array.Clear(output);
        }

        return output;
    }

    public bool PlaybackAvailable => _started;

    public void Play(short[] mono)
    {
        if (!_started)
        {
            return; // The output is being reopened or recovery is pending.
        }

        var channels = Math.Max(1, OwnaudioNet.Engine?.ActualOutputChannels ?? 2);

        OwnaudioNet.Send(PcmInterleaver.ToInterleavedFloat(mono, channels));
    }

    public async Task CaptureAsync(Func<byte[], Task> broadcast, Action<short[]>? record,
        CancellationToken ct)
    {
        // Small adjustments follow clock drift, but full 2x "correction" is NOT permitted
        // without evidence that the actual source is using a different sample rate.
        var buffer = new ClockedCaptureBuffer(_captureSampleRate, compensateClockDrift: true);
        var leveler = new MicrophoneLeveler();
        var noiseGate = new MicrophoneNoiseGate();
        using var suppression = new MicrophoneRnnoiseSuppressor();
        using var linked = CancellationTokenSource.CreateLinkedTokenSource(ct);
        var captureTask = ReadMicrophoneAsync(buffer, linked.Token);

        try
        {
            using var timer = new PeriodicTimer(TimeSpan.FromMilliseconds(20));

            while (await timer.WaitForNextTickAsync(ct))
            {
                if (captureTask.IsCompleted)
                {
                    await captureTask;
                }

                var pcm = new short[FrameSamples];
                var received = buffer.ReadFrame(pcm);
                // RNNoise operates on 48-kHz mono PCM before automatic gain and gating.
                // It is never called by recast or listener playback paths.
                var suppressionEnabled = Volatile.Read(ref _noiseSuppressionEnabled) != 0;
                var suppressionStrength = Volatile.Read(ref _noiseSuppressionStrengthPercent);

                if (!suppressionEnabled)
                {
                    suppression.Reset();
                    Volatile.Write(ref _noiseSuppressionError, null);
                }

                var suppressed = received && suppressionEnabled && suppressionStrength > 0 &&
                    suppression.TryProcess(pcm, suppressionStrength);

                Volatile.Write(ref _noiseSuppressionActive, suppressed ? 1 : 0);

                if (suppressionEnabled)
                {
                    Volatile.Write(ref _noiseSuppressionError, suppression.Error);
                }

                var db = received ? leveler.Process(pcm) : -120d;
                // Gate the same mono PCM delivered to optional MP3 recording and Opus.
                // Meters continue to describe the input before the gate.
                var gateOpen = noiseGate.Process(pcm,
                    Volatile.Read(ref _noiseGateEnabled) != 0,
                    Volatile.Read(ref _noiseGateThresholdDb));

                // Publish the actual post-gain mono detector level for the UI.
                // It is measured before the gate attenuates the outgoing samples.
                Volatile.Write(ref _noiseGateDetectorRmsDb, noiseGate.DetectorRmsDb);
                Volatile.Write(ref _noiseGateOpen, gateOpen ? 1 : 0);
                UpdateCaptureDiagnostics(buffer, db, leveler.Gain);
                record?.Invoke(pcm);
                await broadcast(Encode(pcm));
            }
        }
        finally
        {
            Volatile.Write(ref _noiseGateOpen, 0);
            Volatile.Write(ref _noiseGateDetectorRmsDb, double.NegativeInfinity);
            Volatile.Write(ref _noiseSuppressionActive, 0);
            Volatile.Write(ref _noiseSuppressionError, null);
            await linked.CancelAsync();

            try
            {
                await captureTask;
            }
            catch (OperationCanceledException) when (linked.IsCancellationRequested)
            {
                // Expected cancellation when stopping capture.
            }
        }
    }

    private void UpdateCaptureDiagnostics(ClockedCaptureBuffer buffer, double db, float gain)
    {
        var format = Volatile.Read(ref _captureFormat);
        var physical = Math.Max(1, OwnaudioNet.Engine?.ActualInputChannels ?? 1);

        Volatile.Write(ref _captureDiagnostics, new AudioCaptureDiagnostics(
            format?.RawSamplesPerSecond ?? 0,
            format?.SourceRateHz ?? _captureSampleRate,
            format?.BufferChannels ?? 1,
            physical,
            db, gain,
            buffer.UnderrunFrames,
            buffer.DroppedSamples,
            buffer.BufferedMilliseconds));
    }

    private async Task ReadMicrophoneAsync(ClockedCaptureBuffer buffer, CancellationToken ct)
    {
        var physical = Math.Max(1, OwnaudioNet.Engine?.ActualInputChannels ?? 1);
        var layout = new CaptureChannelLayout(_requestedCaptureChannels, physical, _captureSampleRate);
        var meter = new CaptureRateMeter();
        var watch = Stopwatch.StartNew();
        var last = watch.Elapsed;

        while (!ct.IsCancellationRequested)
        {
            var samples = OwnaudioNet.Receive(out var count);

            if (samples is null)
            {
                await Task.Delay(4, ct);
                continue;
            }

            try
            {
                if (count <= 0 || count > samples.Length)
                {
                    continue;
                }

                var now = watch.Elapsed;
                var observed = meter.Observe(count, now - last);

                last = now;

                if (observed is not null)
                {
                    ApplyMeasuredFormat(layout, buffer, observed.Value, physical);
                }

                // Meter the raw buffer before choosing the strongest channel for mono Opus.
                // CaptureChannelLayout establishes whether Receive() is actually interleaved.
                Volatile.Write(ref _inputLevels, MicrophoneInputLevelMeter.Measure(
                    samples.AsSpan(0, count), layout.BufferChannels));

                var mono = MonoCaptureAdapter.Extract(samples.AsSpan(0, count), layout.BufferChannels);

                buffer.Push(mono);
            }
            finally
            {
                OwnaudioNet.ReturnInputBuffer(samples);
            }
        }
    }

    private void ApplyMeasuredFormat(CaptureChannelLayout layout, ClockedCaptureBuffer buffer,
        double rawRate, int physicalChannels)
    {
        if (layout.Observe(rawRate))
        {
            buffer.Reset(); // Never mix interleaved stereo with mono samples in one ring.
        }

        var sourceRate = rawRate / layout.BufferChannels;
        var mismatch = Math.Abs(sourceRate - SampleRate) / SampleRate;
        // Windows's requested 48 kHz source may drift slightly. Treat only a
        // substantial, sustained format mismatch as needing full-rate resampling.
        var adjustedRate = mismatch > 0.04 ? sourceRate : SampleRate;

        if (adjustedRate is >= 8_000 and <= 192_000)
        {
            buffer.SetInputRate(adjustedRate);
        }

        Volatile.Write(ref _captureFormat, new CaptureFormatSnapshot(
            rawRate, sourceRate, layout.BufferChannels, physicalChannels));
    }

    public async Task PlayBufferedAsync(AdaptiveJitterBuffer buffer, Action<short[], AudioFrame?>? record,
        CancellationToken ct, Action<PlayoutKind>? onPlayout = null)
    {
        using var clock = new PeriodicTimer(TimeSpan.FromMilliseconds(20));

        AudioFrame? lastFrame = null;

        while (await clock.WaitForNextTickAsync(ct))
        {
            await RefreshPlaybackOutputAsync(ct);

            var result = buffer.Take();

            if (result.Kind == PlayoutKind.Buffering)
            {
                continue;
            }

            if (result.Kind == PlayoutKind.Frame)
            {
                lastFrame = result.Frame;
            }

            var pcm = Decode(result.Kind == PlayoutKind.Frame ? result.Frame.Opus : null);

            // Silence is explicit, never inferred from volume or a possibly delayed title.
            if (lastFrame is { IsStandby: true })
            {
                Array.Clear(pcm);
            }

            record?.Invoke(pcm, lastFrame);

            if (!_started)
            {
                continue;
            }

            Play(pcm);
            // Only record successful submission, not prebuffering or failed output calls.
            onPlayout?.Invoke(result.Kind);
        }
    }

    public async ValueTask DisposeAsync()
    {
        try
        {
            if (OperatingSystem.IsWindows())
            {
                _defaultOutputWatcher?.Dispose();
            }

            _defaultOutputWatcher = null;
            _started = false;

            await ShutdownEngineAsync();
        }
        finally
        {
            _encoder.Dispose();
            _decoder.Dispose();
        }
    }
}
