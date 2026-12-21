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


// Ignore Spelling: Playout

using Xunit;
using OpenWave.Audio.Playback;

namespace OpenWave.Tests.Audio;

public sealed class PlayoutCountersTests
{
    [Fact]
    public void NormalFramesAndConcealmentAreReportedSeparately()
    {
        var counters = new PlayoutCounters();

        counters.Record(PlayoutKind.Frame);
        counters.Record(PlayoutKind.Frame);
        counters.Record(PlayoutKind.Conceal);
        counters.Record(PlayoutKind.Buffering);

        var snapshot = counters.Snapshot();

        Assert.Equal(2, snapshot.PlayedFrames);
        Assert.Equal(1, snapshot.ConcealedFrames);
        Assert.Equal(3, snapshot.TotalFrames);
    }

    [Fact]
    public void ResetStartsNewSessionAtZero()
    {
        var counters = new PlayoutCounters();

        counters.Record(PlayoutKind.Conceal);
        counters.Reset();

        Assert.Equal(new PlayoutCounts(0, 0), counters.Snapshot());
    }

    [Fact]
    public void ConcurrentReportsAreCountedWithoutLostIncrements()
    {
        var counters = new PlayoutCounters();

        Parallel.For(0, 500, _ => counters.Record(PlayoutKind.Frame));
        Parallel.For(0, 100, _ => counters.Record(PlayoutKind.Conceal));

        Assert.Equal(new PlayoutCounts(500, 100), counters.Snapshot());
    }
}
