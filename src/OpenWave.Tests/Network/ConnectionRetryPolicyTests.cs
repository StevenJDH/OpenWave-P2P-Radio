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

using OpenWave.Network.Peers;
using Xunit;

namespace OpenWave.Tests.Network;

public sealed class ConnectionRetryPolicyTests
{
    private static readonly DateTimeOffset Start = new(2026, 1, 1, 0, 0, 0, TimeSpan.Zero);

    [Fact]
    public void FirstThirtySecondsUseFastRecoveryThenBoundedBackoff()
    {
        var policy = new ConnectionRetryPolicy(() => 0.5);

        policy.BeginOutage(Start);

        var version = policy.CandidateVersion;

        for (var seconds = 0; seconds < 30; seconds += 2)
        {
            var now = Start.AddSeconds(seconds);

            Assert.Equal(TimeSpan.FromSeconds(2), policy.RecordFailure(now, version));
            Assert.False(policy.IsSlowRecovery(now));
            Assert.False(policy.IsDue(now.AddSeconds(1)));
            Assert.True(policy.IsDue(now.AddSeconds(2)));
        }

        Assert.True(policy.IsSlowRecovery(Start.AddSeconds(30)));
        Assert.Equal(TimeSpan.FromSeconds(4), policy.RecordFailure(Start.AddSeconds(30), version));
        Assert.Equal(TimeSpan.FromSeconds(8), policy.RecordFailure(Start.AddSeconds(34), version));
        Assert.Equal(TimeSpan.FromSeconds(16), policy.RecordFailure(Start.AddSeconds(42), version));
        Assert.Equal(TimeSpan.FromSeconds(30), policy.RecordFailure(Start.AddSeconds(58), version));
        Assert.Equal(TimeSpan.FromSeconds(30), policy.RecordFailure(Start.AddSeconds(88), version));
    }

    [Fact]
    public void JitterNeverExceedsThirtySecondCeiling()
    {
        var shortest = new ConnectionRetryPolicy(() => 0);
        var longest = new ConnectionRetryPolicy(() => 1);

        shortest.BeginOutage(Start);
        longest.BeginOutage(Start);

        var late = Start.AddMinutes(1);

        Assert.Equal(TimeSpan.FromSeconds(3.6), shortest.RecordFailure(late, 0));
        Assert.Equal(TimeSpan.FromSeconds(4.4), longest.RecordFailure(late, 0));

        foreach (var seconds in new[] { 65, 75, 95, 125 })
        {
            var now = Start.AddSeconds(seconds);

            Assert.InRange(shortest.RecordFailure(now, 0), TimeSpan.Zero, TimeSpan.FromSeconds(30));
            Assert.InRange(longest.RecordFailure(now, 0), TimeSpan.Zero, TimeSpan.FromSeconds(30));
        }
    }

    [Fact]
    public void NewCandidateIsEligibleImmediatelyEvenWhenAddedDuringRound()
    {
        var policy = new ConnectionRetryPolicy(() => 0.5);

        policy.BeginOutage(Start);

        var version = policy.CandidateVersion;

        policy.RecordFailure(Start.AddMinutes(1), version);
        Assert.False(policy.IsDue(Start.AddMinutes(1).AddSeconds(1)));

        policy.NewCandidate();
        Assert.True(policy.IsDue(Start.AddMinutes(1).AddSeconds(1)));

        var nextVersion = policy.CandidateVersion;

        policy.NewCandidate(); // The second route arrived while this round was in progress.
        Assert.Equal(TimeSpan.Zero, policy.RecordFailure(Start.AddMinutes(1).AddSeconds(2), nextVersion));
        Assert.True(policy.IsDue(Start.AddMinutes(1).AddSeconds(2)));
    }

    [Fact]
    public void ReconnectionResetsSlowRecovery()
    {
        var policy = new ConnectionRetryPolicy(() => 0.5);

        policy.BeginOutage(Start);
        policy.RecordFailure(Start.AddMinutes(1), 0);
        Assert.True(policy.IsSlowRecovery(Start.AddMinutes(1)));

        policy.Connected();
        Assert.False(policy.IsSlowRecovery(Start.AddMinutes(2)));
        policy.BeginOutage(Start.AddMinutes(2));
        Assert.Equal(TimeSpan.FromSeconds(2), policy.RecordFailure(Start.AddMinutes(2), 0));
    }
}
