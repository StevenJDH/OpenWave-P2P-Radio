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


// Ignore Spelling: Pcm Interleaver

namespace OpenWave.Audio.Playback;

/// <summary>
/// Converts one channel of 16-bit PCM into the interleaved float format required
/// by OwnAudioSharp's direct output ring. Each sample is duplicated per output channel.
/// </summary>
public static class PcmInterleaver
{
    public static float[] ToInterleavedFloat(ReadOnlySpan<short> mono, int outputChannels)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(outputChannels);

        var output = new float[checked(mono.Length * outputChannels)];

        for (var frame = 0; frame < mono.Length; frame++)
        {
            var value = mono[frame] / 32768f;
            var offset = frame * outputChannels;

            for (var channel = 0; channel < outputChannels; channel++)
            {
                output[offset + channel] = value;
            }
        }

        return output;
    }
}
