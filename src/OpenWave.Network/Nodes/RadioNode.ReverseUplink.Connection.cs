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
using OpenWave.Network.Peers;
using OpenWave.Network.Transport;

namespace OpenWave.Network.Nodes;

public sealed partial class RadioNode
{
    private void BeginReverseAttempt(IPEndPoint server, Guid sessionId)
    {
        lock (_stateLock)
        {
            _reverseServer = server;
            _reverseSessionId = sessionId;
            _reverseChallenge = Guid.Empty;
            _reverseSentCounter = 0;
            _reverseAckCounter = 0;
        }
    }

    private async Task<(bool Connected, Exception? Error)> TryReverseSessionAsync(
        string host, int port, CancellationToken ct)
    {
        IPEndPoint? server = null;
        var sessionId = Guid.Empty;
        var challenge = Guid.Empty;
        var connected = false;

        Exception? error = null;

        try
        {
            // Re-resolve after each loss so the Relay's DNS address may change.
            server = await NetworkAddresses.ResolveAsync(host, port, ct);
            sessionId = Guid.NewGuid();
            BeginReverseAttempt(server, sessionId);

            var response = await AuthenticateReverseAsync(sessionId, ct);

            if (response is null)
            {
                return (false, null);
            }

            challenge = response.Value;

            var sender = CreateReverseSender(server);

            Interlocked.Exchange(ref _reverseOutbound, sender)?.Stop();
            connected = true;
            Diagnostic?.Invoke($"Reverse uplink authenticated to {server}.");
            await MaintainReverseSessionAsync(server, sessionId, challenge, sender, ct);
        }
        catch (SocketException ex)
        {
            error = ex;
        }
        catch (InvalidOperationException ex)
        {
            error = ex;
        }
        finally
        {
            await FinishReverseAttemptAsync(server, sessionId, challenge, connected);
        }

        return (connected, error);
    }

    private async Task<Guid?> AuthenticateReverseAsync(Guid sessionId, CancellationToken ct)
    {
        var hello = new ReverseUplinkFrame(ReverseUplinkKind.Hello,
            _stationId, sessionId, Guid.Empty, 0);
        var reply = await ExchangeReverseAsync(ReverseUplinkWire.EncodeUnsigned(hello),
            ReverseUplinkKind.Challenge, ct);

        if (reply is null)
        {
            return null;
        }

        var challenge = reply.Value.Challenge;

        lock (_stateLock)
        {
            _reverseChallenge = challenge;
        }

        var proof = SignReverse(new ReverseUplinkFrame(ReverseUplinkKind.Proof,
            _stationId, sessionId, challenge, 0));
        var ready = await ExchangeReverseAsync(proof, ReverseUplinkKind.Ready, ct);

        if (ready is null)
        {
            return null;
        }

        lock (_stateLock)
        {
            _reverseLastAckAt = DateTimeOffset.UtcNow;
        }

        return challenge;
    }

    private OutboundPeerQueue CreateReverseSender(IPEndPoint server)
        => new(
            async (packet, token) =>
            {
                await _socket.SendAsync(packet, server, token);
            },
            bytesPerSecond: _maxOutboundBytesPerSecond,
            aggregateBudget: _aggregateBudget,
            onDrop: () => Interlocked.Increment(ref _outboundDroppedPackets),
            onSendError: () => Interlocked.Increment(ref _outboundSendErrors),
            onUnhealthy: (queue, error) =>
            {
                Interlocked.CompareExchange(ref _reverseOutbound, null, queue);
                Diagnostic?.Invoke($"Reverse uplink UDP send error: {error.SocketErrorCode}.");
            });

    private async Task MaintainReverseSessionAsync(IPEndPoint server, Guid sessionId,
        Guid challenge, OutboundPeerQueue sender, CancellationToken ct)
    {
        while (!ct.IsCancellationRequested &&
            ReferenceEquals(Volatile.Read(ref _reverseOutbound), sender))
        {
            await Task.Delay(TimeSpan.FromSeconds(2), ct);
            ulong counter;

            DateTimeOffset lastAck;

            lock (_stateLock)
            {
                counter = ++_reverseSentCounter;
                lastAck = _reverseLastAckAt;
            }

            if (DateTimeOffset.UtcNow - lastAck >= TimeSpan.FromSeconds(8))
            {
                break;
            }

            var keepalive = SignReverse(new ReverseUplinkFrame(
                ReverseUplinkKind.KeepAlive, _stationId, sessionId, challenge, counter));

            await _socket.SendAsync(keepalive, server, ct);
        }
    }

    private async Task FinishReverseAttemptAsync(IPEndPoint? server, Guid sessionId,
        Guid challenge, bool connected)
    {
        Interlocked.Exchange(ref _reverseOutbound, null)?.Stop();

        if (connected && server is not null && challenge != Guid.Empty)
        {
            await TryCloseReverseSessionAsync(server, sessionId, challenge);
            Diagnostic?.Invoke("Reverse uplink disconnected. Reconnecting if still enabled.");
        }

        lock (_stateLock)
        {
            _reverseServer = null;
            _reverseSessionId = Guid.Empty;
            _reverseChallenge = Guid.Empty;
            _reverseWaiter = null;
        }
    }

    private async Task TryCloseReverseSessionAsync(IPEndPoint server, Guid sessionId, Guid challenge)
    {
        try
        {
            ulong counter;

            lock (_stateLock)
            {
                counter = ++_reverseSentCounter;
            }

            var close = SignReverse(new ReverseUplinkFrame(ReverseUplinkKind.Close,
                _stationId, sessionId, challenge, counter));
            using var closeTimeout = new CancellationTokenSource(TimeSpan.FromSeconds(1));

            await _socket.SendAsync(close, server, closeTimeout.Token);
        }
        catch (Exception ex) when (ex is SocketException or ObjectDisposedException or
            OperationCanceledException)
        {
            // Relay lease also expires automatically.
        }
    }
}
