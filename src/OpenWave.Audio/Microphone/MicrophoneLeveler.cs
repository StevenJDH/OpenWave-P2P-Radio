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

namespace OpenWave.Audio.Microphone;

/// <summary>
/// Gentle microphone gain with a ceiling, never amplifies digital silence.
/// </summary>
public sealed class MicrophoneLeveler
{
    private float _gain = 1f;

    public float Gain => _gain;

    public double Process(Span<short> samples)
    {
        if (samples.IsEmpty)
        {
            return double.NegativeInfinity;
        }

        double energy = 0;

        foreach (var sample in samples)
        {
            var normalized = sample / 32768d;

            energy += normalized * normalized;
        }

        var rms = Math.Sqrt(energy / samples.Length);

        if (rms > 0.006)
        {
            var desired = (float)Math.Clamp(0.12 / rms, 1, 6);

            _gain += (desired - _gain) * 0.04f;
        }

        for (var index = 0; index < samples.Length; index++)
        {
            var amplified = samples[index] * _gain;

            samples[index] = (short)Math.Clamp(MathF.Round(amplified), short.MinValue, short.MaxValue);
        }

        return rms > 0 ? 20 * Math.Log10(rms) : double.NegativeInfinity;
    }
}
