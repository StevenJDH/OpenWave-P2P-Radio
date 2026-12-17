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

using Xunit;
using OpenWave.Audio.Microphone;

namespace OpenWave.Tests.Audio;

public sealed class MicrophoneInputLevelMeterTests
{
    [Fact]
    public void MonoCaptureMirrorsTheInputOnBothMeters()
    {
        var levels = MicrophoneInputLevelMeter.Measure([0.5f, -0.5f], 1);

        Assert.False(levels.IsStereo);
        Assert.Equal(0.5f, levels.LeftRms);
        Assert.Equal(levels.LeftRms, levels.RightRms);
        Assert.Equal(0.5f, levels.LeftPeak);
        Assert.Equal(levels.LeftPeak, levels.RightPeak);
    }

    [Fact]
    public void InterleavedStereoKeepsTheTwoChannelsSeparate()
    {
        var levels = MicrophoneInputLevelMeter.Measure([0.5f, 0.25f, -0.5f, 0.25f], 2);

        Assert.True(levels.IsStereo);
        Assert.Equal(0.5f, levels.LeftRms);
        Assert.Equal(0.25f, levels.RightRms);
        Assert.Equal(0.5f, levels.LeftPeak);
        Assert.Equal(0.25f, levels.RightPeak);
    }

    [Fact]
    public void DoesNotTreatAnIncompleteFrameAsAudio()
    {
        var levels = MicrophoneInputLevelMeter.Measure([0.2f, 0.3f, 0.9f], 2);

        Assert.True(levels.IsStereo);
        Assert.InRange(levels.LeftRms, 0.19f, 0.21f);
        Assert.InRange(levels.RightRms, 0.29f, 0.31f);
        Assert.Equal(0.2f, levels.LeftPeak);
        Assert.Equal(0.3f, levels.RightPeak);
    }

    [Fact]
    public void GainAdjustedMeterKeepsIndependentStereoLevelsWithoutModifyingInput()
    {
        var original = new MicrophoneInputLevels(0.1f, 0.25f, 0.3f, 0.4f, true);

        var adjusted = MicrophoneInputLevelMeter.AdjustForGain(original, 2f);

        Assert.Equal(new MicrophoneInputLevels(0.2f, 0.5f, 0.6f, 0.8f, true), adjusted);
        Assert.Equal(new MicrophoneInputLevels(0.1f, 0.25f, 0.3f, 0.4f, true), original);
    }

    [Fact]
    public void GainAdjustedMeterClampsAtFullScaleAndPreservesMonoLayout()
    {
        var mono = new MicrophoneInputLevels(0.7f, 0.7f, 0.9f, 0.9f, false);

        var adjusted = MicrophoneInputLevelMeter.AdjustForGain(mono, 2f);

        Assert.Equal(new MicrophoneInputLevels(1f, 1f, 1f, 1f, false), adjusted);
    }

    [Fact]
    public void InvalidGainDoesNotCorruptDisplayReadings()
    {
        var input = new MicrophoneInputLevels(0.1f, 0.25f, 0.3f, 0.4f, true);

        Assert.Equal(input, MicrophoneInputLevelMeter.AdjustForGain(input, float.NaN));
        Assert.Equal(input, MicrophoneInputLevelMeter.AdjustForGain(input, float.PositiveInfinity));
    }

    [Fact]
    public void InvalidValuesAndEmptyBuffersCannotCorruptTheLevels()
    {
        var levels = MicrophoneInputLevelMeter.Measure(
            [float.NaN, float.PositiveInfinity, -5f, 0.1f], 2);

        Assert.Equal(1f, levels.LeftPeak);
        Assert.Equal(0.1f, levels.RightPeak);
        Assert.True(float.IsFinite(levels.LeftRms));
        Assert.True(float.IsFinite(levels.RightRms));
        Assert.Equal(0f, MicrophoneInputLevelMeter.Measure([], 1).LeftRms);
        Assert.Throws<ArgumentOutOfRangeException>(() => MicrophoneInputLevelMeter.Measure([], 0));
    }
}
