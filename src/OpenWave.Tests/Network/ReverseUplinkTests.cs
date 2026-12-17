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
using OpenWave.Network.Transport;
using OpenWave.Protocol.Identity;
using OpenWave.Protocol.Wire;
using Xunit;

namespace OpenWave.Tests.Network;

public sealed class ReverseUplinkTests
{
    [Fact]
    public void ProofAndHeartbeatAreSignedAndBoundToStationAndSession()
    {
        using var station = StationIdentity.Create();
        using var other = StationIdentity.Create();
        using var verifier = AudioWire.CreateVerifier(station.PublicKey);
        using var otherVerifier = AudioWire.CreateVerifier(other.PublicKey);
        var session = Guid.NewGuid();
        var challenge = Guid.NewGuid();
        var proof = new ReverseUplinkFrame(ReverseUplinkKind.Proof,
            station.StationId, session, challenge, 0);
        var packet = ReverseUplinkWire.EncodeSigned(proof, station);

        Assert.Equal(ReverseUplinkWire.SignedSize, packet.Length);
        Assert.True(ReverseUplinkWire.TryDecode(packet, out var parsed));
        Assert.Equal(proof, parsed);
        Assert.True(ReverseUplinkWire.VerifySignature(packet, verifier));
        Assert.False(ReverseUplinkWire.VerifySignature(packet, otherVerifier));
        packet[36] ^= 1; // Changing the relay challenge invalidates the origin signature.
        Assert.False(ReverseUplinkWire.VerifySignature(packet, verifier));
        packet[36] ^= 1;
        packet[^1] ^= 1;
        Assert.False(ReverseUplinkWire.VerifySignature(packet, verifier));

        var keepalive = ReverseUplinkWire.EncodeSigned(new ReverseUplinkFrame(
            ReverseUplinkKind.KeepAlive, station.StationId, session, challenge, 1), station);

        Assert.True(ReverseUplinkWire.VerifySignature(keepalive, verifier));
    }

    [Fact]
    public void InvalidAndUnsignedUplinkMessagesAreRejected()
    {
        using var station = StationIdentity.Create();
        using var verifier = AudioWire.CreateVerifier(station.PublicKey);
        var hello = ReverseUplinkWire.EncodeUnsigned(new ReverseUplinkFrame(
            ReverseUplinkKind.Hello, station.StationId, Guid.NewGuid(), Guid.Empty, 0));

        Assert.True(ReverseUplinkWire.TryDecode(hello, out var decoded));
        Assert.Equal(ReverseUplinkKind.Hello, decoded.Kind);
        Assert.False(ReverseUplinkWire.VerifySignature(hello, verifier));
        Assert.False(ReverseUplinkWire.TryDecode(hello.AsSpan(0, 40), out _));
        hello[2] = 7; // Future versions must not be silently accepted.
        Assert.False(ReverseUplinkWire.TryDecode(hello, out _));
        Assert.Throws<ArgumentException>(() => ReverseUplinkWire.EncodeUnsigned(new ReverseUplinkFrame(
            ReverseUplinkKind.Proof, station.StationId, Guid.NewGuid(), Guid.NewGuid(), 0)));
    }

    [Fact]
    public async Task RepeatedHelloReusesPendingRelayChallenge()
    {
        using var identity = StationIdentity.Create();
        await using var relay = new RadioNode(identity.CreateInvite("127.0.0.1", 43120),
            port: 0, acceptReverseUplink: true);

        relay.Start();

        using var source = new UdpClient(new IPEndPoint(IPAddress.Loopback, 0));
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);

        timeout.CancelAfter(TimeSpan.FromSeconds(4));

        var endpoint = new IPEndPoint(IPAddress.Loopback, relay.Port);
        var packet = ReverseUplinkWire.EncodeUnsigned(new ReverseUplinkFrame(
            ReverseUplinkKind.Hello, identity.StationId, Guid.NewGuid(), Guid.Empty, 0));

        await source.SendAsync(packet, endpoint, timeout.Token);

        var first = await source.ReceiveAsync(timeout.Token);

        await source.SendAsync(packet, endpoint, timeout.Token);

        var second = await source.ReceiveAsync(timeout.Token);

        Assert.True(ReverseUplinkWire.TryDecode(first.Buffer, out var response));
        Assert.Equal(ReverseUplinkKind.Challenge, response.Kind);
        Assert.Equal(first.Buffer, second.Buffer);
        Assert.False(relay.Status.Connected);
    }

    [Fact]
    public async Task ReverseUplinkDeliversAudioWhileDirectP2PStillWorks()
    {
        using var station = StationIdentity.Create();
        var testToken = TestContext.Current.CancellationToken;
        await using var relay = new RadioNode(station.CreateInvite("127.0.0.1", 43120),
            port: 0, acceptReverseUplink: true);

        relay.Start();

        await using var caster = new RadioNode(station, port: 0);

        caster.Start();

        using var session = CancellationTokenSource.CreateLinkedTokenSource(testToken);
        var uplink = caster.RunReverseUplinkAsync("127.0.0.1", relay.Port, session.Token);

        try
        {
            await WaitUntilAsync(() => caster.ReverseUplinkConnected && relay.Status.Connected, testToken);

            var directInvite = station.CreateInvite("127.0.0.1", caster.Port);
            var relayedInvite = station.CreateInvite("127.0.0.1", relay.Port);
            await using var direct = new RadioNode(directInvite, port: 0);
            await using var relayed = new RadioNode(relayedInvite, port: 0);
            var directAudio = new TaskCompletionSource<AudioFrame>(TaskCreationOptions.RunContinuationsAsynchronously);
            var relayedAudio = new TaskCompletionSource<AudioFrame>(TaskCreationOptions.RunContinuationsAsynchronously);

            direct.AudioReceived += frame => directAudio.TrySetResult(frame);
            relayed.AudioReceived += frame => relayedAudio.TrySetResult(frame);
            direct.Start();
            relayed.Start();
            await direct.JoinAsync(directInvite, testToken);
            await relayed.JoinAsync(relayedInvite, testToken);
            Assert.True(direct.Status.Connected);
            Assert.True(relayed.Status.Connected);
            await caster.BroadcastAsync(new byte[] { 1, 2, 3, 4 }, false, testToken);

            var a = await directAudio.Task.WaitAsync(TimeSpan.FromSeconds(5), testToken);
            var b = await relayedAudio.Task.WaitAsync(TimeSpan.FromSeconds(5), testToken);

            Assert.Equal(a.StationId, b.StationId);
            Assert.Equal(a.SessionEpoch, b.SessionEpoch);
            Assert.Equal(a.Sequence, b.Sequence);
            Assert.Equal(a.Opus, b.Opus);
            // The Relay stays connected even when the source has no additional audio to send.
            await Task.Delay(TimeSpan.FromMilliseconds(2500), testToken);
            Assert.True(relay.Status.Connected);
        }
        finally
        {
            session.Cancel();
            await uplink.WaitAsync(TimeSpan.FromSeconds(5), testToken);
        }
    }

    private static async Task WaitUntilAsync(Func<bool> predicate, CancellationToken ct)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);

        timeout.CancelAfter(TimeSpan.FromSeconds(8));

        while (!predicate())
        {
            await Task.Delay(20, timeout.Token);
        }
    }
}
