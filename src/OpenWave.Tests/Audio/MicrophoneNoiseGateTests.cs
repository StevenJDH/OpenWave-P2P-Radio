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


// Ignore Spelling: Pcm

using OpenWave.Audio;
using OpenWave.Audio.Microphone;
using Xunit;

namespace OpenWave.Tests.Audio;

public sealed class MicrophoneNoiseGateTests
{
    private const int FrameSamples = AudioEngine.FrameSamples;

    [Fact]
    public void DisabledGateDoesNotChangeAudioSamples()
    {
        var gate = new MicrophoneNoiseGate();
        var data = Enumerable.Range(0, FrameSamples)
            .Select(i => (short)(i % 2 == 0 ? 10_000 : -13_000)).ToArray();
        var original = (short[])data.Clone();

        Assert.False(gate.Process(data, false, -40));
        Assert.Equal(original, data);
    }

    [Fact]
    public void DetectorReportsSmoothedPostGainRmsWithoutChangingGateBehavior()
    {
        var gate = new MicrophoneNoiseGate();

        Assert.Equal(double.NegativeInfinity, gate.DetectorRmsDb);

        Assert.True(gate.Process(Frame(10_000), true, -40));
        Assert.InRange(gate.DetectorRmsDb, -15d, -10d);

        for (var n = 0; n < 7; n++)
        {
            Assert.True(gate.Process(Frame(10_000), true, -40));
        }

        Assert.InRange(gate.DetectorRmsDb, -10.5d, -10.2d);

        Assert.False(gate.Process(Frame(10_000), false, -40));
        Assert.Equal(double.NegativeInfinity, gate.DetectorRmsDb);
    }

    [Theory]
    [InlineData(328, -40d)]
    [InlineData(104, -50d)]
    [InlineData(33, -60d)]
    [InlineData(10, -70d)]
    [InlineData(1, -90d)]
    public void DetectorReportsSteadyQuietPcmBelowTheMeterRange(int sample, double expectedDb)
    {
        var gate = new MicrophoneNoiseGate();

        for (var n = 0; n < 50; n++)
        {
            Assert.False(gate.Process(Frame((short)sample), true, -10));
        }

        // PCM16 quantization makes the nominal dBFS levels approximate.
        Assert.InRange(gate.DetectorRmsDb, expectedDb - 0.5d, expectedDb + 0.5d);
    }

    [Fact]
    public void DetectorReturnsToNegativeInfinityAfterSustainedDigitalSilence()
    {
        var gate = new MicrophoneNoiseGate();

        Assert.False(gate.Process(Frame(0), true, -40));
        Assert.Equal(double.NegativeInfinity, gate.DetectorRmsDb);
        Assert.True(gate.Process(Frame(10_000), true, -40));

        for (var n = 0; n < 30; n++)
        {
            gate.Process(Frame(0), true, -40);
        }

        Assert.False(gate.IsOpen);
        Assert.True(double.IsFinite(gate.DetectorRmsDb));
        Assert.True(gate.DetectorRmsDb < -60d);

        for (var n = 0; n < 70; n++)
        {
            Assert.False(gate.Process(Frame(0), true, -40));
        }

        Assert.Equal(double.NegativeInfinity, gate.DetectorRmsDb);

        Assert.True(gate.Process(Frame(10_000), true, -40));
        Assert.InRange(gate.DetectorRmsDb, -15d, -10d);
    }

    [Fact]
    public void DetectorDoesNotRoundNonzeroPcmBelowTheSilenceFloorToZero()
    {
        var gate = new MicrophoneNoiseGate();

        // One PCM16 least-significant bit in an otherwise silent 960-sample frame.
        for (var n = 0; n < 50; n++)
        {
            var data = Frame(0);

            data[0] = 1;
            Assert.False(gate.Process(data, true, -40));
        }

        Assert.True(double.IsFinite(gate.DetectorRmsDb));
        Assert.True(gate.DetectorRmsDb < -120d);

        var expectedDb = 20d * Math.Log10(1d / (32768d * Math.Sqrt(FrameSamples)));

        Assert.InRange(gate.DetectorRmsDb, expectedDb - 0.01d, expectedDb + 0.01d);
    }

    [Fact]
    public void LoudSpeechOpensAndTheAttackApproachesFullGain()
    {
        var gate = new MicrophoneNoiseGate();
        var first = Frame(10_000);

        Assert.True(gate.Process(first, true, -40));
        Assert.InRange(first[0], (short)0, (short)10_000);
        // A 10-ms exponential attack reaches roughly 86% after 20 ms, not
        // almost 100% immediately. Each subsequent 20-ms frame gets closer.
        Assert.InRange(first[^1], (short)8_500, (short)8_800);

        var previousLast = first[^1];

        for (var n = 0; n < 6; n++)
        {
            var data = Frame(10_000);

            Assert.True(gate.Process(data, true, -40));
            Assert.True(data[^1] >= previousLast);
            previousLast = data[^1];
        }

        Assert.InRange(previousLast, (short)9_990, (short)10_000);
    }

    [Fact]
    public void QuietNoiseIsReducedWithoutAHardCut()
    {
        var gate = new MicrophoneNoiseGate();
        var first = Frame(100);

        Assert.False(gate.Process(first, true, -40));

        for (var n = 0; n < 40; n++)
        {
            var data = Frame(100);

            Assert.False(gate.Process(data, true, -40));

            if (n == 39)
            {
                Assert.True(Math.Abs(data[^1]) <= 3);
            }
        }
    }

    [Fact]
    public void HoldKeepsGateOpenThenReleaseIsSmooth()
    {
        var gate = new MicrophoneNoiseGate();

        for (var n = 0; n < 10; n++)
        {
            gate.Process(Frame(15_000), true, -40);
        }

        Assert.True(gate.IsOpen);

        // After a short pause the detector and hold still keep the gate open.
        for (var n = 0; n < 5; n++)
        {
            gate.Process(Frame(0), true, -40);
        }

        Assert.True(gate.IsOpen);

        for (var n = 0; n < 25; n++)
        {
            gate.Process(Frame(0), true, -40);
        }

        Assert.False(gate.IsOpen);

        // On renewed low-level input, attenuation changes gradually across samples.
        var quiet = Frame(100);

        gate.Process(quiet, true, -40);
        Assert.True(quiet[0] >= quiet[^1]);
        Assert.True(quiet[0] < 100);
    }

    [Fact]
    public void HysteresisPreventsChatteringNearThreshold()
    {
        var gate = new MicrophoneNoiseGate();

        for (var n = 0; n < 10; n++)
        {
            gate.Process(Frame(700), true, -40);
        }

        Assert.True(gate.IsOpen);

        // -42 dBFS is below the -40 dBFS opening threshold but above
        // the -43 dBFS closing threshold, so the gate remains open.
        for (var n = 0; n < 15; n++)
        {
            gate.Process(Frame(260), true, -40);
        }

        Assert.True(gate.IsOpen);
    }

    [Fact]
    public void DisablingDuringReleaseRestoresUnmodifiedAudio()
    {
        var gate = new MicrophoneNoiseGate();

        for (var n = 0; n < 10; n++)
        {
            gate.Process(Frame(100), true, -40);
        }

        var data = Frame(321);

        Assert.False(gate.Process(data, false, -40));
        Assert.All(data, sample => Assert.Equal((short)321, sample));
    }

    [Fact]
    public void ThresholdIsClampedToUserRange()
    {
        var lowThresholdGate = new MicrophoneNoiseGate();
        var highThresholdGate = new MicrophoneNoiseGate();

        Assert.True(lowThresholdGate.Process(Frame(100), true, -1_000));
        Assert.False(highThresholdGate.Process(Frame(100), true, 1_000));
    }

    private static short[] Frame(short value) => Enumerable.Repeat(value, FrameSamples).ToArray();
}
