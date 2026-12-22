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
using System.Net.Sockets;
using OpenWave.Network.Nodes;
using OpenWave.Network.Peers;
using OpenWave.Protocol.Identity;
using Xunit;

namespace OpenWave.Tests.Network;

public sealed class UpstreamDnsRecoveryTests
{
    [Fact]
    public async Task ChangedAddressIsLearnedWithoutDroppingCachedRoutesOnFailure()
    {
        var clock = new TestClock();
        var original = new IPEndPoint(IPAddress.Parse("192.0.2.10"), 43120);
        var replacement = new IPEndPoint(IPAddress.Parse("192.0.2.20"), original.Port);
        var current = original;
        var fail = false;
        var calls = 0;
        var recovery = new UpstreamDnsRecovery((_, _, _) =>
        {
            calls++;

            return fail ? Task.FromException<IPEndPoint>(new SocketException((int)SocketError.HostNotFound))
                : Task.FromResult(current);
        }, clock);
        var cache = new UpstreamCandidateCache(clock);

        recovery.Remember("radio.example", original.Port, priority: 0);
        Assert.True(cache.Add(original, priority: 0));
        Assert.Equal(original, Assert.Single(await recovery.RefreshAsync(TestContext.Current.CancellationToken)).Endpoint);
        Assert.Empty(await recovery.RefreshAsync(TestContext.Current.CancellationToken));
        Assert.Equal(1, calls);

        clock.Advance(RadioNodeLimits.UpstreamDnsRefreshInterval);
        fail = true;
        Assert.Empty(await recovery.RefreshAsync(TestContext.Current.CancellationToken));
        Assert.True(cache.Contains(original));

        clock.Advance(RadioNodeLimits.UpstreamDnsRefreshInterval);
        fail = false;
        current = replacement;

        var resolved = Assert.Single(await recovery.RefreshAsync(TestContext.Current.CancellationToken));

        Assert.Equal(replacement, resolved.Endpoint);
        Assert.Equal(0, resolved.Priority);
        Assert.True(cache.AddDnsResolved(resolved.Endpoint, resolved.Priority));
        cache.CoolDown(original, RadioNodeLimits.LostParentCooldown);
        Assert.Equal(replacement, cache.OrderedSnapshot()[0]);
        Assert.False(cache.AddDnsResolved(replacement, resolved.Priority));
        Assert.True(cache.Contains(original));
    }

    [Fact]
    public async Task BatchesAreBoundedDeduplicatedAndRotateOtherSources()
    {
        var clock = new TestClock();
        var calls = new List<(string Host, int Port)>();
        var recovery = new UpstreamDnsRecovery((host, port, _) =>
        {
            calls.Add((host, port));

            return Task.FromResult(new IPEndPoint(IPAddress.Loopback, port));
        }, clock);

        recovery.Remember("PRIMARY.example", 43120, priority: 0);
        recovery.Remember("primary.EXAMPLE", 43120);
        recovery.Remember("127.0.0.1", 43120);

        for (var i = 1; i < RadioNodeLimits.MaximumUpstreamDnsSources + 5; i++)
        {
            recovery.Remember($"peer{i}.example", 43120);
        }

        var ct = TestContext.Current.CancellationToken;
        var seen = new HashSet<(string Host, int Port)>();
        var rounds = (RadioNodeLimits.MaximumUpstreamDnsSources - 1 + RadioNodeLimits.UpstreamDnsBatchSize - 2) /
            (RadioNodeLimits.UpstreamDnsBatchSize - 1);

        for (var i = 0; i < rounds; i++)
        {
            calls.Clear();

            var results = await recovery.RefreshAsync(ct);

            Assert.Equal(RadioNodeLimits.UpstreamDnsBatchSize, results.Length);
            Assert.Equal(("primary.example", 43120), calls[0]);
            Assert.Equal(calls.Count, calls.Distinct().Count());
            Assert.DoesNotContain(calls, item => item.Host == "127.0.0.1");
            Assert.Empty(await recovery.RefreshAsync(ct));
            clock.Advance(RadioNodeLimits.UpstreamDnsRefreshInterval);
            seen.UnionWith(calls);
        }

        Assert.Equal(RadioNodeLimits.MaximumUpstreamDnsSources, seen.Count);
    }

    [Fact]
    public async Task LearnedNamesExpireWhileRetainedNamesSurvive()
    {
        var clock = new TestClock();
        var recovery = new UpstreamDnsRecovery((_, port, _) =>
            Task.FromResult(new IPEndPoint(IPAddress.Loopback, port)), clock);

        recovery.Remember("primary.example", 41000, priority: 0);
        recovery.Remember("saved.example", 41001, priority: 1, retain: true);
        recovery.Remember("learned.example", 41002);
        recovery.Remember("refreshed.example", 41003);

        var ct = TestContext.Current.CancellationToken;

        Assert.Equal(4, (await recovery.RefreshAsync(ct)).Length);
        clock.Advance(TimeSpan.FromMinutes(4));
        recovery.Remember("refreshed.example", 41003);
        Assert.Equal(4, (await recovery.RefreshAsync(ct)).Length);
        clock.Advance(TimeSpan.FromMinutes(2));

        var remaining = await recovery.RefreshAsync(ct);

        Assert.Equal(new[] { 41000, 41001, 41003 }, remaining.Select(item => item.Endpoint.Port).Order());
    }

    [Fact]
    public async Task FailedAndIpv6OnlyAnswersDoNotPreventOtherResolutions()
    {
        var recovery = new UpstreamDnsRecovery((host, port, _) => host switch
        {
            "failed.example" => Task.FromException<IPEndPoint>(new SocketException((int)SocketError.TryAgain)),
            "ipv6.example" => Task.FromResult(new IPEndPoint(IPAddress.IPv6Loopback, port)),
            _ => Task.FromResult(new IPEndPoint(IPAddress.Loopback, port))
        });

        recovery.Remember("failed.example", 41000, priority: 0);
        recovery.Remember("ipv6.example", 41001);
        recovery.Remember("valid.example", 41002);

        var result = Assert.Single(await recovery.RefreshAsync(TestContext.Current.CancellationToken));

        Assert.Equal(41002, result.Endpoint.Port);
    }

    [Fact(Timeout = 8000)]
    public async Task BatchDeadlinePreservesCompletedResultsAndCallerCancellationPropagates()
    {
        var recovery = new UpstreamDnsRecovery(async (host, port, token) =>
        {
            if (host == "slow.example")
            {
                await Task.Delay(Timeout.InfiniteTimeSpan, token);
            }

            return new IPEndPoint(IPAddress.Loopback, port);
        });

        recovery.Remember("slow.example", 41000, priority: 0);
        recovery.Remember("fast.example", 41001);

        var result = Assert.Single(await recovery.RefreshAsync(TestContext.Current.CancellationToken));

        Assert.Equal(41001, result.Endpoint.Port);

        using var cancel = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);

        await cancel.CancelAsync();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => recovery.RefreshAsync(cancel.Token));
    }

    [Fact]
    public void DnsRoutesRespectCacheBoundsAndDoNotRefreshDirectoryReferrals()
    {
        var clock = new TestClock();
        var cache = new UpstreamCandidateCache(clock);
        var primary = new IPEndPoint(IPAddress.Loopback, 41000);
        var parent = new IPEndPoint(IPAddress.Loopback, 41001);
        var ranked = new IPEndPoint(IPAddress.Loopback, 41002);

        cache.Add(primary, priority: 0);
        cache.Add(parent);
        cache.SetParent(parent);
        cache.RefreshDirectory([(ranked, 3)]);
        clock.Advance(RadioNodeLimits.ReferralFreshness - TimeSpan.FromSeconds(1));
        Assert.False(cache.AddDnsResolved(ranked, 0));
        clock.Advance(TimeSpan.FromSeconds(2));
        Assert.Empty(cache.ReferralSnapshot());

        // Changing the same primary repeatedly must not accumulate protected entries.
        for (var i = 0; i < RadioNodeLimits.MaximumUpstreamCandidates * 2; i++)
        {
            var endpoint = new IPEndPoint(IPAddress.Loopback, 42000 + i);

            Assert.True(cache.AddDnsResolved(endpoint, 0));
            Assert.False(cache.AddDnsResolved(endpoint, 0));
            Assert.True(cache.Contains(primary));
            Assert.True(cache.Contains(parent));
        }

        Assert.Equal(RadioNodeLimits.MaximumUpstreamCandidates, cache.OrderedSnapshot().Length);
        clock.Advance(RadioNodeLimits.LearnedCandidateLifetime);
        Assert.Equal(2, cache.OrderedSnapshot().Length);
    }

    [Fact(Timeout = 15000)]
    public async Task InitiallyUnresolvedInvitationRecoversAndHealthySessionDoesNotResolveAgain()
    {
        using var identity = StationIdentity.Create();
        await using var caster = new RadioNode(identity);

        caster.Start();

        var invite = identity.CreateInvite("radio.example", caster.Port);
        var clock = new TestClock();
        var calls = 0;
        var recovery = new UpstreamDnsRecovery((_, port, _) => Interlocked.Increment(ref calls) == 1
            ? Task.FromException<IPEndPoint>(new SocketException((int)SocketError.HostNotFound))
            : Task.FromResult(new IPEndPoint(IPAddress.Loopback, port)), clock);
        await using var listener = new RadioNode(invite, recovery);

        listener.Start();

        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);

        timeout.CancelAfter(TimeSpan.FromSeconds(12));

        var ct = timeout.Token;

        await listener.JoinAsync(invite, ct);

        while (!listener.HasRecentVerifiedAudio)
        {
            await caster.BroadcastAsync(new byte[] { 42, 43 }, false, ct);
            await Task.Delay(100, ct);
        }

        Assert.Equal($"127.0.0.1:{caster.Port}", listener.Status.Parent);
        Assert.Equal(2, Volatile.Read(ref calls));
        clock.Advance(RadioNodeLimits.UpstreamDnsRefreshInterval);

        var until = DateTimeOffset.UtcNow + RadioNodeLimits.MaintenanceInterval + TimeSpan.FromMilliseconds(250);

        while (DateTimeOffset.UtcNow < until)
        {
            await caster.BroadcastAsync(new byte[] { 42, 43 }, false, ct);
            await Task.Delay(100, ct);
        }

        Assert.Equal(2, Volatile.Read(ref calls));
        Assert.True(listener.HasRecentVerifiedAudio);
        Assert.Equal(0L, listener.Status.Failovers);
    }

    private sealed class TestClock : TimeProvider
    {
        private long _timestamp;
        public override long TimestampFrequency => TimeSpan.TicksPerSecond;
        public override long GetTimestamp() => Interlocked.Read(ref _timestamp);
        internal void Advance(TimeSpan duration) => Interlocked.Add(ref _timestamp, duration.Ticks);
    }
}
