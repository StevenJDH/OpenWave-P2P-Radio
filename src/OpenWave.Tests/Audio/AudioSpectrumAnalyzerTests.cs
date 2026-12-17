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

using OpenWave.Audio.Visualization;
using Xunit;

namespace OpenWave.Tests.Audio;

public sealed class AudioSpectrumAnalyzerTests
{
    [Fact]
    public void EmptyAndSilentAudioHaveNoVisibleLevels()
    {
        var analyzer = new AudioSpectrumAnalyzer();

        Assert.All(analyzer.GetLevels(), level => Assert.Equal(0f, level));

        analyzer.AppendSamples(new short[4096]);
        Assert.All(analyzer.GetLevels(), level => Assert.Equal(0f, level));
    }

    [Fact]
    public void SpectrumHasTheExpectedBandCountAndBoundedLevels()
    {
        var analyzer = new AudioSpectrumAnalyzer();

        analyzer.AppendSamples(CreateTone(1000));

        var levels = analyzer.GetLevels();

        Assert.Equal(AudioSpectrumAnalyzer.BandCount, levels.Length);
        Assert.All(levels, level => Assert.InRange(level, 0f, 1f));
        Assert.True(levels.Max() > 0.5f);
    }

    [Fact]
    public void HigherPitchProducesHigherDominantBand()
    {
        var analyzer = new AudioSpectrumAnalyzer();

        analyzer.AppendSamples(CreateTone(180));

        var lowBand = DominantBand(analyzer.GetLevels());

        analyzer.Reset();
        analyzer.AppendSamples(CreateTone(6000));

        var highBand = DominantBand(analyzer.GetLevels());

        Assert.True(lowBand < highBand);
    }

    [Fact]
    public void ResetClearsPreviousSignalAndAllowsNewPlayback()
    {
        var analyzer = new AudioSpectrumAnalyzer();

        analyzer.AppendSamples(CreateTone(1000));
        Assert.True(analyzer.GetLevels().Max() > 0);

        analyzer.Reset();
        Assert.All(analyzer.GetLevels(), level => Assert.Equal(0f, level));

        analyzer.AppendSamples(CreateTone(1000));
        Assert.True(analyzer.GetLevels().Max() > 0);
    }

    [Fact]
    public void WaveformEnvelopeIsSilentBeforeAndAfterReset()
    {
        var analyzer = new AudioSpectrumAnalyzer();

        Assert.All(analyzer.GetWaveformEnvelope(), value => Assert.Equal(0f, value));
        analyzer.AppendSamples(new short[4096]);
        Assert.All(analyzer.GetWaveformEnvelope(), value => Assert.Equal(0f, value));

        analyzer.AppendSamples(CreateTone(440));
        Assert.True(analyzer.GetWaveformEnvelope().Max() > 0.1f);
        analyzer.Reset();
        Assert.All(analyzer.GetWaveformEnvelope(), value => Assert.Equal(0f, value));
    }

    [Fact]
    public void WaveformEnvelopeIsBoundedAndRespondsToAudioAmplitude()
    {
        var analyzer = new AudioSpectrumAnalyzer();

        analyzer.AppendSamples(CreateTone(440, 0.1d));

        var quiet = analyzer.GetWaveformEnvelope();

        analyzer.Reset();
        analyzer.AppendSamples(CreateTone(440, 0.8d));

        var loud = analyzer.GetWaveformEnvelope();

        Assert.Equal(AudioSpectrumAnalyzer.WaveformPointCount, quiet.Length);
        Assert.All(loud, value => Assert.InRange(value, 0f, 1f));
        Assert.True(loud.Average() > quiet.Average());
    }

    private static int DominantBand(float[] levels)
        => Array.IndexOf(levels, levels.Max());

    private static short[] CreateTone(double frequency, double amplitude = 0.4d)
    {
        var samples = new short[4096];

        for (var index = 0; index < samples.Length; index++)
        {
            samples[index] = (short)(short.MaxValue * amplitude *
                Math.Sin(2d * Math.PI * frequency * index / AudioSpectrumAnalyzer.SampleRate));
        }

        return samples;
    }
}
