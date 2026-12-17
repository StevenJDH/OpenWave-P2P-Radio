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
using OpenWave.Audio.Capture;
using Xunit;

namespace OpenWave.Tests.Audio;

public sealed class AudioCaptureFormatSelectionTests
{
    [Fact]
    public void StereoFortyEightKhzDevicePrefersItsNativeFormat()
    {
        var formats = AudioCaptureFormatSelection.CreateCandidates(48_000, 2);

        Assert.Equal(new AudioCaptureFormat(48_000, 2), formats[0]);
        Assert.Equal(new AudioCaptureFormat(48_000, 1), formats[1]);
        Assert.Equal(formats.Count, formats.Distinct().Count());
    }

    [Fact]
    public void ManyCamFortyFourPointOneKhzIsTriedBeforeFortyEightKhz()
    {
        var formats = AudioCaptureFormatSelection.CreateCandidates(44_100, 2);

        Assert.Equal(new AudioCaptureFormat(44_100, 2), formats[0]);
        Assert.Equal(new AudioCaptureFormat(44_100, 1), formats[1]);
        Assert.Contains(new AudioCaptureFormat(48_000, 2), formats);
    }

    [Fact]
    public void MonoOnlyDeviceNeverAttemptsStereo()
    {
        var formats = AudioCaptureFormatSelection.CreateCandidates(44_100, 1);

        Assert.All(formats, format => Assert.Equal(1, format.Channels));
    }

    [Fact]
    public void UnknownDevicePreservesOldFortyEightKhzMonoFirstAttempt()
    {
        var formats = AudioCaptureFormatSelection.CreateCandidates(0, 0);

        Assert.Equal(new AudioCaptureFormat(48_000, 1), formats[0]);
    }

    [Fact]
    public void OnlyUnsupportedFormatErrorsPermitRetry()
    {
        Assert.True(AudioCaptureFormatSelection.IsUnsupportedFormatError(
            new InvalidOperationException("Open failed: stream configuration not supported by device (code 3)")));
        Assert.False(AudioCaptureFormatSelection.IsUnsupportedFormatError(
            new InvalidOperationException("Device disconnected")));
    }

    [Fact]
    public void FortyFourPointOneKhzCanBeResampledToExistingOpusFrames()
    {
        var bridge = new ClockedCaptureBuffer(44_100);

        bridge.Push(new float[44_100 / 5]);
        Assert.True(bridge.ReadFrame(new short[AudioEngine.FrameSamples]));
    }

    [Fact]
    public void MeterAcceptsInterleavedStereoAtHighSampleRates()
    {
        var meter = new CaptureRateMeter();

        Assert.Equal(384_000d, meter.Observe(384_000 * 3, TimeSpan.FromSeconds(3)));
    }
}
