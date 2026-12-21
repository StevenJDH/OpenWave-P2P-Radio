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


// Ignore Spelling: Nonfinite

using OpenWave.Audio.Visualization;
using Xunit;

namespace OpenWave.Tests.Audio;

public sealed class AudioPulseBandsTests
{
    [Fact]
    public void StartsFlatAndResetClearsEveryFrequencyPosition()
    {
        var pulse = new AudioPulseBands();

        Assert.Equal(0f, pulse.Sample(0.5d));

        pulse.Update(FrequencyPeak(15, 0.8f));
        Assert.True(pulse.Sample(15d / (AudioSpectrumAnalyzer.BandCount - 1)) > 0.4f);

        pulse.Reset();
        Assert.All(new[] { 0d, 0.25d, 0.5d, 0.75d, 1d },
            position => Assert.Equal(0f, pulse.Sample(position)));
    }

    [Theory]
    [InlineData(2)]
    [InlineData(16)]
    [InlineData(29)]
    public void EachFrequencyBandStaysAtItsOwnHorizontalPosition(int band)
    {
        var pulse = new AudioPulseBands();
        var progress = band / (double)(AudioSpectrumAnalyzer.BandCount - 1);

        pulse.Update(FrequencyPeak(band, 0.9f));

        var initial = pulse.Sample(progress);

        Assert.InRange(initial, 0.85f, 1.0f);

        for (var index = 0; index < AudioSpectrumAnalyzer.BandCount; index++)
        {
            if (Math.Abs(index - band) <= 1)
            {
                continue;
            }

            Assert.Equal(0f, pulse.Sample(index / (double)(AudioSpectrumAnalyzer.BandCount - 1)));
        }

        // A new frame decays amplitude in place (DecayFactor = 0.78f) without shifting horizontally.
        pulse.Update(new float[AudioSpectrumAnalyzer.BandCount]);

        var decayed = pulse.Sample(progress);

        Assert.InRange(decayed, initial * 0.77f, initial * 0.79f);
    }

    [Fact]
    public void OuterEdgesTaperToZeroAtBoundaries()
    {
        var pulse = new AudioPulseBands();
        var full = new float[AudioSpectrumAnalyzer.BandCount];

        Array.Fill(full, 1f);
        pulse.Update(full);

        Assert.Equal(0f, pulse.Sample(0d));
        Assert.Equal(0f, pulse.Sample(1d));
        Assert.True(pulse.Sample(0.5d) > 0.5f);
    }

    [Fact]
    public void BroadEvenEnergyStaysLowWhileStandoutBandsRemainVisible()
    {
        var pulse = new AudioPulseBands();
        var mostlyFlat = new float[AudioSpectrumAnalyzer.BandCount];

        Array.Fill(mostlyFlat, 0.42f);
        pulse.Update(mostlyFlat);

        // Outer edges taper to zero, and uniform background energy stays low across the bar.
        Assert.Equal(0f, pulse.Sample(0d));
        Assert.Equal(0f, pulse.Sample(1d));
        Assert.All(new[] { 0.25d, 0.5d, 0.75d },
            position => Assert.InRange(pulse.Sample(position), 0f, 0.25f));

        var withPeak = new float[AudioSpectrumAnalyzer.BandCount];

        Array.Fill(withPeak, 0.42f);
        withPeak[10] = 0.88f;
        pulse.Update(withPeak);
        Assert.True(pulse.Sample(10d / 31d) > 0.65f);
        Assert.InRange(pulse.Sample(20d / 31d), 0f, 0.15f);
    }

    [Fact]
    public void ValuesDecayDuringSilenceAndNeverScrollToOtherBands()
    {
        var pulse = new AudioPulseBands();

        pulse.Update(FrequencyPeak(5, 1f));

        for (var frame = 0; frame < 25; frame++)
        {
            pulse.Update(new float[AudioSpectrumAnalyzer.BandCount]);
        }

        Assert.InRange(pulse.Sample(5d / 31d), 0f, 0.01f);
        Assert.Equal(0f, pulse.Sample(25d / 31d));
    }

    [Fact]
    public void NonfiniteAndOutOfRangeInputsAreSafe()
    {
        var pulse = new AudioPulseBands();
        var bands = new float[AudioSpectrumAnalyzer.BandCount];

        bands[0] = float.NaN;
        bands[1] = float.PositiveInfinity;
        bands[2] = -4f;
        bands[3] = 3f;
        pulse.Update(bands);

        Assert.Equal(0f, pulse.Sample(0d));
        Assert.Equal(0f, pulse.Sample(1d / 31d));
        Assert.Equal(0f, pulse.Sample(2d / 31d));
        Assert.InRange(pulse.Sample(3d / 31d), 0.95f, 1f);
        Assert.Throws<ArgumentException>(() => pulse.Update(new float[3]));
    }

    private static float[] FrequencyPeak(int band, float value)
    {
        var levels = new float[AudioSpectrumAnalyzer.BandCount];

        levels[band] = value;

        return levels;
    }
}
