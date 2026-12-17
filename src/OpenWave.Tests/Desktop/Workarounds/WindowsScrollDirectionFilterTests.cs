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

using OpenWave.Desktop.Workarounds;
using Xunit;
using Decision = OpenWave.Desktop.Workarounds.WindowsScrollDirectionFilter.Decision;

namespace OpenWave.Tests.Desktop.Workarounds;

public sealed class WindowsScrollDirectionFilterTests
{
    [Theory]
    [InlineData(-1)]
    [InlineData(1)]
    public void IsolatedBoundaryReversalIsDiscarded(int direction)
    {
        var filter = EstablishBurst(direction);

        Assert.Equal(Decision.Defer, Observe(filter, -direction, false, direction, 30));
        Assert.Equal(Decision.DiscardPending, Observe(filter, direction, true, direction, 40));
        Assert.Equal(Decision.Pass, Observe(filter, direction, true, direction, 45));
    }

    [Theory]
    [InlineData(-1)]
    [InlineData(1)]
    public void SustainedReversalReplaysFirstEvent(int direction)
    {
        var filter = EstablishBurst(direction);

        Assert.Equal(Decision.Defer, Observe(filter, -direction, true, direction, 30));
        Assert.Equal(Decision.ReplayPending, Observe(filter, -direction, true, direction, 40));
        Assert.Equal(Decision.Pass, Observe(filter, -direction, true, -direction, 45));
    }

    [Theory]
    [InlineData(-1)]
    [InlineData(1)]
    public void TwoFractionalSamplesCanEstablishBurstAfterPause(int direction)
    {
        var filter = EstablishBurst(direction);

        Assert.Equal(Decision.Pass, Observe(filter, direction, true, direction, 120));
        Assert.Equal(Decision.Pass, Observe(filter, direction, true, direction, 134));
        Assert.Equal(Decision.Defer, Observe(filter, -direction, true, direction, 152));
        Assert.Equal(Decision.DiscardPending, Observe(filter, direction, true, direction, 164));
    }

    [Fact]
    public void TwoSamplesWithOnlyOneFractionalDeltaDoNotDefer()
    {
        var filter = new WindowsScrollDirectionFilter();

        Assert.Equal(Decision.Pass, Observe(filter, -1, false, -1, 0));
        Assert.Equal(Decision.Pass, Observe(filter, -1, true, -1, 10));
        Assert.Equal(Decision.Pass, Observe(filter, 1, true, -1, 20));
    }

    [Fact]
    public void ConventionalMouseBurstDoesNotDefer()
    {
        var filter = EstablishBurst(-1, fractional: false);

        Assert.Equal(Decision.Pass, Observe(filter, 1, false, -1, 30));
    }

    [Fact]
    public void ReversalAwayFromBoundaryDoesNotDefer()
    {
        var filter = EstablishBurst(-1);

        Assert.Equal(Decision.Pass, filter.Observe(1, true, false, false, 30));
    }

    [Fact]
    public void ReversalAfterPauseDoesNotDefer()
    {
        var filter = EstablishBurst(-1);

        Assert.Equal(Decision.Pass, Observe(filter, 1, true, -1, 100));
    }

    [Fact]
    public void SeparateBurstsDoNotAccumulateEvidence()
    {
        var filter = EstablishBurst(-1);

        Assert.Equal(Decision.Pass, Observe(filter, -1, true, -1, 100));
        Assert.Equal(Decision.Pass, Observe(filter, 1, true, -1, 110));
    }

    [Fact]
    public void LateContinuationReplaysPendingEvent()
    {
        var filter = EstablishBurst(-1);

        Assert.Equal(Decision.Defer, Observe(filter, 1, true, -1, 30));
        Assert.Equal(Decision.ReplayPending, Observe(filter, -1, true, -1, 81));
    }

    [Fact]
    public void ResetDiscardsPendingDecisionAndBurstHistory()
    {
        var filter = EstablishBurst(-1);

        Assert.Equal(Decision.Defer, Observe(filter, 1, true, -1, 30));
        filter.Reset();
        Assert.Equal(Decision.Pass, Observe(filter, 1, true, -1, 40));
    }

    private static WindowsScrollDirectionFilter EstablishBurst(int direction, bool fractional = true)
    {
        var filter = new WindowsScrollDirectionFilter();

        for (var time = 0; time <= 20; time += 10)
        {
            Assert.Equal(Decision.Pass, Observe(filter, direction, fractional, direction, time));
        }

        return filter;
    }

    private static Decision Observe(WindowsScrollDirectionFilter filter, int direction,
        bool fractional, int boundary, long time)
        => filter.Observe(direction, fractional, boundary > 0, boundary < 0, time);
}
