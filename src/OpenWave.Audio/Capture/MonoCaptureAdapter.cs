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

namespace OpenWave.Audio.Capture;

/// <summary>
/// Converts received interleaved PCM into mono using the BUFFER width.
/// </summary>
public static class MonoCaptureAdapter
{
    public static float[] Extract(ReadOnlySpan<float> samples, int bufferChannels)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(bufferChannels, 1);

        var frames = samples.Length / bufferChannels;
        var mono = new float[frames];

        if (bufferChannels == 1)
        {
            samples[..frames].CopyTo(mono);

            return mono;
        }

        var selected = FindStrongestChannel(samples, frames, bufferChannels);

        for (var i = 0; i < frames; i++)
        {
            mono[i] = samples[(i * bufferChannels) + selected];
        }

        return mono;
    }

    private static int FindStrongestChannel(ReadOnlySpan<float> samples, int frames, int channels)
    {
        var winner = 0;
        var loudest = 0d;

        for (var channel = 0; channel < channels; channel++)
        {
            var energy = 0d;

            for (var frame = 0; frame < frames; frame++)
            {
                var sample = samples[(frame * channels) + channel];

                energy += (double)sample * sample;
            }

            if (energy <= loudest)
            {
                continue;
            }

            loudest = energy;
            winner = channel;
        }

        return winner;
    }
}
