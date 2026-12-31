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
using OpenWave.Protocol.Wire;
using Xunit;

namespace OpenWave.Tests.Network;

public sealed class RadioNodeBoundaryTests
{
    [Fact]
    public async Task RejectedSocketConfigurationLeavesTheBorrowedSocketAvailableToItsOwner()
    {
        using var station = StationIdentity.Create();
        using var socket = new UdpClient(new IPEndPoint(IPAddress.Loopback, 0));
        int port = ((IPEndPoint)socket.Client.LocalEndPoint!).Port;
        int other = port == 65535 ? port - 1 : port + 1;

        Assert.Throws<ArgumentException>("borrowedSocket", () => new RadioNode(station, other, borrowedSocket: socket));
        await using var caster = new RadioNode(station, port, borrowedSocket: socket);

        caster.Start();
        var invite = station.CreateInvite("127.0.0.1", port);
        await using var listener = new RadioNode(invite);

        listener.Start();
        await listener.JoinAsync(invite, TestContext.Current.CancellationToken);
        Assert.True(listener.Status.Connected);
    }

    [Fact]
    public void InvalidPublicKeyReleasesTheRequestedListenerPort()
    {
        using var station = StationIdentity.Create();
        var invite = station.CreateInvite("127.0.0.1", 43120) with { PublicKey = "!" };
        IPEndPoint endpoint;

        using (var socket = new UdpClient(new IPEndPoint(IPAddress.Loopback, 0)))
        {
            endpoint = (IPEndPoint)socket.Client.LocalEndPoint!;
        }

        Assert.Throws<FormatException>(() => new RadioNode(invite, endpoint.Port));
        using var recovered = new UdpClient(endpoint);

        Assert.Equal(endpoint, recovered.Client.LocalEndPoint);
    }

    [Theory(Timeout = 5000)]
    [InlineData(true)]
    [InlineData(false)]
    public async Task MaintenanceShutdownDoesNotReportSocketTeardownAsANetworkFailure(bool disposed)
    {
        using var stop = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
        var calls = 0;

        await RadioNode.RunMaintenanceLoopAsync(_ =>
        {
            calls++;
            stop.Cancel();

            if (disposed)
            {
                throw new ObjectDisposedException(nameof(UdpClient));
            }

            throw new SocketException((int)SocketError.OperationAborted);
        }, TimeSpan.FromMilliseconds(10), error => Assert.Fail(error.Message), stop.Token);

        Assert.Equal(1, calls);
    }

    [Fact(Timeout = 10000)]
    public async Task StaleBusyAndExcessiveDepthCannotOverrideTheCurrentJoin()
    {
        var ct = TestContext.Current.CancellationToken;
        using var origin = StationIdentity.Create();
        using var peer = new UdpClient(new IPEndPoint(IPAddress.Loopback, 0));
        var invite = origin.CreateInvite("127.0.0.1", ((IPEndPoint)peer.Client.LocalEndPoint!).Port);
        await using var listener = new RadioNode(invite);

        listener.Start();
        var connecting = listener.JoinAsync(invite, ct);
        var request = await peer.ReceiveAsync(ct);

        Assert.True(ControlWire.TryDecode(request.Buffer, out var join));
        var accept = join with { Kind = ControlKind.Accept, Depth = 1 };
        var stale = accept with { Kind = ControlKind.Busy, Nonce = Guid.NewGuid() };

        await peer.SendAsync(ControlWire.Encode(stale), request.RemoteEndPoint, ct);
        await peer.SendAsync(ControlWire.Encode(accept with { Depth = 254 }), request.RemoteEndPoint, ct);
        // An unconnected listener must still decline a downstream join.
        await peer.SendAsync(ControlWire.Encode(join), request.RemoteEndPoint, ct);
        var reply = await peer.ReceiveAsync(ct);

        Assert.True(ControlWire.TryDecode(reply.Buffer, out var busy));
        Assert.Equal(ControlKind.Busy, busy.Kind);
        Assert.False(connecting.IsCompleted);
        await peer.SendAsync(ControlWire.Encode(accept), request.RemoteEndPoint, ct);
        await connecting;
        Assert.True(listener.Status.Connected);
        Assert.Equal(2, listener.Status.Depth);
    }

    [Fact(Timeout = 10000)]
    public async Task InvalidRequestsCannotTakeOverAnActiveChildSession()
    {
        var ct = TestContext.Current.CancellationToken;
        using var origin = StationIdentity.Create();
        await using var caster = new RadioNode(origin, maxChildren: 1);
        using var peer = new UdpClient(new IPEndPoint(IPAddress.Loopback, 0));
        var endpoint = new IPEndPoint(IPAddress.Loopback, caster.Port);
        var join = new ControlFrame(origin.StationId, ControlKind.Join, byte.MaxValue, null, Guid.NewGuid());

        caster.Start();
        await peer.SendAsync(ControlWire.Encode(join with { Nonce = Guid.Empty }), endpoint, ct);
        await peer.SendAsync(ControlWire.Encode(join with { Depth = 0, Nonce = Guid.NewGuid() }), endpoint, ct);
        await peer.SendAsync(ControlWire.Encode(join), endpoint, ct);
        var reply = await peer.ReceiveAsync(ct);

        Assert.True(ControlWire.TryDecode(reply.Buffer, out var accepted));
        Assert.Equal(ControlKind.Accept, accepted.Kind);
        Assert.Equal(join.Nonce, accepted.Nonce);

        // The next response must be for the original session's ping.
        var other = join with { Nonce = Guid.NewGuid() };

        await peer.SendAsync(ControlWire.Encode(other), endpoint, ct);
        await peer.SendAsync(ControlWire.Encode(other with { Kind = ControlKind.Ping }), endpoint, ct);
        await peer.SendAsync(ControlWire.Encode(join with { Kind = ControlKind.Ping }), endpoint, ct);
        var pingReply = await peer.ReceiveAsync(ct);

        Assert.True(ControlWire.TryDecode(pingReply.Buffer, out var pong));
        Assert.Equal(accepted, pong);
        Assert.Equal(1, caster.Status.Children);
    }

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
