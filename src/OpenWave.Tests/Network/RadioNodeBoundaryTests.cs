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
using OpenWave.Protocol.Identity;
using Xunit;

namespace OpenWave.Tests.Network;

public sealed class RadioNodeBoundaryTests
{
    [Fact]
    public async Task ListenerCannotActAsTheOrigin()
    {
        var ct = TestContext.Current.CancellationToken;
        using var origin = StationIdentity.Create();
        var invite = origin.CreateInvite("127.0.0.1", 43120);
        await using var listener = new RadioNode(invite);

        listener.Start();
        Assert.Throws<InvalidOperationException>(() => listener.PublishStationDescriptor("Station"));
        await Assert.ThrowsAsync<InvalidOperationException>(() => listener.BroadcastAsync(new byte[] { 1 }, false, ct));
        await Assert.ThrowsAsync<InvalidOperationException>(() => listener.BroadcastTrackMetadataAsync("Title", null, ct));
        await Assert.ThrowsAsync<InvalidOperationException>(() => listener.RunReverseUplinkAsync(invite.Host, invite.Port, ct));
        Assert.Null(listener.CurrentStationDescriptor);
        Assert.Null(listener.CurrentTrackMetadata);
        Assert.False(listener.ReverseUplinkConnected);
    }

    [Fact]
    public async Task JoiningRequiresAStartedNodeAndMatchingStationOnAllEndpoints()
    {
        var ct = TestContext.Current.CancellationToken;
        using var origin = StationIdentity.Create();
        using var other = StationIdentity.Create();
        await using var caster = new RadioNode(origin);
        var invite = origin.CreateInvite("127.0.0.1", caster.Port);
        var unrelated = other.CreateInvite(invite.Host, invite.Port);
        await using var listener = new RadioNode(invite);

        await Assert.ThrowsAsync<InvalidOperationException>(() => listener.JoinAsync(invite, ct));

        caster.Start();
        listener.Start();
        Assert.Throws<InvalidOperationException>(listener.Start);
        await Assert.ThrowsAsync<InvalidOperationException>(() => listener.JoinAsync(unrelated, ct));
        await Assert.ThrowsAsync<InvalidOperationException>(() => listener.JoinAsync(invite, ct, [unrelated]));
        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            listener.JoinAsync(invite, ct, [invite with { PublicKey = other.PublicKey }]));
        Assert.False(listener.Status.Connected);

        await listener.JoinAsync(invite, ct);
        Assert.True(listener.Status.Connected);
    }

    [Fact]
    public async Task ProbingAndUplinkRequireAStartedNodeAndAValidPort()
    {
        var ct = TestContext.Current.CancellationToken;
        using var origin = StationIdentity.Create();
        await using var caster = new RadioNode(origin);
        const string host = "127.0.0.1";

        await Assert.ThrowsAsync<InvalidOperationException>(() => caster.ProbePublicEndpointAsync(host, 3478, ct));
        await Assert.ThrowsAsync<InvalidOperationException>(() => caster.RunReverseUplinkAsync(host, 43122, ct));

        caster.Start();
        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() => caster.ProbePublicEndpointAsync(host, 0, ct));
        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() => caster.RunReverseUplinkAsync(host, 65536, ct));
    }

    [Fact(Timeout = 10000)]
    public async Task CancellingAProbeReleasesTheSlotForANewTransaction()
    {
        var ct = TestContext.Current.CancellationToken;
        using var origin = StationIdentity.Create();
        await using var node = new RadioNode(origin);
        using var server = new UdpClient(new IPEndPoint(IPAddress.Loopback, 0));
        var port = ((IPEndPoint)server.Client.LocalEndPoint!).Port;
        using var stop = CancellationTokenSource.CreateLinkedTokenSource(ct);
        const string host = "127.0.0.1";

        node.Start();

        var first = node.ProbePublicEndpointAsync(host, port, stop.Token);
        var original = await server.ReceiveAsync(ct);

        await Assert.ThrowsAsync<InvalidOperationException>(() => node.ProbePublicEndpointAsync(host, port, ct));

        await stop.CancelAsync();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => first);

        var second = node.ProbePublicEndpointAsync(host, port, ct);
        UdpReceiveResult request;

        // A retransmission of the original request may already be queued.
        do
        {
            request = await server.ReceiveAsync(ct);
        }
        while (request.Buffer.AsSpan().SequenceEqual(original.Buffer));

        Assert.Equal(original.RemoteEndPoint, request.RemoteEndPoint);

        await server.SendAsync(StunWireTests.CreateSuccessfulReply(original.Buffer, port: 40000), original.RemoteEndPoint, ct);
        await server.SendAsync(StunWireTests.CreateSuccessfulReply(request.Buffer, port: 40001), request.RemoteEndPoint, ct);

        Assert.Equal(40001, (await second)?.Port);
    }
}
