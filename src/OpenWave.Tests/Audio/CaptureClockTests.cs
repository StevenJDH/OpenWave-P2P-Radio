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
using OpenWave.Audio.Capture;
using OpenWave.Audio.Microphone;

namespace OpenWave.Tests.Audio;

public sealed class CaptureClockTests
{
    [Theory]
    [InlineData(24_000)]
    [InlineData(44_100)]
    [InlineData(48_000)]
    [InlineData(96_000)]
    public void ResamplingPreservesOneSecondAndOneKilohertz(int sourceRate)
    {
        var samples = new float[sourceRate];

        for (var i = 0; i < sourceRate; i++)
        {
            samples[i] = 0.3f * MathF.Sin(2f * MathF.PI * 1_000 * i / sourceRate);
        }

        var buffer = new ClockedCaptureBuffer(sourceRate);

        buffer.Push(samples);

        var result = new short[48_000];

        for (var frame = 0; frame < 50; frame++)
        {
            Assert.True(buffer.ReadFrame(result.AsSpan(frame * 960, 960)));
        }

        var crossings = 0;

        for (var index = 1; index < result.Length; index++)
        {
            if (result[index - 1] <= 0 && result[index] > 0)
            {
                crossings++;
            }
        }

        Assert.InRange(crossings, 998, 1002);
    }

    [Fact]
    public void QuieterMicSignalIsRaisedWithoutDigitalClipping()
    {
        var leveler = new MicrophoneLeveler();

        short[] input = [];

        for (var i = 0; i < 50; i++)
        {
            input = Enumerable.Repeat((short)1_200, 960).ToArray();
            leveler.Process(input);
        }

        Assert.InRange(leveler.Gain, 1.5f, 6f);
        Assert.All(input, sample => Assert.InRange(sample, short.MinValue, short.MaxValue));
    }

    [Fact]
    public void RateMeterReportsDeviceFramesPerSecond()
    {
        var meter = new CaptureRateMeter();

        Assert.Null(meter.Observe(24_000, TimeSpan.FromSeconds(1)));
        Assert.Null(meter.Observe(24_000, TimeSpan.FromSeconds(1)));
        Assert.Equal(24_000d, meter.Observe(24_000, TimeSpan.FromSeconds(1)).GetValueOrDefault());
    }
}
