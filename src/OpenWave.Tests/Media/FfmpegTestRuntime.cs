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

using System.ComponentModel;
using OpenWave.Media.Files;
using OpenWave.Recording;
using Xunit;

namespace OpenWave.Tests.Media;

internal static class FfmpegTestRuntime
{
    internal static async Task<string> CreateTrackAsync(string root)
    {
        var ct = TestContext.Current.CancellationToken;

        await RequireFfmpegAsync(ct);
        string path = Path.Combine(root, "Artist - Opening.wav");
        var info = new RecordingInfo(Guid.NewGuid(), "Test", DateTimeOffset.UtcNow, RecordingSource.Caster, false);
        await using var recorder = AudioRecorder.Start(path, info);
        var tone = Tone();

        for (var i = 0; i < 24; i++)
        {
            Assert.True(recorder.TryAppend(tone));
        }

        await recorder.StopAsync(ct);

        return path;
    }

    internal static async Task RequireFfmpegAsync(CancellationToken ct)
    {
        try
        {
            await AudioFileReader.EnsureAvailableAsync(ct);
        }
        catch (Win32Exception error) when ((error.NativeErrorCode is 2 or 3) &&
            Environment.GetEnvironmentVariable("OPENWAVE_TEST_REQUIRE_FFMPEG") != "1")
        {
            Assert.Skip("FFmpeg is unavailable on this machine.");
        }
    }

    internal static short[] Tone()
    {
        var samples = new short[960];

        for (var i = 0; i < samples.Length; i++)
        {
            samples[i] = (short)(12000 * Math.Sin(2 * Math.PI * 500 * i / 48000));
        }

        return samples;
    }
}
