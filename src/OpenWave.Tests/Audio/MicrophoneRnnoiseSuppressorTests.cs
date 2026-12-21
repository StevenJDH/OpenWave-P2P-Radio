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


// Ignore Spelling: Rnnoise

using OpenWave.Audio;
using OpenWave.Audio.Microphone;
using Xunit;

namespace OpenWave.Tests.Audio;

public sealed class MicrophoneRnnoiseSuppressorTests
{
    [Fact]
    public void ZeroStrengthIsBitForBitTransparentWithoutLoadingNativeLibrary()
    {
        using var suppressor = new MicrophoneRnnoiseSuppressor();
        var audio = new short[AudioEngine.FrameSamples];

        audio[0] = short.MinValue;
        audio[1] = short.MaxValue;
        audio[2] = 42;

        var original = audio.ToArray();

        Assert.True(suppressor.TryProcess(audio, 0));
        Assert.Equal(original, audio);
    }

    [Fact]
    public void ResetAllowsAnotherSessionAndUnavailableSuppressionPreservesTheOriginalFrame()
    {
        using var suppressor = new MicrophoneRnnoiseSuppressor();
        var original = Enumerable.Range(0, AudioEngine.FrameSamples).Select(i => (short)(i - 480)).ToArray();
        var frame = original.ToArray();

        var available = suppressor.TryProcess(frame, MicrophoneRnnoiseSuppressor.DefaultStrengthPercent);

        if (available)
        {
            Assert.Null(suppressor.Error);
        }
        else
        {
            Assert.False(string.IsNullOrWhiteSpace(suppressor.Error));
            Assert.Equal(original, frame);
            Assert.False(suppressor.TryProcess(frame, 100));
            Assert.Equal(original, frame);
        }

        suppressor.Reset();
        Assert.Null(suppressor.Error);
        var next = original.ToArray();

        Assert.Equal(available, suppressor.TryProcess(next, MicrophoneRnnoiseSuppressor.DefaultStrengthPercent));
        Assert.Equal(frame, next);
    }

    [Fact]
    public void WetDryMixSupportsBothExtremesAndIntermediateStrength()
    {
        Assert.Equal((short)1200, MicrophoneRnnoiseSuppressor.MixSample(1200, -1200f, 0));
        Assert.Equal((short)0, MicrophoneRnnoiseSuppressor.MixSample(1200, -1200f, 50));
        Assert.Equal((short)-1200, MicrophoneRnnoiseSuppressor.MixSample(1200, -1200f, 100));
        Assert.Equal((short)1200, MicrophoneRnnoiseSuppressor.MixSample(1200, -1200f, -5));
    }

    [Fact]
    public void WetDryMixClampsInvalidAndOutOfRangeSamples()
    {
        Assert.Equal(short.MaxValue, MicrophoneRnnoiseSuppressor.MixSample(0, 100_000f, 100));
        Assert.Equal(short.MinValue, MicrophoneRnnoiseSuppressor.MixSample(0, -100_000f, 100));
        Assert.Equal((short)1234, MicrophoneRnnoiseSuppressor.MixSample(1234, float.NaN, 80));
        Assert.Equal((short)1234, MicrophoneRnnoiseSuppressor.MixSample(1234, float.PositiveInfinity, 80));
    }

    [Fact]
    public void RejectsFramesOtherThanTwentyMilliseconds()
    {
        using var suppressor = new MicrophoneRnnoiseSuppressor();

        Assert.Throws<ArgumentException>(() => suppressor.TryProcess(new short[480], 0));
    }
}
