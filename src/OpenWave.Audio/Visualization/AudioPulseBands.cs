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

namespace OpenWave.Audio.Visualization;

/// <summary>
/// Maintains a stationary, frequency-aligned amplitude profile for the amber pulse.
/// The left-to-right positions correspond to the same FFT bands as the spectrum bars.
/// </summary>
public sealed class AudioPulseBands
{
    private const float DecayFactor = 0.78f;
    private const float BaselineMix = 0.78f;
    private const float BaselineOffset = 0.03f;
    private const float ContrastPower = 1.85f;
    private const float TrebleTiltMax = 1.85f;
    private readonly float[] _levels = new float[AudioSpectrumAnalyzer.BandCount];

    /// <summary>
    /// Applies the current FFT levels without shifting their horizontal positions.
    /// </summary>
    public void Update(ReadOnlySpan<float> bands)
    {
        if (bands.Length != _levels.Length)
        {
            throw new ArgumentException("Unexpected spectrum band count.", nameof(bands));
        }

        Span<float> tilted = stackalloc float[AudioSpectrumAnalyzer.BandCount];
        var average = ApplyTiltAndMeasureAverage(bands, tilted);
        var baseline = Math.Min((average * BaselineMix) + BaselineOffset, 0.75f);

        for (var index = 0; index < _levels.Length; index++)
        {
            // Emphasize dominant frequency peaks so quieter regions flatten into calm valleys.
            var normalized = Normalize(tilted[index], baseline);
            var emphasized = MathF.Pow(normalized, ContrastPower);

            _levels[index] = Math.Max(emphasized, _levels[index] * DecayFactor);
        }
    }

    /// <summary>
    /// Returns the stationary positive amplitude envelope (0 to 1) from bass (0) to treble (1).
    /// </summary>
    public float Sample(double position)
    {
        var clamped = Math.Clamp(position, 0d, 1d);
        var offset = clamped * (_levels.Length - 1);
        var left = (int)offset;
        var envelope = left >= _levels.Length - 1
            ? _levels[^1]
            : LerpSmooth(_levels[left], _levels[left + 1], (float)(offset - left));

        // Gently taper the outer 6% edges so the line starts and ends smoothly at center.
        var edgeTaper = Math.Min(1f, (float)(Math.Min(clamped, 1d - clamped) / 0.06d));

        return envelope * edgeTaper;
    }

    /// <summary>
    /// Immediately clears all amplitudes when playback stops or the style changes.
    /// </summary>
    public void Reset() => Array.Clear(_levels);

    private static float ApplyTiltAndMeasureAverage(ReadOnlySpan<float> bands, Span<float> tilted)
    {
        var sum = 0f;
        var lastIndex = Math.Max(1, bands.Length - 1);

        for (var index = 0; index < bands.Length; index++)
        {
            var raw = float.IsFinite(bands[index]) ? Math.Clamp(bands[index], 0f, 1f) : 0f;
            var t = (float)index / lastIndex;
            var tilt = 1f + (t * (TrebleTiltMax - 1f));
            var boosted = Math.Min(1f, raw * tilt);

            tilted[index] = boosted;
            sum += boosted;
        }

        return sum / bands.Length;
    }

    private static float LerpSmooth(float a, float b, float fraction)
    {
        var smooth = fraction * fraction * (3f - 2f * fraction);

        return a + (b - a) * smooth;
    }

    private static float Normalize(float value, float baseline)
    {
        if (value <= baseline)
        {
            return 0f;
        }

        return (value - baseline) / (1f - baseline);
    }
}
