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
using OpenWave.Discovery.Stations;
using OpenWave.Network.Directory;
using OpenWave.Network.Nodes;
using OpenWave.Network.Peers;
using OpenWave.Protocol.Identity;
using OpenWave.Tests.Discovery;
using Xunit;

namespace OpenWave.Tests.Network;

public sealed class PeerCapacityNetworkingTests
{
    [Theory]
    [InlineData(0, false, 0)]
    [InlineData(0, true, 16_000)]
    [InlineData(1, false, 16_000)]
    [InlineData(1, true, 32_000)]
    [InlineData(128, false, 2_048_000)]
    [InlineData(128, true, 2_064_000)]
    public void AggregateBudgetUsesConfiguredSlotsAndCasterAllowance(int peers, bool isCaster, int expected)
        => Assert.Equal(expected, RadioNodeLimits.GetAggregateMediaBytesPerSecond(peers, isCaster));

    [Fact]
    public void AggregateBudgetIsSharedAndRefillsMonotonically()
    {
        var clock = new TestClock();
        var budget = new AggregateOutboundBudget(1000, clock);

        Assert.True(budget.TryConsume(972)); // 1000 bytes including IPv4/UDP framing.
        Assert.True(budget.TryConsume(972));
        Assert.False(budget.TryConsume(1));
        Assert.Equal(1, budget.DroppedPackets);
        clock.Advance(TimeSpan.FromSeconds(1));
        Assert.True(budget.TryConsume(972));
        Assert.False(budget.TryConsume(1));
    }

    [Fact]
    public void PressureStopsAdmissionAndCleanSamplesRestoreItGradually()
    {
        var admission = new AdaptivePeerAdmission(16);

        Assert.Equal(16, admission.Limit);
        admission.Observe(8, 1, 0);
        Assert.Equal(7, admission.Limit);

        for (var i = 0; i < 4; i++)
        {
            admission.Observe(8, 1, 0);
        }

        Assert.Equal(7, admission.Limit);
        admission.Observe(8, 1, 0);
        Assert.Equal(9, admission.Limit);
        admission.Observe(8, 1, 1);
        Assert.Equal(7, admission.Limit);

        for (var i = 0; i < 100; i++)
        {
            admission.Observe(8, 1, 1);
        }

        Assert.Equal(16, admission.Limit);

        var leaf = new AdaptivePeerAdmission(0);

        leaf.Observe(0, 0, 0);
        Assert.Equal(0, leaf.Limit);
    }

    [Fact]
    public void SlotHintsAreBoundedAndCoveredByPublisherSignature()
    {
        using var origin = StationIdentity.Create();
        using var publisher = StationIdentity.Create();
        var listing = DirectoryRegistrationSecurityTests.Listing(origin) with { AvailableSlots = 4 };
        var owner = DirectoryRegistrationSecurityTests.Owner(origin, publisher);
        var directory = new StationDirectory();
        var challenge = DirectoryRegistrationSecurityTests.Challenge(directory, owner, DateTimeOffset.UtcNow);
        var signed = DirectoryRegistrationSignatures.Sign(listing, owner, publisher, challenge);

        Assert.True(DirectoryRegistrationSignatures.Verify(signed));
        Assert.False(DirectoryRegistrationSignatures.Verify(signed with
            { Announcement = listing with { AvailableSlots = 5 } }));
        Assert.False((listing with { AvailableSlots = -1 }).IsValid());
        Assert.False((listing with { AvailableSlots = RadioNodeLimits.MaximumDownstreamPeers + 1 }).IsValid());
        Assert.True((listing with { AvailableSlots = null }).IsValid());
    }

    [Fact]
    public void WeightedSampleIsBoundedAndPrefersOpenRoutes()
    {
        using var origin = StationIdentity.Create();
        var listing = DirectoryRegistrationSecurityTests.Listing(origin);
        var open = Enumerable.Range(44000, 100).Select(port => listing with { Port = port, AvailableSlots = 2 });
        var full = Enumerable.Range(45000, 100).Select(port => listing with { Port = port, AvailableSlots = 0 });
        var sample = PeerRouteSelection.Sample(open.Concat(full), item => item, RadioNodeLimits.MaximumUpstreamCandidates);

        Assert.Equal(RadioNodeLimits.MaximumUpstreamCandidates, sample.Length);
        Assert.All(sample, item => Assert.Equal(2, item.AvailableSlots));
        Assert.Equal(sample.Length, sample.Select(item => item.Port).Distinct().Count());

        var manual = listing with { AvailableSlots = 0 };

        Assert.Equal(manual, PeerRouteSelection.Order(sample.Append(manual), item => item, manual).First());
    }

    [Fact]
    public void RankedRefreshPreservesPrimaryAndRemovesFullOrStaleReferrals()
    {
        var clock = new TestClock();
        var cache = new UpstreamCandidateCache(clock);
        var primary = new IPEndPoint(IPAddress.Loopback, 41000);
        var open = new IPEndPoint(IPAddress.Loopback, 41001);
        var full = new IPEndPoint(IPAddress.Loopback, 41002);

        cache.Add(primary, priority: 0);
        Assert.True(cache.RefreshDirectory([(open, 3), (full, 0)]));
        Assert.Equal(primary, cache.OrderedSnapshot()[0]);
        Assert.Equal(open, Assert.Single(cache.ReferralSnapshot()));
        Assert.False(cache.RefreshDirectory([(full, 2), (open, 0)]));
        Assert.Equal(full, Assert.Single(cache.ReferralSnapshot()));
        clock.Advance(TimeSpan.FromMinutes(2));
        Assert.Empty(cache.ReferralSnapshot());
        Assert.True(cache.Contains(primary));
    }

    [Theory]
    [InlineData("192.168.1.1", "8.8.8.8", false)]
    [InlineData("127.0.0.1", "8.8.8.8", false)]
    [InlineData("224.0.0.1", "8.8.8.8", false)]
    [InlineData("1.1.1.1", "8.8.8.8", true)]
    [InlineData("127.0.0.1", "127.0.0.1", true)]
    public void ReferralsExcludePrivateTargetsFromPublicResponses(string target, string remote, bool allowed)
        => Assert.Equal(allowed, PeerReferral.IsEligible(new(IPAddress.Parse(target), 43122),
            new(IPAddress.Parse(remote), 43120)));

    [Fact(Timeout = 12000)]
    public async Task BusyOriginOffersPublishedRelayAndListenerUsesIt()
    {
        using var identity = StationIdentity.Create();
        await using var caster = new RadioNode(identity, maxChildren: 1);

        Assert.Equal(32_000, caster.Status.AggregateOutboundBytesPerSecond);
        caster.Start();

        var invite = identity.CreateInvite("127.0.0.1", caster.Port);
        await using var relay = new RadioNode(invite);

        Assert.Equal(RadioNodeLimits.DefaultDesktopPeers * RadioNodeLimits.PlanningBytesPerStream,
            relay.Status.AggregateOutboundBytesPerSecond);
        relay.Start();

        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);

        timeout.CancelAfter(TimeSpan.FromSeconds(10));

        var ct = timeout.Token;

        await relay.JoinAsync(invite, ct);
        Assert.True(relay.Status.Connected);
        Assert.Equal(0, caster.AvailableDownstreamSlots);

        // Model a successful directory sample of an advertised relay (not an observed child NAT address).
        var endpoint = new IPEndPoint(IPAddress.Loopback, relay.Port);

        caster.UpdateDirectoryCandidates([(endpoint, 3)]);

        await using var listener = new RadioNode(invite, maxChildren: 0);

        Assert.Equal(0, listener.Status.AggregateOutboundBytesPerSecond);
        listener.Start();
        await listener.JoinAsync(invite, ct);

        while (!listener.Status.Connected)
        {
            await caster.BroadcastAsync(new byte[] { 22, 33, 44 }, false, ct);
            await Task.Delay(50, ct);
        }

        Assert.Equal(endpoint.ToString(), listener.Status.Parent);
        Assert.Equal(1, caster.Status.Children);
        Assert.Equal(1, relay.Status.Children);
    }

    private sealed class TestClock : TimeProvider
    {
        private long _timestamp;
        public override long TimestampFrequency => TimeSpan.TicksPerSecond;
        public override long GetTimestamp() => _timestamp;
        internal void Advance(TimeSpan duration) => _timestamp += duration.Ticks;
    }
}
