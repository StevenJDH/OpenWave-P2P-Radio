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
using System.Security.Cryptography;
using OpenWave.Network.Peers;
using OpenWave.Network.Transport;
using OpenWave.Protocol.Wire;

namespace OpenWave.Network.Nodes;

public sealed partial class RadioNode
{
    private sealed record PendingReverseChallenge(Guid SessionId, Guid Challenge, DateTimeOffset Expires);

    private sealed class ReverseSession(IPEndPoint endpoint, Guid sessionId, Guid challenge)
    {
        public IPEndPoint Endpoint { get; } = endpoint;
        public Guid SessionId { get; } = sessionId;
        public Guid Challenge { get; } = challenge;
        public ulong LastCounter { get; set; }
        public DateTimeOffset LastSeen { get; set; } = DateTimeOffset.UtcNow;
    }

    private static readonly TimeSpan ReverseSessionTimeout = RadioNodeLimits.ReverseSessionTimeout;
    private readonly Dictionary<string, PendingReverseChallenge> _reverseChallenges = new();
    private readonly bool _acceptReverseUplink;
    private ReverseSession? _reverseSession;
    private OutboundPeerQueue? _reverseOutbound;
    private IPEndPoint? _reverseServer;
    private Guid _reverseSessionId;
    private Guid _reverseChallenge;
    private TaskCompletionSource<ReverseUplinkFrame>? _reverseWaiter;
    private ReverseUplinkKind _reverseExpected;
    private ulong _reverseSentCounter;
    private ulong _reverseAckCounter;
    private DateTimeOffset _reverseLastAckAt;
    private int _reverseRunning;

    /// <summary>
    /// True after the configured Relay has acknowledged the Caster's signed uplink proof.
    /// </summary>
    public bool ReverseUplinkConnected => Volatile.Read(ref _reverseOutbound) is not null;

    /// <summary>
    /// Optional broadcaster-initiated, signed uplink to a single pinned-station Relay.
    /// Runs until cancellation, reconnecting when the Relay stops acknowledging keepalives.
    /// The original RadioNode socket is reused, and direct child connections and STUN still work.
    /// </summary>
    public async Task RunReverseUplinkAsync(string host, int port, CancellationToken cancellationToken)
    {
        if (_identity is null)
        {
            throw new InvalidOperationException("Only a Caster can initiate reverse uplink.");
        }

        if (_receiveTask is null)
        {
            throw new InvalidOperationException("Start the node before reverse uplink.");
        }

        if (port is < RadioNodeLimits.MinimumPort or > RadioNodeLimits.MaximumPort)
        {
            throw new ArgumentOutOfRangeException(nameof(port));
        }

        if (Interlocked.Exchange(ref _reverseRunning, 1) != 0)
        {
            throw new InvalidOperationException("A reverse uplink is already running.");
        }

        using var linked = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, _lifetime.Token);
        var ct = linked.Token;
        var failures = 0;
        var retries = new ConnectionRetryPolicy();

        try
        {
            while (!ct.IsCancellationRequested)
            {
                var (connected, error) = await TryReverseSessionAsync(host, port, ct);

                if (ct.IsCancellationRequested)
                {
                    break;
                }

                if (connected)
                {
                    failures = 0;
                    // A completed authenticated session starts a fresh recovery window.
                    retries.BeginOutage(DateTimeOffset.UtcNow);
                }
                else if (++failures == 1 || failures % 5 == 0)
                {
                    Diagnostic?.Invoke($"Reverse uplink not established: {error?.Message ?? "no authenticated Relay response"}. Retrying.");
                }

                var now = DateTimeOffset.UtcNow;

                await Task.Delay(retries.RecordFailure(now, retries.CandidateVersion), ct);
            }
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            // Expected cancellation when stopping reverse uplink attempts.
        }
        finally
        {
            Interlocked.Exchange(ref _reverseRunning, 0);
        }
    }

    private byte[] SignReverse(ReverseUplinkFrame frame)
    {
        // AudioWire.Encode uses the same station signer. Serialize access to ECDsa.
        lock (_sequenceLock)
        {
            return ReverseUplinkWire.EncodeSigned(frame, _identity!);
        }
    }

    private async Task<ReverseUplinkFrame?> ExchangeReverseAsync(byte[] packet,
        ReverseUplinkKind expected, CancellationToken ct)
    {
        var waiter = new TaskCompletionSource<ReverseUplinkFrame>(
            TaskCreationOptions.RunContinuationsAsynchronously);

        lock (_stateLock)
        {
            _reverseWaiter = waiter;
            _reverseExpected = expected;
        }

        try
        {
            for (var attempt = 0; attempt < 3; attempt++)
            {
                await _socket.SendAsync(packet, _reverseServer!, ct);

                try
                {
                    return await waiter.Task.WaitAsync(TimeSpan.FromSeconds(1), ct);
                }
                catch (TimeoutException)
                {
                    // Bounded retransmission of this same request.
                }
            }

            return null;
        }
        finally
        {
            lock (_stateLock)
            {
                if (ReferenceEquals(_reverseWaiter, waiter))
                {
                    _reverseWaiter = null;
                }
            }
        }
    }

    private async Task<bool> TryHandleReverseUplinkAsync(UdpReceiveResult message, CancellationToken ct)
    {
        var bytes = message.Buffer;

        if (!ReverseUplinkWire.LooksLike(bytes))
        {
            return false;
        }

        if (!ReverseUplinkWire.TryDecode(bytes, out var frame) || frame.StationId != _stationId)
        {
            return true;
        }

        if (_acceptReverseUplink)
        {
            switch (frame.Kind)
            {
                case ReverseUplinkKind.Hello:
                    await HandleReverseHelloAsync(frame, message.RemoteEndPoint, ct);
                    break;
                case ReverseUplinkKind.Proof:
                    await HandleReverseProofAsync(frame, bytes, message.RemoteEndPoint, ct);
                    break;
                case ReverseUplinkKind.KeepAlive:
                case ReverseUplinkKind.Close:
                    await HandleReverseHeartbeatAsync(frame, bytes, message.RemoteEndPoint, ct);
                    break;
            }
        }
        else if (_identity is not null && frame.Kind is ReverseUplinkKind.Challenge or ReverseUplinkKind.Ready)
        {
            HandleCasterReverseReply(frame, message.RemoteEndPoint);
        }

        return true;
    }

    private void HandleCasterReverseReply(ReverseUplinkFrame frame, IPEndPoint remote)
    {
        lock (_stateLock)
        {
            if (_reverseServer is null || !_reverseServer.Equals(remote) ||
                frame.SessionId != _reverseSessionId ||
                frame.Challenge == Guid.Empty)
            {
                return;
            }

            if (frame.Kind == ReverseUplinkKind.Challenge)
            {
                if (_reverseChallenge == Guid.Empty && _reverseExpected == ReverseUplinkKind.Challenge)
                {
                    _reverseWaiter?.TrySetResult(frame);
                }

                return;
            }

            if (frame.Challenge != _reverseChallenge)
            {
                return;
            }

            if (frame.Counter == 0 && _reverseExpected == ReverseUplinkKind.Ready)
            {
                _reverseWaiter?.TrySetResult(frame);
            }
            else if (frame.Counter > _reverseAckCounter && frame.Counter <= _reverseSentCounter)
            {
                _reverseAckCounter = frame.Counter;
                _reverseLastAckAt = DateTimeOffset.UtcNow;
            }
        }
    }

    private async Task HandleReverseHelloAsync(ReverseUplinkFrame frame, IPEndPoint remote, CancellationToken ct)
    {
        if (!AllowJoin(remote.Address.ToString()))
        {
            return;
        }

        Guid challenge;

        lock (_stateLock)
        {
            if (_reverseSession is not null && !_reverseSession.Endpoint.Equals(remote))
            {
                return;
            }

            var now = DateTimeOffset.UtcNow;

            foreach (var key in _reverseChallenges.Where(item => item.Value.Expires <= now)
                .Select(item => item.Key).ToArray())
            {
                _reverseChallenges.Remove(key);
            }

            if (_reverseChallenges.Count >= RadioNodeLimits.MaximumReverseChallenges && !_reverseChallenges.ContainsKey(remote.ToString()))
            {
                return;
            }

            if (_reverseChallenges.TryGetValue(remote.ToString(), out var existing) &&
                existing.SessionId == frame.SessionId && existing.Expires > now)
            {
                // A retransmitted HELLO must receive the same challenge.
                challenge = existing.Challenge;
            }
            else
            {
                challenge = Guid.NewGuid();
                _reverseChallenges[remote.ToString()] = new PendingReverseChallenge(
                    frame.SessionId, challenge, now.AddSeconds(RadioNodeLimits.ReverseChallengeLifetimeSeconds));
            }
        }

        var reply = new ReverseUplinkFrame(ReverseUplinkKind.Challenge,
            _stationId, frame.SessionId, challenge, 0);

        await _socket.SendAsync(ReverseUplinkWire.EncodeUnsigned(reply), remote, ct);
    }

    private async Task HandleReverseProofAsync(ReverseUplinkFrame frame, byte[] packet,
        IPEndPoint remote, CancellationToken ct)
    {
        string key = remote.ToString();
        var duplicate = false;

        lock (_stateLock)
        {
            if (_reverseSession is not null && _reverseSession.Endpoint.Equals(remote) &&
                _reverseSession.SessionId == frame.SessionId &&
                _reverseSession.Challenge == frame.Challenge)
            {
                duplicate = true;
            }
            else if (!_reverseChallenges.TryGetValue(key, out var pending) ||
                pending.SessionId != frame.SessionId || pending.Challenge != frame.Challenge ||
                pending.Expires <= DateTimeOffset.UtcNow ||
                (_reverseSession is not null && !_reverseSession.Endpoint.Equals(remote)))
            {
                return;
            }
        }

        if (!ReverseUplinkWire.VerifySignature(packet, _verifier))
        {
            return;
        }

        if (!duplicate)
        {
            lock (_stateLock)
            {
                if (!_reverseChallenges.TryGetValue(key, out var pending) ||
                    pending.SessionId != frame.SessionId || pending.Challenge != frame.Challenge ||
                    pending.Expires <= DateTimeOffset.UtcNow ||
                    (_reverseSession is not null && !_reverseSession.Endpoint.Equals(remote)))
                {
                    return;
                }

                _reverseChallenges.Remove(key);
                _reverseSession = new ReverseSession(remote, frame.SessionId, frame.Challenge);
                _parent = remote;
                _parentNonce = Guid.Empty;
                _upstream = null;
                _depth = 1;
                _lastParentSeen = DateTimeOffset.UtcNow;
                _lastAudioSeen = _lastParentSeen;
                _lastVerifiedAudioSeen = default;
            }

            foreach (var child in _children.Values)
            {
                child.Sender.ClearPending();
            }

            Diagnostic?.Invoke($"Authenticated reverse uplink from {remote}.");
        }

        var ready = new ReverseUplinkFrame(ReverseUplinkKind.Ready,
            _stationId, frame.SessionId, frame.Challenge, 0);

        await _socket.SendAsync(ReverseUplinkWire.EncodeUnsigned(ready), remote, ct);
    }

    private async Task HandleReverseHeartbeatAsync(ReverseUplinkFrame frame, byte[] packet,
        IPEndPoint remote, CancellationToken ct)
    {
        lock (_stateLock)
        {
            if (_reverseSession is null || !_reverseSession.Endpoint.Equals(remote) ||
                _reverseSession.SessionId != frame.SessionId ||
                _reverseSession.Challenge != frame.Challenge ||
                frame.Counter <= _reverseSession.LastCounter ||
                DateTimeOffset.UtcNow - _reverseSession.LastSeen >= ReverseSessionTimeout)
            {
                return;
            }
        }

        if (!ReverseUplinkWire.VerifySignature(packet, _verifier))
        {
            return;
        }

        var closed = frame.Kind == ReverseUplinkKind.Close;

        lock (_stateLock)
        {
            if (_reverseSession is null || !_reverseSession.Endpoint.Equals(remote) ||
                _reverseSession.SessionId != frame.SessionId ||
                _reverseSession.Challenge != frame.Challenge ||
                frame.Counter <= _reverseSession.LastCounter)
            {
                return;
            }

            _reverseSession.LastCounter = frame.Counter;
            _reverseSession.LastSeen = DateTimeOffset.UtcNow;
            _lastAudioSeen = _reverseSession.LastSeen;

            if (closed)
            {
                ClearReverseSession();
            }
        }

        if (closed)
        {
            Diagnostic?.Invoke($"Reverse uplink from {remote} closed.");

            return;
        }

        var ready = new ReverseUplinkFrame(ReverseUplinkKind.Ready,
            _stationId, frame.SessionId, frame.Challenge, frame.Counter);

        await _socket.SendAsync(ReverseUplinkWire.EncodeUnsigned(ready), remote, ct);
    }

    private void ExpireReverseSession()
    {
        IPEndPoint? expired = null;

        lock (_stateLock)
        {
            if (_reverseSession is not null &&
                DateTimeOffset.UtcNow - _reverseSession.LastSeen >= ReverseSessionTimeout)
            {
                expired = _reverseSession.Endpoint;
                ClearReverseSession();
                Interlocked.Increment(ref _failovers);
            }
        }

        if (expired is not null)
        {
            Diagnostic?.Invoke($"Reverse uplink from {expired} expired.");
        }
    }

    // Caller holds _stateLock.
    private void ClearReverseSession()
    {
        _reverseSession = null;
        _parent = null;
        _lastVerifiedAudioSeen = default;
        _parentNonce = Guid.Empty;
        _upstream = null;
        _depth = byte.MaxValue;
    }
}
