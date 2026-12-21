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


// Ignore Spelling: Prebuffers

using Xunit;
using OpenWave.Audio.Playback;
using OpenWave.Protocol.Wire;

namespace OpenWave.Tests.Audio;

public sealed class JitterTests
{
    [Fact]
    public void PrebuffersAndReordersFrames()
    {
        var buffer = new AdaptiveJitterBuffer(3);

        Assert.Equal(PlayoutKind.Buffering, buffer.Take().Kind);
        buffer.Push(Frame(10));
        buffer.Push(Frame(12));
        buffer.Push(Frame(11));
        Assert.Equal(10u, buffer.Take().Frame.Sequence);
        Assert.Equal(11u, buffer.Take().Frame.Sequence);
        Assert.Equal(12u, buffer.Take().Frame.Sequence);
    }

    [Fact]
    public void ReportsMissingFramesForOpusConcealment()
    {
        var buffer = new AdaptiveJitterBuffer(3);

        buffer.Push(Frame(1));
        buffer.Push(Frame(2));
        buffer.Push(Frame(4));
        buffer.Take();
        buffer.Take();
        Assert.Equal(PlayoutKind.Conceal, buffer.Take().Kind);
        Assert.Equal(1, buffer.MissingFrames);
        Assert.True(buffer.TargetFrames > 3);
    }

    [Fact]
    public void DropsStaleAndDuplicateFrames()
    {
        var buffer = new AdaptiveJitterBuffer(3);

        buffer.Push(Frame(1));
        buffer.Push(Frame(1));
        buffer.Push(Frame(2));
        buffer.Push(Frame(3));
        buffer.Take();
        buffer.Push(Frame(0));
        Assert.Equal(2, buffer.DroppedFrames);
    }

    [Fact]
    public void RecoversAfterExtendedStarvation()
    {
        var buffer = new AdaptiveJitterBuffer(3);

        buffer.Push(Frame(10));
        buffer.Push(Frame(11));
        buffer.Push(Frame(12));

        for (var index = 0; index < 15; index++)
        {
            buffer.Take();
        }

        Assert.Equal(PlayoutKind.Buffering, buffer.Take().Kind);

        for (uint sequence = 100; sequence < 112; sequence++)
        {
            buffer.Push(Frame(sequence));
        }

        Assert.Equal(PlayoutKind.Frame, buffer.Take().Kind);
    }

    private static AudioFrame Frame(uint sequence)
        => new(Guid.Empty, sequence, unchecked(sequence * 960), false, [1, 2, 3]);
}
