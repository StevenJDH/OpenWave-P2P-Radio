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


// Ignore Spelling: Underflows

using OpenWave.Audio;
using OpenWave.Audio.Capture;
using Xunit;

namespace OpenWave.Tests.Audio;

public sealed class CaptureLayoutTests
{
    [Fact]
    public void PhysicalStereoDoesNotImplyStereoReceiveBuffer()
    {
        // Windows offers 2 physical inputs, but OwnAudio was requested in mono.
        // 48,000 returned float samples/sec is mono at 48 kHz, not 24-kHz stereo.
        var layout = new CaptureChannelLayout(1, 2, 48_000);

        Assert.False(layout.Observe(47_830));
        Assert.Equal(1, layout.BufferChannels);

        float[] input = [0.1f, 0.2f, 0.3f];

        Assert.Equal(input, MonoCaptureAdapter.Extract(input, layout.BufferChannels));
    }

    [Fact]
    public void TrulyInterleavedStereoCanBeDetectedFromSampleThroughput()
    {
        var layout = new CaptureChannelLayout(1, 2, 48_000);

        Assert.True(layout.Observe(96_000));
        Assert.Equal(2, layout.BufferChannels);

        float[] interleaved = [0.1f, 0.8f, 0.2f, 0.7f, 0.3f, 0.9f];

        Assert.Equal(new float[] { 0.8f, 0.7f, 0.9f },
            MonoCaptureAdapter.Extract(interleaved, layout.BufferChannels));
    }

    [Fact]
    public void MonoFortyFourPointOneKilohertzDoesNotBecomeStereo()
    {
        var layout = new CaptureChannelLayout(1, 2, 48_000);

        Assert.False(layout.Observe(44_100));
        Assert.Equal(1, layout.BufferChannels);
    }

    [Fact]
    public void UnderflowsCountMissedAudioBlocksRatherThanIndividualSamples()
    {
        var buffer = new ClockedCaptureBuffer();
        var frame = new short[AudioEngine.FrameSamples];

        Assert.False(buffer.ReadFrame(frame));
        Assert.Equal(0, buffer.UnderrunFrames);

        buffer.Push(new float[AudioEngine.FrameSamples * 4]);

        for (var index = 0; index < 4; index++)
        {
            Assert.True(buffer.ReadFrame(frame));
        }

        Assert.False(buffer.ReadFrame(frame));
        Assert.Equal(1, buffer.UnderrunFrames);
        Assert.All(frame, sample => Assert.Equal((short)0, sample));
    }

    [Fact]
    public void SourceRateChangeIsNotSilentlyAppliedFromPhysicalChannelCount()
    {
        var layout = new CaptureChannelLayout(1, 2, 48_000);

        Assert.False(layout.Observe(48_000));
        Assert.Equal(1, layout.BufferChannels);
        // An actual 24-kHz mono stream also remains mono and can be resampled.
        Assert.False(layout.Observe(24_000));
        Assert.Equal(1, layout.BufferChannels);
    }
}
