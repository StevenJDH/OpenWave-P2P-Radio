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

using OpenWave.Network.Directory;
using Xunit;

namespace OpenWave.Tests.Network;

public sealed class DirectoryCandidateRefreshPolicyTests
{
    private static TimeSpan At(double seconds) => TimeSpan.FromSeconds(seconds);

    [Fact]
    public void StartupQueriesOnceThenUsesHealthyCadence()
    {
        var policy = new DirectoryCandidateRefreshPolicy(() => 0.5);

        Assert.True(policy.IsDue(At(0), false));
        Assert.Equal(At(12), policy.RecordResult(At(1), false, true));
        Assert.False(policy.IsDue(At(2), false));
        Assert.False(policy.IsDue(At(3), true));
        Assert.False(policy.IsDue(At(62), true));
        Assert.True(policy.IsDue(At(63), true));
        Assert.Equal(At(60), policy.RecordResult(At(65), true, true));
        Assert.False(policy.IsDue(At(124), true));
        Assert.True(policy.IsDue(At(125), true));
    }

    [Fact]
    public void LossQueriesImmediatelyAndRecoveryReturnsToSlowCadence()
    {
        var policy = new DirectoryCandidateRefreshPolicy(() => 0.5);

        Assert.True(policy.IsDue(At(0), true));
        policy.RecordResult(At(0), true, true);
        Assert.True(policy.IsDue(At(10), false));
        Assert.Equal(At(12), policy.RecordResult(At(11), false, true));
        Assert.False(policy.IsDue(At(22), false));
        Assert.True(policy.IsDue(At(23), false));
        policy.RecordResult(At(24), false, true);
        Assert.False(policy.IsDue(At(25), true));
        Assert.False(policy.IsDue(At(84), true));
        Assert.True(policy.IsDue(At(85), true));
    }

    [Fact]
    public void DirectoryOutageBackoffSurvivesHealthChangesAndResetsAfterSuccess()
    {
        var policy = new DirectoryCandidateRefreshPolicy(() => 0.5);

        Assert.True(policy.IsDue(At(0), true));
        Assert.Equal(At(12), policy.RecordResult(At(1), true, false));
        Assert.False(policy.IsDue(At(2), false));
        Assert.False(policy.IsDue(At(3), true));
        Assert.False(policy.IsDue(At(12), false));
        Assert.True(policy.IsDue(At(13), false));
        Assert.Equal(At(24), policy.RecordResult(At(13), false, false));
        Assert.False(policy.IsDue(At(36), true));
        Assert.True(policy.IsDue(At(37), true));
        Assert.Equal(At(48), policy.RecordResult(At(37), true, false));
        Assert.Equal(At(96), policy.RecordResult(At(85), true, false));
        Assert.InRange(policy.RecordResult(At(181), true, false), At(108), At(120));
        Assert.Equal(At(60), policy.RecordResult(At(301), true, true));
        Assert.Equal(At(12), policy.RecordResult(At(361), true, false));
    }

    [Theory]
    [InlineData(0, 54, 10.8, 108)]
    [InlineData(1, 66, 13.2, 120)]
    public void JitterSpreadsNormalAndCappedBackoffQueries(double sample, double healthy,
        double searching, double capped)
    {
        var policy = new DirectoryCandidateRefreshPolicy(() => sample);

        Assert.Equal(healthy, policy.RecordResult(At(0), true, true).TotalSeconds, 6);
        Assert.Equal(searching, policy.RecordResult(At(0), false, true).TotalSeconds, 6);

        for (var index = 0; index < 10; index++)
        {
            var delay = policy.RecordResult(At(index * 120), false, false);

            Assert.InRange(delay, At(10.8), At(120));

            if (index >= 4)
            {
                Assert.Equal(capped, delay.TotalSeconds, 6);
            }
        }
    }
}
