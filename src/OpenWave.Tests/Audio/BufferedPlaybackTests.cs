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
using OpenWave.Media;
using OpenWave.Protocol.Wire;
using Xunit;

namespace OpenWave.Tests.Audio;

public sealed class BufferedPlaybackTests
{
    [Fact]
    public async Task StandbyAlsoSilencesConcealedFramesUntilNormalAudioResumes()
    {
        await using var engine = new AudioEngine();
        using var encoder = new OpusFrameEncoder();
        using var stop = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
        var buffer = new AdaptiveJitterBuffer(3);
        var tone = new short[AudioEngine.FrameSamples];
        var frames = new List<(short[] Samples, AudioFrame? Source)>();
        var submitted = new List<PlayoutKind>();

        for (var i = 0; i < tone.Length; i++)
        {
            tone[i] = (short)(12000 * Math.Sin(2 * Math.PI * 440 * i / AudioEngine.SampleRate));
        }

        // Even a non-silent payload must be muted while the station signals standby.
        var station = Guid.NewGuid();

        buffer.Push(new AudioFrame(station, 1, 960, true, encoder.Encode(tone)));
        buffer.Push(new AudioFrame(station, 2, 1920, true, encoder.Encode(tone), IsStandby: true));
        buffer.Push(new AudioFrame(station, 4, 3840, true, encoder.Encode(tone)));

        stop.CancelAfter(TimeSpan.FromSeconds(5));
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            engine.PlayBufferedAsync(buffer, (samples, source) =>
            {
                frames.Add((samples, source));

                if (frames.Count == 4)
                {
                    stop.Cancel();
                }
            }, stop.Token, submitted.Add));

        Assert.Equal(new uint?[] { 1, 2, 2, 4 }, frames.Select(frame => frame.Source?.Sequence));
        Assert.Contains(frames[0].Samples, value => value != 0);
        Assert.All(frames[1].Samples, value => Assert.Equal((short)0, value));
        Assert.All(frames[2].Samples, value => Assert.Equal((short)0, value));
        Assert.Contains(frames[3].Samples, value => value != 0);
        Assert.Equal(1, buffer.MissingFrames);
        Assert.Empty(submitted);
        Assert.False(engine.PlaybackAvailable);
    }
}
