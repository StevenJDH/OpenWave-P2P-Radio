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
/// RMS and sample-peak amplitudes measured before the capture path is reduced to mono.
/// </summary>
public sealed record MicrophoneInputLevels(
    float LeftRms, float RightRms, float LeftPeak, float RightPeak, bool IsStereo);

/// <summary>
/// Reads display-only channel levels without altering the captured PCM.
/// </summary>
public static class MicrophoneInputLevelMeter
{
    public static MicrophoneInputLevels Measure(ReadOnlySpan<float> samples, int bufferChannels)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(bufferChannels, 1);

        var stereo = bufferChannels >= 2;
        var frames = samples.Length / bufferChannels;

        if (frames == 0)
        {
            return new MicrophoneInputLevels(0f, 0f, 0f, 0f, stereo);
        }

        double leftEnergy = 0d;
        double rightEnergy = 0d;
        var leftPeak = 0f;
        var rightPeak = 0f;

        for (var frame = 0; frame < frames; frame++)
        {
            var offset = frame * bufferChannels;
            var left = SafeMagnitude(samples[offset]);
            var right = stereo ? SafeMagnitude(samples[offset + 1]) : left;

            leftEnergy += (double)left * left;
            rightEnergy += (double)right * right;
            leftPeak = Math.Max(leftPeak, left);
            rightPeak = Math.Max(rightPeak, right);
        }

        return new MicrophoneInputLevels(
            (float)Math.Sqrt(leftEnergy / frames), (float)Math.Sqrt(rightEnergy / frames),
            leftPeak, rightPeak, stereo);
    }

    /// <summary>
    /// Adjusts the independent meter readings for the current microphone gain without
    /// changing captured audio. RMS is approximate if amplified samples would clip.
    /// </summary>
    public static MicrophoneInputLevels AdjustForGain(MicrophoneInputLevels levels, float gain)
    {
        // The capture pipeline supplies a finite, positive gain. Fall back safely if unavailable.
        if (!float.IsFinite(gain) || gain < 0f)
        {
            gain = 1f;
        }

        return levels with
        {
            LeftRms = ScaleAmplitude(levels.LeftRms, gain),
            RightRms = ScaleAmplitude(levels.RightRms, gain),
            LeftPeak = ScaleAmplitude(levels.LeftPeak, gain),
            RightPeak = ScaleAmplitude(levels.RightPeak, gain)
        };
    }

    private static float ScaleAmplitude(float amplitude, float gain)
        => float.IsFinite(amplitude) && amplitude > 0f
            ? Math.Clamp(amplitude * gain, 0f, 1f)
            : 0f;

    private static float SafeMagnitude(float sample)
        => float.IsFinite(sample) ? Math.Clamp(MathF.Abs(sample), 0f, 1f) : 0f;
}
