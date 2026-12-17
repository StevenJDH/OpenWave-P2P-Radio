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
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace OpenWave.Audio.Microphone;

/// <summary>
/// Optional native RNNoise denoising on 48-kHz mono PCM. RNNoise works on 480-sample
/// (10-ms) frames in signed PCM16 amplitude units, not normalized [-1, 1] floats.
/// Keep one native state for each live capture session to preserve model history.
/// </summary>
public sealed class MicrophoneRnnoiseSuppressor : IDisposable
{
    public const int FrameSamples = 480;
    public const int DefaultStrengthPercent = 80;
    private IntPtr _state;
    private bool _unavailable;

    public string? Error { get; private set; }

    /// <summary>
    /// Tries to denoise a 20-ms (960-sample) Opus-sized frame without changing it
    /// if native RNNoise is unavailable. The wet/dry mix is in integer PCM units.
    /// </summary>
    public bool TryProcess(Span<short> pcm, int strengthPercent)
    {
        if (pcm.Length != AudioEngine.FrameSamples)
        {
            throw new ArgumentException("RNNoise expects exactly 960 mono PCM samples.", nameof(pcm));
        }

        strengthPercent = Math.Clamp(strengthPercent, 0, 100);

        if (strengthPercent == 0)
        {
            return true;
        }

        if (_unavailable)
        {
            return false;
        }

        try
        {
            if (_state == IntPtr.Zero)
            {
                if (RnnoiseNative.GetFrameSize() != FrameSamples)
                {
                    throw new InvalidOperationException("RNNoise must use 480 samples at 48 kHz.");
                }

                _state = RnnoiseNative.Create(IntPtr.Zero);

                if (_state == IntPtr.Zero)
                {
                    throw new InvalidOperationException("RNNoise could not create its denoising state.");
                }
            }

            // Do not partially modify outgoing PCM if a native call fails.
            Span<short> processed = stackalloc short[AudioEngine.FrameSamples];
            Span<float> input = stackalloc float[FrameSamples];
            Span<float> output = stackalloc float[FrameSamples];

            for (var block = 0; block < 2; block++)
            {
                var offset = block * FrameSamples;

                for (var index = 0; index < FrameSamples; index++)
                {
                    input[index] = pcm[offset + index];
                }

                RnnoiseNative.Process(_state, output, input);

                for (var index = 0; index < FrameSamples; index++)
                {
                    processed[offset + index] = MixSample(pcm[offset + index], output[index], strengthPercent);
                }
            }

            processed.CopyTo(pcm);

            return true;
        }
        catch (Exception ex) when (ex is DllNotFoundException or EntryPointNotFoundException or
            BadImageFormatException or InvalidOperationException)
        {
            // Suppression is opt-in: a missing/incompatible native library must
            // never terminate a live broadcast, corrupt its PCM, or affect recasts.
            Error = ex switch
            {
                DllNotFoundException => "RNNoise native library is missing",
                EntryPointNotFoundException => "RNNoise native library does not expose the required API",
                BadImageFormatException => "RNNoise native library has the wrong platform or architecture",
                _ => ex.Message
            };
            _unavailable = true;
            Trace.TraceWarning($"Microphone noise suppression disabled for this session: {Error}");
            DisposeState();

            return false;
        }
    }

    /// <summary>
    /// Blend original PCM with RNNoise output, where 0% is bit-for-bit dry.
    /// </summary>
    public static short MixSample(short dry, float wet, int strengthPercent)
    {
        var amount = Math.Clamp(strengthPercent, 0, 100) / 100f;

        if (amount <= 0f)
        {
            return dry;
        }

        if (!float.IsFinite(wet))
        {
            return dry;
        }

        var mixed = dry + ((wet - dry) * amount);

        return (short)Math.Clamp(MathF.Round(mixed), short.MinValue, short.MaxValue);
    }

    /// <summary>
    /// Reset model history after disabling or changing live sessions.
    /// </summary>
    public void Reset()
    {
        DisposeState();
        _unavailable = false;
        Error = null;
    }

    private void DisposeState()
    {
        if (_state == IntPtr.Zero)
        {
            return;
        }

        var state = _state;

        _state = IntPtr.Zero;

        // A mismatched native build may lack even the destroy entry point.
        // Cleanup failures must not take down a working live broadcast.
        try
        {
            RnnoiseNative.Destroy(state);
        }
        catch (Exception ex) when (ex is DllNotFoundException or EntryPointNotFoundException or
            BadImageFormatException)
        {
            Trace.TraceWarning($"RNNoise state cleanup failed: {ex.Message}");
        }
    }

    public void Dispose() => DisposeState();
}

/// <summary>
/// Native AOT-compatible bindings for the upstream RNNoise C ABI.
/// </summary>
internal static partial class RnnoiseNative
{
    [LibraryImport("rnnoise", EntryPoint = "rnnoise_get_frame_size")]
    [UnmanagedCallConv(CallConvs = new[] { typeof(CallConvCdecl) })]
    internal static partial int GetFrameSize();

    [LibraryImport("rnnoise", EntryPoint = "rnnoise_create")]
    [UnmanagedCallConv(CallConvs = new[] { typeof(CallConvCdecl) })]
    internal static partial IntPtr Create(IntPtr model);

    [LibraryImport("rnnoise", EntryPoint = "rnnoise_destroy")]
    [UnmanagedCallConv(CallConvs = new[] { typeof(CallConvCdecl) })]
    internal static partial void Destroy(IntPtr state);

    [LibraryImport("rnnoise", EntryPoint = "rnnoise_process_frame")]
    [UnmanagedCallConv(CallConvs = new[] { typeof(CallConvCdecl) })]
    private static unsafe partial float ProcessFrame(IntPtr state, float* output, float* input);

    internal static unsafe void Process(IntPtr state, Span<float> output, Span<float> input)
    {
        fixed (float* destination = output)
        {
            fixed (float* source = input)
            {
                _ = ProcessFrame(state, destination, source);
            }
        }
    }
}
