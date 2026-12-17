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

using OpenWave.Desktop.Playback;
using Xunit;

namespace OpenWave.Tests.Desktop;

public sealed class PlaybackHealthTests
{
    private static readonly long Now = DateTime.UtcNow.Ticks;

    [Fact]
    public void DisconnectedOverridesAllAudioMetrics()
        => Assert.Equal(PlaybackHealth.Disconnected,
            PlaybackHealthEvaluator.Evaluate(false, 100, Now, Now, Now));

    [Fact]
    public void ConnectedWithoutVerifiedPacketsWaitsForFirstFrame()
        => Assert.Equal(PlaybackHealth.WaitingForFirstFrame,
            PlaybackHealthEvaluator.Evaluate(true, 0, 0, 0, Now));

    [Fact]
    public void RecentVerifiedPacketsBeforePlayoutAreBuffering()
        => Assert.Equal(PlaybackHealth.Buffering,
            PlaybackHealthEvaluator.Evaluate(true, 100, Now, 0, Now));

    [Fact]
    public void RecentVerifiedPacketsAndPlayoutArePlaying()
        => Assert.Equal(PlaybackHealth.Playing,
            PlaybackHealthEvaluator.Evaluate(true, 100, Now, Now, Now));

    [Fact]
    public void StalledAudioIsNotDisplayedAsPlaying()
        => Assert.Equal(PlaybackHealth.Stalled,
            PlaybackHealthEvaluator.Evaluate(true, 100, Now - TimeSpan.FromSeconds(5).Ticks, Now, Now));
}
