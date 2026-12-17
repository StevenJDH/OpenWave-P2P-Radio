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

using System.Numerics;

namespace OpenWave.Audio.Visualization;

/// <summary>
/// Captures a short window of playback PCM for a read-only, logarithmic spectrum display.
/// FFT work runs when the UI requests a snapshot, never on the audio playout thread.
/// </summary>
public sealed class AudioSpectrumAnalyzer
{
    public const int BandCount = 32;
    public const int WaveformPointCount = 96;
    public const int SampleRate = AudioEngine.SampleRate;

    private const int TransformSize = 2048;
    private const int TransformBits = 11;
    private const double LowestFrequency = 55d;
    private const double HighestFrequency = 16_000d;
    private readonly Lock _gate = new();
    private readonly short[] _samples = new short[TransformSize];
    private int _writeIndex;
    private bool _hasSamples;

    /// <summary>
    /// Copies playback samples without performing FFT calculations.
    /// </summary>
    public void AppendSamples(ReadOnlySpan<short> samples)
    {
        if (samples.IsEmpty)
        {
            return;
        }

        lock (_gate)
        {
            foreach (var sample in samples)
            {
                _samples[_writeIndex] = sample;
                _writeIndex = (_writeIndex + 1) % TransformSize;
            }

            _hasSamples = true;
        }
    }

    /// <summary>
    /// Clears all signal history when a playback session ends or loses audio.
    /// </summary>
    public void Reset()
    {
        lock (_gate)
        {
            Array.Clear(_samples);
            _writeIndex = 0;
            _hasSamples = false;
        }
    }

    /// <summary>
    /// Returns normalized, low-to-high frequency levels in the range [0, 1].
    /// </summary>
    public float[] GetLevels()
    {
        var window = new short[TransformSize];

        lock (_gate)
        {
            if (!_hasSamples)
            {
                return new float[BandCount];
            }

            for (var index = 0; index < window.Length; index++)
            {
                window[index] = _samples[(_writeIndex + index) % TransformSize];
            }
        }

        var spectrum = BuildWindowedSpectrum(window);

        Transform(spectrum);

        return GetBandLevels(spectrum);
    }

    /// <summary>
    /// Returns the recent PCM signal's RMS envelope for a read-only waveform display.
    /// The envelope is independent of the FFT and does not modify playback samples.
    /// </summary>
    public float[] GetWaveformEnvelope()
    {
        var envelope = new float[WaveformPointCount];
        var window = new short[TransformSize];

        lock (_gate)
        {
            if (!_hasSamples)
            {
                return envelope;
            }

            for (var index = 0; index < window.Length; index++)
            {
                window[index] = _samples[(_writeIndex + index) % TransformSize];
            }
        }

        for (var point = 0; point < envelope.Length; point++)
        {
            envelope[point] = MeasureEnvelope(window, point);
        }

        return envelope;
    }

    private static float MeasureEnvelope(short[] window, int point)
    {
        var first = point * TransformSize / WaveformPointCount;
        var last = (point + 1) * TransformSize / WaveformPointCount;
        var sum = 0d;

        for (var index = first; index < last; index++)
        {
            var sample = window[index] / 32768d;

            sum += sample * sample;
        }

        // Scale quiet program material for display without changing playback gain.
        return (float)Math.Clamp(Math.Sqrt(sum / (last - first)) * 2.5d, 0d, 1d);
    }

    private static Complex[] BuildWindowedSpectrum(short[] samples)
    {
        var spectrum = new Complex[TransformSize];

        for (var index = 0; index < spectrum.Length; index++)
        {
            // Hann window suppresses frequency leakage at the frame edges.
            var taper = 0.5d - 0.5d * Math.Cos(2d * Math.PI * index / (TransformSize - 1));

            spectrum[index] = new Complex(samples[index] * taper / 32768d, 0);
        }

        return spectrum;
    }

    private static void Transform(Complex[] values)
    {
        for (var index = 0; index < values.Length; index++)
        {
            var reversed = ReverseBits(index);

            if (reversed > index)
            {
                (values[index], values[reversed]) = (values[reversed], values[index]);
            }
        }

        for (var length = 2; length <= TransformSize; length *= 2)
        {
            TransformStage(values, length);
        }
    }

    private static int ReverseBits(int value)
    {
        var reversed = 0;

        for (var bit = 0; bit < TransformBits; bit++)
        {
            reversed = (reversed << 1) | (value & 1);
            value >>= 1;
        }

        return reversed;
    }

    private static void TransformStage(Complex[] values, int length)
    {
        var half = length / 2;
        var rotation = Complex.FromPolarCoordinates(1, -2d * Math.PI / length);

        for (var start = 0; start < values.Length; start += length)
        {
            var factor = Complex.One;

            for (var offset = 0; offset < half; offset++)
            {
                var even = values[start + offset];
                var odd = values[start + offset + half] * factor;

                values[start + offset] = even + odd;
                values[start + offset + half] = even - odd;
                factor *= rotation;
            }
        }
    }

    private static float[] GetBandLevels(Complex[] spectrum)
    {
        var levels = new float[BandCount];

        for (var band = 0; band < levels.Length; band++)
        {
            var low = BandFrequency(band);
            var high = BandFrequency(band + 1);
            var start = Math.Max(1, (int)Math.Floor(low * TransformSize / SampleRate));
            var end = Math.Min(TransformSize / 2 - 1,
                Math.Max(start, (int)Math.Ceiling(high * TransformSize / SampleRate) - 1));

            levels[band] = MeasureBand(spectrum, start, end);
        }

        return levels;
    }

    private static double BandFrequency(int band)
        => LowestFrequency * Math.Pow(HighestFrequency / LowestFrequency, (double)band / BandCount);

    private static float MeasureBand(Complex[] spectrum, int first, int last)
    {
        var peak = 0d;

        for (var index = first; index <= last; index++)
        {
            peak = Math.Max(peak, spectrum[index].Magnitude);
        }

        // A full-scale sine yields approximately TransformSize / 4 after Hann tapering.
        var amplitude = peak / (TransformSize / 4d);
        var db = 20d * Math.Log10(Math.Max(amplitude, 1e-8d));

        return (float)Math.Clamp((db + 72d) / 72d, 0d, 1d);
    }
}
