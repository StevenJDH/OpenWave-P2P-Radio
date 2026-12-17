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

using System.Net.Sockets;
using OpenWave.Network.Discovery;
using OpenWave.Network.Nodes;
using OpenWave.Protocol.Identity;
using Xunit;

namespace OpenWave.Tests.Network;

public sealed class ManualDiscoveryTests
{
    [Fact(Timeout = 15000)]
    public async Task ImportsOnlyMatchingNonSelfNonChildRoutesAndIgnoresDuplicates()
    {
        using var identity = StationIdentity.Create();
        using var otherIdentity = StationIdentity.Create();
        await using var caster = new RadioNode(identity);
        await using var alternative = new RadioNode(identity);
        await using var other = new RadioNode(otherIdentity);

        caster.Start();

        var invite = identity.CreateInvite("127.0.0.1", caster.Port);
        await using var listener = new RadioNode(invite);

        listener.Start();

        var ct = TestContext.Current.CancellationToken;

        await listener.JoinAsync(invite, ct);
        Assert.True(listener.Status.Connected);

        await using var child = new RadioNode(invite);

        child.Start();
        await child.JoinAsync(invite with { Port = listener.Port }, ct);
        Assert.True(child.Status.Connected);
        Assert.Equal(1, listener.Status.Children);

        var valid = Announcement(identity, alternative.Port);
        var candidates = new[]
        {
            valid, valid,
            Announcement(identity, listener.Port) with { Role = "relay" },
            Announcement(identity, child.Port) with { Role = "relay" },
            Announcement(otherIdentity, other.Port),
            valid with { Port = other.Port, PublicKey = otherIdentity.PublicKey },
            valid with { Port = 0 }
        };

        Assert.Equal(1, await listener.AddDiscoveredCandidatesAsync(candidates, ct));
        Assert.Equal(0, await listener.AddDiscoveredCandidatesAsync(candidates, ct));
        Assert.Equal($"127.0.0.1:{caster.Port}", listener.Status.Parent);
        Assert.Equal(0L, listener.Status.Failovers);
    }

    [Fact(Timeout = 35000)]
    public async Task NewlyDiscoveredRoutePreservesHealthyParentAndRecoversAfterLoss()
    {
        using var identity = StationIdentity.Create();
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);

        timeout.CancelAfter(TimeSpan.FromSeconds(30));

        var ct = timeout.Token;
        var original = new RadioNode(identity);
        var originalDisposed = false;

        try
        {
            original.Start();

            var invite = identity.CreateInvite("127.0.0.1", original.Port);
            await using var listener = new RadioNode(invite);

            listener.Start();
            await listener.JoinAsync(invite, ct);
            Assert.True(listener.Status.Connected);
            await SendUntilAsync(original, () => listener.HasRecentVerifiedAudio, ct);
            // Create a second origin with the same signing identity and a newer audio epoch.
            await Task.Delay(20, ct);

            await using var alternative = new RadioNode(identity);

            alternative.Start();
            Assert.Equal(1, await listener.AddDiscoveredCandidatesAsync([Announcement(identity, alternative.Port)], ct));

            // Exercise a full maintenance interval with the new route available while
            // the existing parent is delivering valid audio.
            var stableUntil = DateTimeOffset.UtcNow + RadioNodeLimits.MaintenanceInterval + TimeSpan.FromMilliseconds(250);

            while (DateTimeOffset.UtcNow < stableUntil)
            {
                await original.BroadcastAsync(new byte[] { 42, 43 }, false, ct);
                Assert.Equal($"127.0.0.1:{original.Port}", listener.Status.Parent);
                Assert.Equal(0L, listener.Status.Failovers);
                await Task.Delay(100, ct);
            }

            var previousPackets = listener.Status.AudioPackets;

            await original.DisposeAsync();
            originalDisposed = true;
            await SendUntilAsync(alternative, () => listener.Status.Parent == $"127.0.0.1:{alternative.Port}" &&
                listener.HasRecentVerifiedAudio && listener.Status.AudioPackets > previousPackets, ct);
            Assert.True(listener.Status.Failovers >= 1);
        }
        finally
        {
            if (!originalDisposed)
            {
                await original.DisposeAsync();
            }
        }
    }

    [Fact(Timeout = 8000)]
    public async Task MaintenanceContinuesAfterSocketErrorsAndStopsOnCancellation()
    {
        using var stop = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);

        stop.CancelAfter(TimeSpan.FromSeconds(5));

        var calls = 0;
        var errors = new List<SocketError>();

        await RadioNode.RunMaintenanceLoopAsync(_ =>
        {
            calls++;

            if (calls == 1)
            {
                throw new SocketException((int)SocketError.NetworkUnreachable);
            }

            if (calls == 2)
            {
                throw new SocketException((int)SocketError.HostUnreachable);
            }

            stop.Cancel();

            return Task.CompletedTask;
        }, TimeSpan.FromMilliseconds(20), error => errors.Add(error.SocketErrorCode), stop.Token);
        Assert.Equal(3, calls);
        Assert.Equal(new[] { SocketError.NetworkUnreachable, SocketError.HostUnreachable }, errors);
    }

    private static StationAnnouncement Announcement(StationIdentity identity, int port)
        => new(identity.StationId, "Station", "127.0.0.1", port, identity.PublicKey, false, "caster");

    private static async Task SendUntilAsync(RadioNode origin, Func<bool> done, CancellationToken ct)
    {
        while (!done())
        {
            ct.ThrowIfCancellationRequested();
            await origin.BroadcastAsync(new byte[] { 42, 43 }, false, ct);
            await Task.Delay(100, ct);
        }
    }
}
