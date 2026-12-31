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
    [Theory(Timeout = 20000)]
    [InlineData(ReverseUplinkKind.Hello)]
    [InlineData(ReverseUplinkKind.Proof)]
    public async Task UnansweredRequestsRetryTheSameSessionThenRecoverWithAFreshHandshake(ReverseUplinkKind request)
    {
        var ct = TestContext.Current.CancellationToken;
        await using var session = new ReverseUplinkSession(ct);
        var hello = await ReceiveControlAsync(session.Relay, ct);

        Assert.Equal(ReverseUplinkKind.Hello, hello.Kind);
        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            session.Caster.RunReverseUplinkAsync("127.0.0.1", session.RelayPort, ct));
        var challenge = hello with { Kind = ReverseUplinkKind.Challenge, Challenge = Guid.NewGuid() };
        var pending = hello;

        if (request == ReverseUplinkKind.Proof)
        {
            await session.Relay.SendAsync(ReverseUplinkWire.EncodeUnsigned(challenge), session.CasterEndpoint, ct);
            pending = await ReceiveControlAsync(session.Relay, ct);
            var stale = challenge with { Kind = ReverseUplinkKind.Ready, Challenge = Guid.NewGuid() };

            await session.Relay.SendAsync(ReverseUplinkWire.EncodeUnsigned(stale), session.CasterEndpoint, ct);
        }

        Assert.Equal(request, pending.Kind);
        Assert.Equal(pending, await ReceiveControlAsync(session.Relay, ct));
        Assert.Equal(pending, await ReceiveControlAsync(session.Relay, ct));
        var retry = await ReceiveControlAsync(session.Relay, ct);

        Assert.False(session.Caster.ReverseUplinkConnected);
        Assert.Equal(ReverseUplinkKind.Hello, retry.Kind);
        Assert.NotEqual(hello.SessionId, retry.SessionId);

        // A delayed challenge from the abandoned attempt must not complete the new handshake.
        await session.Relay.SendAsync(ReverseUplinkWire.EncodeUnsigned(challenge), session.CasterEndpoint, ct);
        await CompleteHandshakeAsync(session.Relay, session.CasterEndpoint, retry, ct);
        await WaitUntilAsync(() => session.Caster.ReverseUplinkConnected, ct);

        await session.StopAsync();

        Assert.False(session.Caster.ReverseUplinkConnected);
        Assert.Equal(ReverseUplinkKind.Close, (await ReceiveControlAsync(session.Relay, ct)).Kind);
    }

    [Fact(Timeout = 25000)]
    public async Task LostHeartbeatAcknowledgementsCloseTheOldSessionBeforeReconnecting()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var session = new ReverseUplinkSession(ct);
        var hello = await ReceiveControlAsync(session.Relay, ct);
        var challenge = await CompleteHandshakeAsync(session.Relay, session.CasterEndpoint, hello, ct);

        await WaitUntilAsync(() => session.Caster.ReverseUplinkConnected, ct);
        var frame = await ReceiveControlAsync(session.Relay, ct);
        ulong last = 0;

        while (frame.Kind == ReverseUplinkKind.KeepAlive)
        {
            Assert.Equal(hello.SessionId, frame.SessionId);
            Assert.True(frame.Counter > last);
            last = frame.Counter;
            frame = await ReceiveControlAsync(session.Relay, ct);
        }

        Assert.True(last > 0);
        Assert.Equal(ReverseUplinkKind.Close, frame.Kind);
        Assert.Equal(hello.SessionId, frame.SessionId);
        Assert.Equal(challenge, frame.Challenge);
        Assert.True(frame.Counter > last);
        var next = await ReceiveControlAsync(session.Relay, ct);

        Assert.Equal(ReverseUplinkKind.Hello, next.Kind);
        Assert.NotEqual(hello.SessionId, next.SessionId);
        Assert.False(session.Caster.ReverseUplinkConnected);
    }

    private static async Task<Guid> CompleteHandshakeAsync(UdpClient relay, IPEndPoint endpoint,
        ReverseUplinkFrame hello, CancellationToken ct)
    {
        var challenge = hello with { Kind = ReverseUplinkKind.Challenge, Challenge = Guid.NewGuid() };

        await relay.SendAsync(ReverseUplinkWire.EncodeUnsigned(challenge), endpoint, ct);
        Assert.Equal(challenge with { Kind = ReverseUplinkKind.Proof }, await ReceiveControlAsync(relay, ct));
        var ready = challenge with { Kind = ReverseUplinkKind.Ready };

        await relay.SendAsync(ReverseUplinkWire.EncodeUnsigned(ready), endpoint, ct);

        return challenge.Challenge;
    }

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

    [Theory]
    [InlineData(ReverseUplinkKind.Proof, 1)]
    [InlineData(ReverseUplinkKind.KeepAlive, 0)]
    [InlineData(ReverseUplinkKind.Close, 0)]
    public void OriginControlRequiresTheCorrectStationChallengeAndCounter(ReverseUplinkKind kind, int counter)
    {
        using var origin = StationIdentity.Create();
        using var other = StationIdentity.Create();
        var valid = new ReverseUplinkFrame(kind, origin.StationId, Guid.NewGuid(), Guid.NewGuid(),
            kind == ReverseUplinkKind.Proof ? 0UL : 1UL);
        var packet = ReverseUplinkWire.EncodeSigned(valid, origin);

        Assert.Throws<ArgumentException>(() => ReverseUplinkWire.EncodeSigned(valid, other));
        Assert.Throws<ArgumentException>(() => ReverseUplinkWire.EncodeSigned(valid with { Challenge = Guid.Empty }, origin));
        Assert.Throws<ArgumentException>(() => ReverseUplinkWire.EncodeSigned(valid with { Counter = (ulong)counter }, origin));
        Assert.True(ReverseUplinkWire.TryDecode(packet, out var decoded));
        Assert.Equal(valid, decoded);
        Assert.False(ReverseUplinkWire.TryDecode(packet.AsSpan(0, ReverseUplinkWire.HeaderSize), out _));

        packet[ReverseUplinkWire.HeaderSize - 1] = (byte)counter;
        Assert.False(ReverseUplinkWire.TryDecode(packet, out _));
    }

    [Fact(Timeout = 15000)]
    public async Task RepeatedProofDoesNotResetTheCounterAndOnlyAFreshCloseEndsTheSession()
    {
        var ct = TestContext.Current.CancellationToken;
        using var station = StationIdentity.Create();
        await using var relay = new RadioNode(station.CreateInvite("127.0.0.1", 43120), acceptReverseUplink: true);
        using var source = new UdpClient(new IPEndPoint(IPAddress.Loopback, 0));
        var endpoint = new IPEndPoint(IPAddress.Loopback, relay.Port);
        var hello = new ReverseUplinkFrame(ReverseUplinkKind.Hello, station.StationId, Guid.NewGuid(), Guid.Empty, 0);

        relay.Start();
        await source.SendAsync(ReverseUplinkWire.EncodeUnsigned(hello), endpoint, ct);
        var challenge = await ReceiveControlAsync(source, ct);

        Assert.Equal(ReverseUplinkKind.Challenge, challenge.Kind);
        Assert.Equal(hello.SessionId, challenge.SessionId);

        var proof = challenge with { Kind = ReverseUplinkKind.Proof };
        var ready = challenge with { Kind = ReverseUplinkKind.Ready };
        var heartbeat = challenge with { Kind = ReverseUplinkKind.KeepAlive, Counter = 1 };
        var close = heartbeat with { Kind = ReverseUplinkKind.Close };

        await SendAsync(proof);
        Assert.Equal(ready, await ReceiveControlAsync(source, ct));
        await SendAsync(heartbeat);
        Assert.Equal(ready with { Counter = 1 }, await ReceiveControlAsync(source, ct));
        await SendAsync(proof);
        Assert.Equal(ready, await ReceiveControlAsync(source, ct));

        // A later acknowledgement confirms that the stale close left the session active.
        await SendAsync(close);
        await SendAsync(heartbeat with { Counter = 2 });
        Assert.Equal(ready with { Counter = 2 }, await ReceiveControlAsync(source, ct));
        Assert.True(relay.Status.Connected);

        await SendAsync(close with { Counter = 3 });
        await WaitUntilAsync(() => !relay.Status.Connected, ct);

        async Task SendAsync(ReverseUplinkFrame frame)
            => await source.SendAsync(ReverseUplinkWire.EncodeSigned(frame, station), endpoint, ct);
    }

    private static async Task<ReverseUplinkFrame> ReceiveControlAsync(UdpClient source, CancellationToken ct)
    {
        var reply = await source.ReceiveAsync(ct);

        Assert.True(ReverseUplinkWire.TryDecode(reply.Buffer, out var frame));

        return frame;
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
            await session.CancelAsync();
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

    private sealed class ReverseUplinkSession : IAsyncDisposable
    {
        private readonly StationIdentity _station = StationIdentity.Create();
        private readonly CancellationTokenSource _stop;
        private readonly CancellationToken _testToken;
        private readonly Task _uplink;

        public RadioNode Caster { get; }
        public UdpClient Relay { get; }
        public int RelayPort => ((IPEndPoint)Relay.Client.LocalEndPoint!).Port;
        public IPEndPoint CasterEndpoint { get; }

        public ReverseUplinkSession(CancellationToken ct)
        {
            _testToken = ct;
            _stop = CancellationTokenSource.CreateLinkedTokenSource(ct);

            try
            {
                Relay = new UdpClient(new IPEndPoint(IPAddress.Loopback, 0));
                Caster = new RadioNode(_station);
            }
            catch
            {
                Relay?.Dispose();
                _station.Dispose();
                _stop.Dispose();
                throw;
            }

            CasterEndpoint = new IPEndPoint(IPAddress.Loopback, Caster.Port);

            Caster.Start();
            _uplink = Caster.RunReverseUplinkAsync("127.0.0.1", RelayPort, _stop.Token);
        }

        public async Task StopAsync()
        {
            await _stop.CancelAsync();
            await _uplink.WaitAsync(_testToken);
        }

        public async ValueTask DisposeAsync()
        {
            using (_stop)
            using (_station)
            await using (Caster)
            using (Relay)
            {
                if (!_uplink.IsCompletedSuccessfully)
                {
                    await StopAsync();
                }
            }
        }
    }
}
