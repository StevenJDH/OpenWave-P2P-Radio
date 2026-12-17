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

using OpenWave.Audio;
using OpenWave.Audio.Playback;
using Xunit;

namespace OpenWave.Tests.Audio;

public sealed class AudioOutputTests
{
    [Fact]
    public void MonoFramesRemainTwentyMillisecondsOnStereoOutput()
    {
        var pcm = new short[AudioEngine.FrameSamples];

        pcm[0] = short.MaxValue;

        var output = PcmInterleaver.ToInterleavedFloat(pcm, 2);

        Assert.Equal(AudioEngine.FrameSamples * 2, output.Length);
        Assert.Equal(output[0], output[1]);
        Assert.Equal(AudioEngine.FrameSamples, output.Length / 2);
    }

    [Fact]
    public void MonoOutputDoesNotDuplicateFrames()
    {
        short[] pcm = [short.MinValue, 0, short.MaxValue];
        var output = PcmInterleaver.ToInterleavedFloat(pcm, 1);

        Assert.Equal(3, output.Length);
        Assert.Equal(-1f, output[0]);
        Assert.Equal(0f, output[1]);
        Assert.InRange(output[2], 0.99f, 1f);
    }

    [Fact]
    public void OutputChannelsMustBePositive()
    {
        Assert.Throws<ArgumentOutOfRangeException>(
            () => PcmInterleaver.ToInterleavedFloat([0], 0));
    }
}
