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

using System.Net;
using OpenWave.Network.Nodes;
using OpenWave.Network.Peers;
using Xunit;

namespace OpenWave.Tests.Network;

public sealed class UpstreamCandidateCacheTests
{
    private static IPEndPoint Peer(int port) => new(IPAddress.Loopback, port);

    [Fact]
    public void CapacityProtectsPrimaryParentAndHigherPriorityAlternatives()
    {
        var cache = new UpstreamCandidateCache();
        var primary = Peer(41000);
        var parent = Peer(41001);

        Assert.True(cache.Add(primary, priority: 0));
        Assert.True(cache.Add(parent));
        cache.SetParent(parent);

        for (var i = 0; i < RadioNodeLimits.MaximumUpstreamCandidates * 2; i++)
        {
            cache.Add(Peer(42000 + i));
        }

        Assert.Equal(RadioNodeLimits.MaximumUpstreamCandidates, cache.OrderedSnapshot().Length);
        Assert.True(cache.Contains(primary));
        Assert.True(cache.Contains(parent));
        Assert.True(cache.Add(Peer(41002), priority: 1, retain: true));
        Assert.Equal(RadioNodeLimits.MaximumUpstreamCandidates, cache.OrderedSnapshot().Length);
        Assert.True(cache.Contains(primary));
        Assert.True(cache.Contains(parent));
        Assert.True(cache.Contains(Peer(41002)));
        Assert.False(cache.Add(Peer(49999)));
    }

    [Fact]
    public void LearnedRoutesExpireUnlessObservedAgainAndRetainedRoutesSurvive()
    {
        var clock = new TestClock();
        var cache = new UpstreamCandidateCache(clock);
        var primary = Peer(41000);
        var saved = Peer(41001);
        var old = Peer(41002);
        var refreshed = Peer(41003);
        var parent = Peer(41004);

        cache.Add(primary, 0);
        cache.Add(saved, 1, retain: true);
        cache.Add(old, 2);
        cache.Add(refreshed);
        cache.Add(parent);
        cache.SetParent(parent);
        clock.Advance(TimeSpan.FromMinutes(4));
        Assert.False(cache.Add(refreshed)); // Not a new candidate or retry trigger.
        clock.Advance(TimeSpan.FromMinutes(2));
        cache.Sweep();
        Assert.False(cache.Contains(old));
        Assert.True(cache.Contains(primary));
        Assert.True(cache.Contains(saved));
        Assert.True(cache.Contains(refreshed));
        Assert.True(cache.Contains(parent));
        cache.SetParent(null);
        clock.Advance(RadioNodeLimits.LearnedCandidateLifetime);
        cache.Sweep();
        Assert.False(cache.Contains(parent));
        Assert.False(cache.Contains(refreshed));
        Assert.Equal(2, cache.OrderedSnapshot().Length);
    }

    [Fact]
    public void CooldownIsPartOfEntryAndDoesNotSurviveRemovalOrExpiry()
    {
        var clock = new TestClock();
        var cache = new UpstreamCandidateCache(clock);
        var primary = Peer(41000);
        var learned = Peer(41001);

        cache.Add(primary, 0);
        cache.Add(learned);
        cache.CoolDown(primary, TimeSpan.FromSeconds(15));
        Assert.Equal(learned, cache.OrderedSnapshot()[0]);
        clock.Advance(TimeSpan.FromSeconds(15));
        Assert.Equal(primary, cache.OrderedSnapshot()[0]);
        cache.CoolDown(learned, TimeSpan.FromHours(1));
        clock.Advance(RadioNodeLimits.LearnedCandidateLifetime);
        Assert.False(cache.Contains(learned));
        Assert.True(cache.Add(learned));
        cache.CoolDown(primary, TimeSpan.FromSeconds(15));
        Assert.Equal(learned, cache.OrderedSnapshot()[0]);
        cache.Remove(learned.ToString());
        Assert.False(cache.Contains(learned));
    }

    [Fact]
    public void ManualDiscoveryDoesNotPromoteOrRenewRankedDirectoryRoutes()
    {
        var clock = new TestClock();
        var cache = new UpstreamCandidateCache(clock);
        var ranked = Peer(41000);
        var manual = Peer(41001);

        Assert.True(cache.RefreshDirectory([(ranked, 3)]));
        Assert.True(cache.AddDiscovered(manual));
        Assert.Equal(ranked, Assert.Single(cache.ReferralSnapshot()));

        clock.Advance(RadioNodeLimits.ReferralFreshness - TimeSpan.FromSeconds(1));
        Assert.False(cache.AddDiscovered(ranked));
        Assert.False(cache.AddDiscovered(manual));
        clock.Advance(TimeSpan.FromSeconds(2));
        Assert.Empty(cache.ReferralSnapshot());

        clock.Advance(RadioNodeLimits.LearnedCandidateLifetime - RadioNodeLimits.ReferralFreshness);
        cache.Sweep();
        Assert.False(cache.Contains(ranked));
        Assert.True(cache.Contains(manual));
    }

    private sealed class TestClock : TimeProvider
    {
        private long _timestamp;
        public override long TimestampFrequency => TimeSpan.TicksPerSecond;
        public override long GetTimestamp() => _timestamp;
        internal void Advance(TimeSpan duration) => _timestamp += duration.Ticks;
    }
}
