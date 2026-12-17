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
/// A requested native capture format, independent of the fixed Opus format.
/// </summary>
public readonly record struct AudioCaptureFormat(int SampleRate, int Channels);

/// <summary>
/// Orders capture attempts using the native device's preferred rate and input capacity.
/// MaxInputChannels is not a supported-format list: the backend must confirm each attempt.
/// </summary>
public static class AudioCaptureFormatSelection
{
    public static IReadOnlyList<AudioCaptureFormat> CreateCandidates(int preferredSampleRate,
        int maxInputChannels)
    {
        var results = new List<AudioCaptureFormat>();
        var primaryChannels = maxInputChannels >= 2 ? 2 : 1;
        // If the device advertises only mono, never request an unsupported stereo width.
        var allowStereo = maxInputChannels != 1;

        void AddRate(int rate)
        {
            if (rate is < 8_000 or > 192_000)
            {
                return;
            }

            Add(rate, primaryChannels);

            if (allowStereo)
            {
                Add(rate, primaryChannels == 2 ? 1 : 2);
            }
        }

        void Add(int rate, int channels)
        {
            var format = new AudioCaptureFormat(rate, channels);

            if (!results.Contains(format))
            {
                results.Add(format);
            }
        }

        // Prefer what the device reports, falling back to established common rates.
        AddRate(preferredSampleRate);
        AddRate(AudioEngine.SampleRate);
        AddRate(44_100);

        return results;
    }

    public static bool IsUnsupportedFormatError(Exception exception)
    {
        ArgumentNullException.ThrowIfNull(exception);

        for (Exception? current = exception; current is not null; current = current.InnerException)
        {
            if (current.Message.Contains("unsupported stream configuration", StringComparison.OrdinalIgnoreCase) ||
                current.Message.Contains("stream configuration not supported", StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
        }

        return false;
    }
}
