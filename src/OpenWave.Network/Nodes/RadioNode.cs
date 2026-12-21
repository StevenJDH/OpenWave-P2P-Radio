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

using System.Collections.Concurrent;
using System.Net;
using System.Net.Sockets;
using System.Security.Cryptography;
using OpenWave.Network.Peers;
using OpenWave.Network.Transport;
using OpenWave.Protocol.Identity;
using OpenWave.Protocol.Wire;

namespace OpenWave.Network.Nodes;

public sealed record PeerStatus(bool Connected, string? Parent, int Children,
    int Depth, long AudioPackets, long RejectedPackets, long Failovers)
{
    // Frames signed by an origin, independent of how many children are connected.
    public long OriginatedPackets { get; init; }
    public long OutboundDroppedPackets { get; init; }
    public long OutboundSendErrors { get; init; }
    public int AdmissionLimit { get; init; }
    public int AvailableDownstreamSlots { get; init; }
    public int AggregateOutboundBytesPerSecond { get; init; }
    public long AggregateDroppedPackets { get; init; }
    public bool RetryBackoffActive { get; init; }
}

/// <summary>
/// Single-upstream UDP tree. Supports verified audio, bounded children and fallback parents.
/// </summary>
public sealed partial class RadioNode : IAsyncDisposable
{
    private sealed class ChildState(IPEndPoint endpoint, Guid nonce, OutboundPeerQueue sender)
    {
        public IPEndPoint Endpoint { get; } = endpoint;
        public Guid Nonce { get; set; } = nonce;
        public DateTimeOffset LastSeen { get; set; } = DateTimeOffset.UtcNow;
        public OutboundPeerQueue Sender { get; } = sender;
    }

    private readonly UdpClient _socket;
    private readonly bool _ownsSocket;
    private readonly ECDsa _verifier;
    private readonly StationIdentity? _identity;
    private readonly Guid _stationId;
    private readonly UpstreamCandidateCache _candidates = new();
    private readonly UpstreamDnsRecovery _dnsRecovery = new();
    private readonly ConcurrentDictionary<string, (DateTimeOffset Start, int Count)> _joinRates = new();
    private readonly ConcurrentDictionary<string, ChildState> _children = new();
    private readonly ConnectionRetryPolicy _connectionRetries = new();
    private readonly SemaphoreSlim _connectLock = new(1, 1);
    private readonly CancellationTokenSource _lifetime = new();
    private readonly VerificationBudget _verificationBudget = new();
    private readonly SequenceWindow _received = new();
    private readonly object _sequenceLock = new();
    private readonly object _stateLock = new();
    private readonly ConcurrentDictionary<string, byte> _ownAdvertisedEndpoints = new();
    private TaskCompletionSource<bool>? _pendingAck;
    private IPEndPoint? _pendingEndpoint;
    private Guid _pendingNonce;
    private IPEndPoint? _parent;
    private Guid _parentNonce;
    private IPEndPoint? _upstream;
    private DateTimeOffset _lastParentSeen;
    private TaskCompletionSource<StunBindingReply>? _stunPending;
    private byte[]? _stunTransaction;
    private IPEndPoint? _stunServer;
    private DateTimeOffset _lastAudioSeen;
    private DateTimeOffset _lastVerifiedAudioSeen;
    private DateTimeOffset _lastUnreachableNotice;
    private DateTimeOffset _lastMaintenanceErrorNotice;
    private Task? _receiveTask;
    private Task? _maintenanceTask;
    private volatile bool _initialJoinCompleted;
    private uint _sequence;
    private readonly ulong _originEpoch;
    private ulong _highestReceivedEpoch;
    private byte _depth;
    private long _audioPackets;
    private long _originatedPackets;
    private long _rejectedPackets;
    private long _failovers;
    private long _outboundDroppedPackets;
    private long _outboundSendErrors;
    private readonly int _maxChildren;
    private readonly int _maxOutboundBytesPerSecond;
    private readonly AggregateOutboundBudget _aggregateBudget;
    private readonly AdaptivePeerAdmission _admission;

    /// <summary>
    /// Advisory free direct slots. A relay without verified audio advertises none.
    /// </summary>
    public int AvailableDownstreamSlots => IsCaster || HasRecentVerifiedAudio
        ? Math.Max(0, _admission.Limit - _children.Count) : 0;

    public event Action<AudioFrame>? AudioReceived;
    public event Action<string>? Diagnostic;
    public Guid StationId => _stationId;
    public string StationPublicKey => _stationPublicKey;
    public int Port => ((IPEndPoint)_socket.Client.LocalEndPoint!).Port;
    public bool IsCaster => _identity is not null;

    public bool HasRecentVerifiedAudio
    {
        get
        {
            lock (_stateLock)
            {
                return _parent is not null && DateTimeOffset.UtcNow - _lastVerifiedAudioSeen < RadioNodeLimits.VerifiedAudioLifetime;
            }
        }
    }

    /// <summary>
    /// Exclude a local advertisement (including its public mapping) from failover.
    /// </summary>
    public async Task ExcludeOwnAdvertisedEndpointAsync(string host, int port, CancellationToken ct)
    {
        var endpoint = await NetworkAddresses.ResolveAsync(host, port, ct);
        string key = endpoint.ToString();

        _ownAdvertisedEndpoints.TryAdd(key, 0);
        _candidates.Remove(key);
    }

    private bool CanUseUpstream(IPEndPoint endpoint)
        => !IsOwnEndpoint(endpoint) && !_children.ContainsKey(endpoint.ToString());

    private bool IsOwnEndpoint(IPEndPoint endpoint)
        => _ownAdvertisedEndpoints.ContainsKey(endpoint.ToString()) ||
            (endpoint.Port == Port && NetworkAddresses.IsLocalAddress(endpoint.Address));

    public PeerStatus Status
    {
        get
        {
            lock (_stateLock)
            {
                return new PeerStatus(IsCaster || _parent is not null,
                    _parent?.ToString(), _children.Count, _depth,
                    Interlocked.Read(ref _audioPackets), Interlocked.Read(ref _rejectedPackets),
                    Interlocked.Read(ref _failovers))
                {
                    OriginatedPackets = Interlocked.Read(ref _originatedPackets),
                    OutboundDroppedPackets = Interlocked.Read(ref _outboundDroppedPackets),
                    OutboundSendErrors = Interlocked.Read(ref _outboundSendErrors),
                    AdmissionLimit = _admission.Limit,
                    AvailableDownstreamSlots = AvailableDownstreamSlots,
                    AggregateOutboundBytesPerSecond = _aggregateBudget.BytesPerSecond,
                    AggregateDroppedPackets = _aggregateBudget.DroppedPackets,
                    RetryBackoffActive = !IsCaster && _connectionRetries.IsSlowRecovery(DateTimeOffset.UtcNow)
                };
            }
        }
    }

    public RadioNode(StationIdentity identity, int port = RadioNodeLimits.AutomaticPort, int maxChildren = RadioNodeLimits.DefaultDesktopPeers,
        int maxOutboundBytesPerSecond = RadioNodeLimits.DefaultPeerBytesPerSecond,
        UdpClient? borrowedSocket = null)
        : this(identity.StationId, identity.PublicKey, port, maxChildren, maxOutboundBytesPerSecond,
            borrowedSocket, isCaster: true)
    {
        _identity = identity;
        _originEpoch = ((ulong)DateTimeOffset.UtcNow.ToUnixTimeMilliseconds() << 16) |
            (uint)RandomNumberGenerator.GetInt32(1, 65536);
        _depth = 0;
    }

    public RadioNode(StationInvite invite, int port = RadioNodeLimits.AutomaticPort, int maxChildren = RadioNodeLimits.DefaultDesktopPeers,
        int maxOutboundBytesPerSecond = RadioNodeLimits.DefaultPeerBytesPerSecond,
        bool acceptReverseUplink = false)
        : this(invite.StationId, invite.PublicKey, port, maxChildren, maxOutboundBytesPerSecond,
            borrowedSocket: null, isCaster: false)
    {
        if (!invite.IsValid())
        {
            throw new ArgumentException("Invalid invitation.", nameof(invite));
        }

        _acceptReverseUplink = acceptReverseUplink;
    }

    internal RadioNode(StationInvite invite, UpstreamDnsRecovery dnsRecovery) : this(invite)
    {
        _dnsRecovery = dnsRecovery;
    }

    private RadioNode(Guid stationId, string publicKey, int port, int maxChildren,
        int maxOutboundBytesPerSecond, UdpClient? borrowedSocket, bool isCaster)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(maxChildren);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(maxChildren, RadioNodeLimits.MaximumDownstreamPeers);
        ArgumentOutOfRangeException.ThrowIfLessThan(maxOutboundBytesPerSecond, RadioNodeLimits.MinimumPeerBytesPerSecond);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(maxOutboundBytesPerSecond, RadioNodeLimits.MaximumPeerBytesPerSecond);
        _stationId = stationId;
        _stationPublicKey = publicKey;
        _maxChildren = maxChildren;
        _maxOutboundBytesPerSecond = maxOutboundBytesPerSecond;
        _admission = new AdaptivePeerAdmission(maxChildren);
        // Reserve a separate stream allowance for the origin's optional reverse uplink.
        _aggregateBudget = new AggregateOutboundBudget(RadioNodeLimits.GetAggregateMediaBytesPerSecond(maxChildren, isCaster));
        _depth = byte.MaxValue;
        _ownsSocket = borrowedSocket is null;
        _socket = borrowedSocket ?? NetworkAddresses.BindExclusiveUdp(port);

        if (borrowedSocket is not null && port != 0 &&
            ((IPEndPoint)_socket.Client.LocalEndPoint!).Port != port)
        {
            throw new ArgumentException("Borrowed Caster socket has a different local port.", nameof(borrowedSocket));
        }

        try
        {
            _verifier = AudioWire.CreateVerifier(publicKey);
        }
        catch
        {
            if (_ownsSocket)
            {
                _socket.Dispose();
            }

            throw;
        }
    }

    public void Start()
    {
        if (_receiveTask is not null)
        {
            throw new InvalidOperationException("Node is already running.");
        }

        _receiveTask = ReceiveLoopAsync(_lifetime.Token);
        _maintenanceTask = MaintenanceLoopAsync(_lifetime.Token);
    }

    /// <summary>
    /// Probes the public UDP mapping using this node's EXISTING socket.
    /// This does not create an ICE/TURN session or guarantee inbound reachability.
    /// </summary>
    public async Task<IPEndPoint?> ProbePublicEndpointAsync(string stunHost, int stunPort,
        CancellationToken ct)
    {
        if (_receiveTask is null)
        {
            throw new InvalidOperationException("Start the node before STUN.");
        }

        if (stunPort is < RadioNodeLimits.MinimumPort or > RadioNodeLimits.MaximumPort)
        {
            throw new ArgumentOutOfRangeException(nameof(stunPort));
        }

        var server = await NetworkAddresses.ResolveAsync(stunHost, stunPort, ct);
        var packet = StunWire.CreateBindingRequest(out var transaction);
        var response = new TaskCompletionSource<StunBindingReply>(TaskCreationOptions.RunContinuationsAsynchronously);

        lock (_stateLock)
        {
            if (_stunPending is not null)
            {
                throw new InvalidOperationException("A STUN probe is active.");
            }

            _stunPending = response;
            _stunTransaction = transaction;
            _stunServer = server;
        }

        try
        {
            // Three attempts on the same transaction, with 500 ms / 1 s / 1.5 s
            // response windows. Total worst-case wait stays at three seconds.
            // Retransmissions retain the same transaction ID as required by STUN.
            TimeSpan[] responseWindows =
                [TimeSpan.FromMilliseconds(500), TimeSpan.FromSeconds(1), TimeSpan.FromMilliseconds(1500)];

            foreach (var window in responseWindows)
            {
                await _socket.SendAsync(packet, server, ct);

                try
                {
                    var reply = await response.Task.WaitAsync(window, ct);

                    if (reply.ErrorCode is int error)
                    {
                        throw new InvalidOperationException(
                            $"STUN server {server} returned Binding error {error}.");
                    }

                    return reply.MappedEndpoint;
                }
                catch (TimeoutException)
                {
                    // Retransmit within the same three-second budget.
                }
            }

            return null;
        }
        finally
        {
            lock (_stateLock)
            {
                _stunPending = null;
                _stunTransaction = null;
                _stunServer = null;
            }
        }
    }

    public Task AddCandidateAsync(string host, int port, CancellationToken ct)
        => AddCandidateWithPriorityAsync(host, port, int.MaxValue, ct);

    internal void UpdateDirectoryCandidates(IReadOnlyList<(IPEndPoint Endpoint, int? AvailableSlots)> endpoints)
    {
        var usable = endpoints.Where(candidate => !IsOwnEndpoint(candidate.Endpoint))
            .DistinctBy(candidate => candidate.Endpoint).ToArray();

        if (_candidates.RefreshDirectory(usable))
        {
            _connectionRetries.NewCandidate();
        }
    }

    private async Task AddCandidateWithPriorityAsync(string host, int port, int priority, CancellationToken ct,
        bool retain = false)
    {
        var endpoint = await ResolveUpstreamCandidateAsync(host, port, priority, retain, ct);

        if (endpoint is null || !CanUseUpstream(endpoint))
        {
            return;
        }

        if (_candidates.Add(endpoint, priority, retain))
        {
            _connectionRetries.NewCandidate();
        }
    }

    public async Task JoinAsync(StationInvite invite, CancellationToken ct,
        IReadOnlyList<StationInvite>? alternativeEndpoints = null, bool retainAlternatives = true)
    {
        if (invite.StationId != _stationId)
        {
            throw new InvalidOperationException("Station ID does not match.");
        }

        if (_receiveTask is null)
        {
            throw new InvalidOperationException("Call Start before JoinAsync.");
        }

        await AddCandidateWithPriorityAsync(invite.Host, invite.Port, 0, ct);

        if (alternativeEndpoints is not null)
        {
            for (var i = 0; i < Math.Min(alternativeEndpoints.Count, RadioNodeLimits.MaximumUpstreamCandidates - 1); i++)
            {
                var candidate = alternativeEndpoints[i];

                if (candidate.StationId != _stationId || candidate.PublicKey != invite.PublicKey)
                {
                    throw new InvalidOperationException("Alternative endpoint has a different station identity.");
                }

                try
                {
                    await AddCandidateWithPriorityAsync(candidate.Host, candidate.Port, i + 1, ct, retainAlternatives);
                }
                catch (SocketException ex)
                {
                    Diagnostic?.Invoke($"Skipping unresolved endpoint {candidate.Host}: {ex.Message}");
                }
            }
        }

        _connectionRetries.BeginOutage(DateTimeOffset.UtcNow);

        var connected = await ConnectAsync(ct, bypassBackoff: true);

        // Enable maintenance retries only after the preferred endpoint and all initial
        // alternatives have been installed and the first JOIN round has completed.
        _initialJoinCompleted = true;

        if (!connected)
        {
            Diagnostic?.Invoke("No reachable upstream. Automatic retries remain active.");
        }
    }

    public Task BroadcastAsync(ReadOnlyMemory<byte> opus, bool isRecast, CancellationToken ct, bool isStandby = false)
    {
        ct.ThrowIfCancellationRequested();

        if (_identity is null)
        {
            throw new InvalidOperationException("Only the broadcaster may sign new audio.");
        }

        byte[] bytes;

        lock (_sequenceLock)
        {
            var sequence = _sequence++;

            // Share the signer lock with signed reverse-uplink control messages.
            bytes = AudioWire.Encode(_identity, sequence, opus.Span, isRecast, _originEpoch, isStandby);
        }

        Interlocked.Increment(ref _originatedPackets);
        Forward(bytes);

        return Task.CompletedTask;
    }

    private async Task ReceiveLoopAsync(CancellationToken ct)
    {
        while (!ct.IsCancellationRequested)
        {
            try
            {
                var message = await _socket.ReceiveAsync(ct);

                if (TryHandleStunResponse(message))
                {
                    continue;
                }

                if (await TryHandleReverseUplinkAsync(message, ct))
                {
                    continue;
                }

                if (TryHandleStationDescriptor(message))
                {
                    continue;
                }

                if (ControlWire.TryDecode(message.Buffer, out var control))
                {
                    if (control.StationId == _stationId)
                    {
                        await HandleControlAsync(control, message.RemoteEndPoint, ct);
                    }
                }
                else if (TrackMetadataWire.LooksLike(message.Buffer))
                {
                    HandleTrackMetadata(message);
                }
                else
                {
                    HandleAudio(message);
                }
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested)
            {
                break;
            }
            catch (ObjectDisposedException) when (ct.IsCancellationRequested)
            {
                break;
            }
            catch (SocketException ex)
            {
                ReportReceiveError(ex);

                try
                {
                    await Task.Delay(200, ct);
                }
                catch (OperationCanceledException) when (ct.IsCancellationRequested)
                {
                    break;
                }
            }
            catch (Exception ex)
            {
                Diagnostic?.Invoke($"Rejected packet: {ex.Message}");
                Interlocked.Increment(ref _rejectedPackets);
            }
        }
    }

    private bool TryHandleStunResponse(UdpReceiveResult message)
    {
        TaskCompletionSource<StunBindingReply>? pending;
        byte[]? transaction;
        IPEndPoint? server;

        lock (_stateLock)
        {
            pending = _stunPending;
            transaction = _stunTransaction;
            server = _stunServer;
        }

        if (pending is null || transaction is null || server is null ||
            !server.Equals(message.RemoteEndPoint) ||
            !StunWire.TryDecodeBindingReply(message.Buffer, transaction, out var reply))
        {
            return false;
        }

        pending.TrySetResult(reply);

        return true;
    }

    private void ReportReceiveError(SocketException error)
    {
        if (error.SocketErrorCode != SocketError.ConnectionReset)
        {
            Diagnostic?.Invoke($"UDP receive error: {error.SocketErrorCode}");

            return;
        }

        // On Windows an ICMP Port Unreachable may surface on a subsequent UDP receive.
        // This does not mean the local receive socket is broken. Keep retrying peers.
        var now = DateTimeOffset.UtcNow;

        if (now - _lastUnreachableNotice < TimeSpan.FromSeconds(10))
        {
            return;
        }

        _lastUnreachableNotice = now;
        Diagnostic?.Invoke("UDP peer unreachable. Check that the broadcaster is still running, the invite host/port is correct, and firewall/NAT permits UDP traffic.");
    }

    private void HandleAudio(UdpReceiveResult message)
    {
        IPEndPoint? parent;

        lock (_stateLock)
        {
            parent = _parent;
        }

        // Reject wrong-source, malformed and already-seen frames without ECDSA work.
        // Prefix values are untrusted until the later signature check succeeds.
        if (parent is null || !parent.Equals(message.RemoteEndPoint) ||
            !AudioWire.TryReadPrefix(message.Buffer, out var stationId, out var sequence, out var epoch) ||
            stationId != _stationId || epoch < _highestReceivedEpoch ||
            (epoch == _highestReceivedEpoch && !_received.WouldAccept(sequence)) ||
            !_verificationBudget.TryConsume() ||
            !AudioWire.TryDecode(message.Buffer, _verifier, out var frame) ||
            frame.StationId != _stationId || !AcceptVerifiedFrame(frame))
        {
            Interlocked.Increment(ref _rejectedPackets);

            return;
        }

        lock (_stateLock)
        {
            _lastParentSeen = DateTimeOffset.UtcNow;
            _lastAudioSeen = _lastParentSeen;

            if (_parent?.Equals(parent) == true)
            {
                _lastVerifiedAudioSeen = _lastParentSeen;
            }
        }

        Interlocked.Increment(ref _audioPackets);
        AudioReceived?.Invoke(frame);
        Forward(message.Buffer);
    }

    private bool AcceptVerifiedFrame(AudioFrame frame)
    {
        // Only signed frames can advance the epoch. Retain replay state on upstream failover.
        if (frame.SessionEpoch < _highestReceivedEpoch)
        {
            return false;
        }

        if (frame.SessionEpoch > _highestReceivedEpoch)
        {
            _received.Reset();
            OnAudioEpochAdvanced(frame.SessionEpoch);
        }

        return _received.Accept(frame.Sequence);
    }

    private async Task HandleControlAsync(ControlFrame control, IPEndPoint remote, CancellationToken ct)
    {
        switch (control.Kind)
        {
            case ControlKind.Join:
            case ControlKind.Ping:
                await HandleChildAsync(control, remote, ct);
                break;
            case ControlKind.Accept:
                HandleAccept(control, remote);
                break;
            case ControlKind.Busy:
                HandleBusy(control, remote);
                break;
            case ControlKind.Leave:
                string key = remote.ToString();

                if (_children.TryGetValue(key, out var leaving) &&
                    control.Nonce != Guid.Empty && leaving.Nonce == control.Nonce &&
                    ((ICollection<KeyValuePair<string, ChildState>>)_children)
                        .Remove(new KeyValuePair<string, ChildState>(key, leaving)))
                {
                    leaving.Sender.Stop();
                }

                break;
        }
    }

    private async Task HandleChildAsync(ControlFrame control, IPEndPoint remote, CancellationToken ct)
    {
        // A JOIN without a fresh challenge cannot establish a connection.
        if (control.Kind == ControlKind.Join && control.Nonce == Guid.Empty)
        {
            return;
        }

        if (!IsCaster && (_maxChildren == 0 || Status.Parent is null))
        {
            await SendControlAsync(remote, ControlKind.Busy, ct, control.Nonce);

            return;
        }

        string key = remote.ToString();

        if (control.Kind == ControlKind.Ping &&
            (!_children.TryGetValue(key, out var known) || control.Nonce == Guid.Empty ||
             known.Nonce != control.Nonce))
        {
            return;
        }

        if (control.Kind == ControlKind.Join && !AllowJoin(remote.Address.ToString()))
        {
            return;
        }

        if (control.Kind == ControlKind.Join && _children.TryGetValue(key, out var active) &&
            active.Nonce != control.Nonce && DateTimeOffset.UtcNow - active.LastSeen < TimeSpan.FromSeconds(3))
        {
            return;
        }

        if (control.Depth <= _depth && control.Depth != byte.MaxValue)
        {
            return;
        }

        var accepted = TryRegisterChild(control, remote, key);

        await SendControlAsync(remote, accepted ? ControlKind.Accept : ControlKind.Busy, ct, control.Nonce,
            allowReferral: !accepted && control.Kind == ControlKind.Join);
    }

    private bool TryRegisterChild(ControlFrame control, IPEndPoint remote, string key)
    {
        // Only the receive loop admits children, but maintenance and send failures may remove them.
        if (!_children.ContainsKey(key) && _children.Count >= _admission.Limit)
        {
            return false;
        }

        RegisterChild(control, remote, key);

        return true;
    }

    private void RegisterChild(ControlFrame control, IPEndPoint remote, string key)
    {
        while (true)
        {
            if (_children.TryGetValue(key, out var existing))
            {
                if (existing.Nonce != control.Nonce)
                {
                    existing.Sender.ClearPending();
                }

                existing.LastSeen = DateTimeOffset.UtcNow;
                existing.Nonce = control.Nonce;
                break;
            }

            var sender = CreateOutboundQueue(remote, (queue, error) => RemoveUnhealthyChild(key, queue, error));

            if (_children.TryAdd(key, new ChildState(remote, control.Nonce, sender)))
            {
                break;
            }

            sender.Stop(); // A concurrent JOIN already registered this endpoint.
        }
    }

    private OutboundPeerQueue CreateOutboundQueue(IPEndPoint remote, Action<OutboundPeerQueue, SocketException> onUnhealthy)
        => new(
            async (packet, token) =>
            {
                await _socket.SendAsync(packet, remote, token);
            },
            bytesPerSecond: _maxOutboundBytesPerSecond,
            aggregateBudget: _aggregateBudget,
            callbacks: new OutboundPeerQueue.Callbacks(
                OnDrop: () => Interlocked.Increment(ref _outboundDroppedPackets),
                OnSendError: () => Interlocked.Increment(ref _outboundSendErrors),
                OnUnhealthy: onUnhealthy));

    private bool AllowJoin(string address)
    {
        var now = DateTimeOffset.UtcNow;

        if (_joinRates.Count > RadioNodeLimits.JoinTrackingThreshold)
        {
            _joinRates.Clear();
        }

        var state = _joinRates.AddOrUpdate(address, _ => (now, 1), (_, prior) =>
            now - prior.Start > RadioNodeLimits.JoinRateWindow
                ? (now, 1) : (prior.Start, prior.Count + 1));

        return state.Count <= RadioNodeLimits.JoinRequestsPerMinute;
    }

    private void HandleAccept(ControlFrame control, IPEndPoint remote)
    {
        lock (_stateLock)
        {
            if (_pendingEndpoint is null || !_pendingEndpoint.Equals(remote) ||
                _pendingNonce == Guid.Empty || control.Nonce != _pendingNonce)
            {
                return;
            }

            if (control.Depth >= byte.MaxValue - 1)
            {
                return;
            }

            // Parent failover must not reset the signed replay window. A strictly newer
            // signed origin epoch is required before the next sequence reset.
            _parent = remote;
            _parentNonce = control.Nonce;
            _upstream = control.Upstream;
            _depth = (byte)(control.Depth + 1);
            _lastParentSeen = DateTimeOffset.UtcNow;
            _lastAudioSeen = _lastParentSeen;
            _lastVerifiedAudioSeen = default;
            _candidates.SetParent(remote);

            if (control.Upstream is not null && _candidates.Add(control.Upstream))
            {
                _connectionRetries.NewCandidate();
            }

            _pendingAck?.TrySetResult(true);
        }

        Diagnostic?.Invoke($"Connected to {remote}, depth {_depth}.");
    }

    private void HandleBusy(ControlFrame control, IPEndPoint remote)
    {
        lock (_stateLock)
        {
            if (_pendingEndpoint?.Equals(remote) != true || _pendingNonce == Guid.Empty ||
                control.Nonce != _pendingNonce || _pendingAck is not { } pending || pending.Task.IsCompleted)
            {
                return;
            }

            // BUSY can carry one advisory alternative using the existing endpoint field.
            // Do not turn an unsolicited or replayed BUSY into an arbitrary UDP probe.
            if (control.Upstream is { } alternative && PeerReferral.IsEligible(alternative, remote) &&
                CanUseUpstream(alternative) && _candidates.Add(alternative, int.MaxValue - 1))
            {
                _connectionRetries.NewCandidate();
            }

            pending.TrySetResult(false);
        }
    }

    private async Task<bool> ConnectAsync(CancellationToken ct, bool bypassBackoff = false)
    {
        if (IsCaster)
        {
            return true;
        }

        // Serialize complete rounds, including the initial Join, so a timer tick
        // cannot race another attempt or schedule a false failure.
        await _connectLock.WaitAsync(ct);

        try
        {
            if (Status.Connected)
            {
                return true;
            }

            var now = DateTimeOffset.UtcNow;

            if (!bypassBackoff && !_connectionRetries.IsDue(now))
            {
                return false;
            }

            if (!bypassBackoff)
            {
                await RefreshUpstreamDnsAsync(ct);
            }

            var candidateVersion = _connectionRetries.CandidateVersion;
            var ordered = _candidates.OrderedSnapshot();

            foreach (var candidate in ordered)
            {
                // A concurrent refresh may evict or expire an entry after the snapshot.
                if (!_candidates.Contains(candidate) || !CanUseUpstream(candidate))
                {
                    continue;
                }

                if (await TryConnectPeerAsync(candidate, ct))
                {
                    _connectionRetries.Connected();

                    return true;
                }

                _candidates.CoolDown(candidate, RadioNodeLimits.FailedCandidateCooldown);
            }

            _connectionRetries.RecordFailure(DateTimeOffset.UtcNow, candidateVersion);

            return false;
        }
        finally
        {
            _connectLock.Release();
        }
    }

    private async Task<bool> TryConnectPeerAsync(IPEndPoint peer, CancellationToken ct)
    {
        if (!CanUseUpstream(peer))
        {
            return false;
        }

        var source = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        var nonce = new Guid(RandomNumberGenerator.GetBytes(16));

        lock (_stateLock)
        {
            _pendingEndpoint = peer;
            _pendingAck = source;
            _pendingNonce = nonce;
        }

        try
        {
            await SendControlAsync(peer, ControlKind.Join, ct, nonce);

            return await source.Task.WaitAsync(RadioNodeLimits.JoinTimeout, ct);
        }
        catch (TimeoutException)
        {
            return false;
        }
        catch (SocketException)
        {
            return false;
        }
        finally
        {
            lock (_stateLock)
            {
                _pendingEndpoint = null;
                _pendingAck = null;
                _pendingNonce = Guid.Empty;
            }
        }
    }

    private Task MaintenanceLoopAsync(CancellationToken ct)
        => RunMaintenanceLoopAsync(MaintenanceTickAsync, RadioNodeLimits.MaintenanceInterval,
            ReportMaintenanceError, ct);

    internal static async Task RunMaintenanceLoopAsync(Func<CancellationToken, Task> tick,
        TimeSpan interval, Action<SocketException> reportError, CancellationToken ct)
    {
        using var timer = new PeriodicTimer(interval);

        try
        {
            while (await timer.WaitForNextTickAsync(ct))
            {
                try
                {
                    await tick(ct);
                }
                catch (SocketException ex)
                {
                    if (ct.IsCancellationRequested)
                    {
                        return;
                    }

                    reportError(ex);
                    // A temporary route/adapter failure must not stop future maintenance ticks.
                }
            }
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            // Expected cancellation when maintenance stops.
        }
        catch (ObjectDisposedException) when (ct.IsCancellationRequested)
        {
            // Resources may already be disposed during shutdown.
        }
    }

    private async Task MaintenanceTickAsync(CancellationToken ct)
    {
        RemoveExpiredChildren();
        _admission.Observe(_children.Count, Interlocked.Read(ref _outboundDroppedPackets),
            Interlocked.Read(ref _outboundSendErrors));
        _candidates.Sweep();

        if (_acceptReverseUplink)
        {
            ExpireReverseSession();

            return; // Passive Relay: never JOIN the Caster or PING it.
        }

        if (IsCaster)
        {
            RefreshTrackMetadata();
            RefreshStationDescriptor();

            return;
        }

        // Start() must allow receiving and discovery before JoinAsync, but
        // a discovered route must not preempt the initial preferred endpoint.
        if (!_initialJoinCompleted)
        {
            return;
        }

        if (IsUpstreamStale())
        {
            MarkDisconnected();
        }

        if (!Status.Connected)
        {
            await ConnectAsync(ct);
        }
        else
        {
            await PingParentAsync(ct);
        }
    }

    private void ReportMaintenanceError(SocketException error)
    {
        var now = DateTimeOffset.UtcNow;

        if (now - _lastMaintenanceErrorNotice < TimeSpan.FromSeconds(10))
        {
            return;
        }

        _lastMaintenanceErrorNotice = now;
        Diagnostic?.Invoke($"Maintenance send failed: {error.SocketErrorCode}. Retrying.");
    }

    private bool IsUpstreamStale()
    {
        lock (_stateLock)
        {
            return _parent is not null &&
                DateTimeOffset.UtcNow - _lastAudioSeen > RadioNodeLimits.VerifiedAudioLifetime;
        }
    }

    private void MarkDisconnected()
    {
        lock (_stateLock)
        {
            if (_parent is null)
            {
                return;
            }

            var previous = _parent;
            var now = DateTimeOffset.UtcNow;

            _candidates.SetParent(null);
            _candidates.CoolDown(previous, RadioNodeLimits.LostParentCooldown);
            _connectionRetries.BeginOutage(now);
            _parent = null;
            _lastVerifiedAudioSeen = default;
            _parentNonce = Guid.Empty;
            _upstream = null;
            _depth = byte.MaxValue;
            Interlocked.Increment(ref _failovers);
            Diagnostic?.Invoke($"Upstream {previous} stalled. Searching for alternative peers.");
        }
    }

    private async Task PingParentAsync(CancellationToken ct)
    {
        IPEndPoint? parent;

        lock (_stateLock)
        {
            parent = _parent;
        }

        if (parent is not null)
        {
            await SendControlAsync(parent, ControlKind.Ping, ct);
        }
    }

    private void RemoveExpiredChildren()
    {
        foreach (var entry in _children)
        {
            if (DateTimeOffset.UtcNow - entry.Value.LastSeen > RadioNodeLimits.ChildLifetime &&
                ((ICollection<KeyValuePair<string, ChildState>>)_children).Remove(entry))
            {
                entry.Value.Sender.Stop();
            }
        }
    }

    private async Task SendControlAsync(IPEndPoint endpoint, ControlKind kind, CancellationToken ct,
        Guid nonce = default, bool allowReferral = false)
    {
        IPEndPoint? upstream;
        byte depth;

        lock (_stateLock)
        {
            upstream = _parent;
            depth = _depth;

            if (kind is ControlKind.Ping or ControlKind.Leave)
            {
                nonce = _parentNonce;
            }
        }

        var alternative = kind switch
        {
            ControlKind.Accept => upstream,
            ControlKind.Busy when allowReferral => SelectReferral(endpoint, upstream),
            _ => null
        };
        var frame = new ControlFrame(_stationId, kind, depth, alternative, nonce);
        var bytes = ControlWire.Encode(frame);

        await _socket.SendAsync(bytes, endpoint, ct);
    }

    private IPEndPoint? SelectReferral(IPEndPoint requester, IPEndPoint? upstream)
    {
        // Refer only known routes, never disclose an ordinary child's observed NAT endpoint.
        // The requester still performs its own nonce-bound JOIN and origin verification.
        var alternatives = _candidates.ReferralSnapshot().Where(candidate =>
            PeerReferral.IsEligible(candidate, requester) && !IsOwnEndpoint(candidate)).Take(8).ToArray();

        if (alternatives.Length > 0)
        {
            return alternatives[Random.Shared.Next(alternatives.Length)];
        }

        return upstream is not null && HasRecentVerifiedAudio && PeerReferral.IsEligible(upstream, requester)
            ? upstream : null;
    }

    private void Forward(ReadOnlyMemory<byte> packet)
    {
        // The broadcaster and the relay receive loop must never wait on a child send.
        // Each child has an independent eight-frame queue and token budget.
        foreach (var child in _children.Values)
        {
            child.Sender.TryEnqueue(packet);
        }

        // An authenticated Caster can also push the same origin-signed packet
        // toward one public Relay without affecting its direct listeners.
        Volatile.Read(ref _reverseOutbound)?.TryEnqueue(packet);
    }

    private void RemoveUnhealthyChild(string key, OutboundPeerQueue sender, SocketException error)
    {
        if (_children.TryGetValue(key, out var existing) &&
            ReferenceEquals(existing.Sender, sender) &&
            ((ICollection<KeyValuePair<string, ChildState>>)_children)
                .Remove(new KeyValuePair<string, ChildState>(key, existing)))
        {
            sender.Stop();
            Diagnostic?.Invoke($"Child {existing.Endpoint} removed after repeated UDP send errors: {error.SocketErrorCode}. It may reconnect.");
        }
    }

    public async ValueTask DisposeAsync()
    {
        _lifetime.Cancel();

        var reverseSender = Interlocked.Exchange(ref _reverseOutbound, null);

        reverseSender?.Stop();

        var senders = _children.Values.Select(child => child.Sender).ToArray();

        foreach (var sender in senders)
        {
            sender.Stop();
        }

        IPEndPoint? parent;

        lock (_stateLock)
        {
            parent = _parent;
        }

        if (parent is not null && !_acceptReverseUplink)
        {
            try
            {
                await SendControlAsync(parent, ControlKind.Leave, CancellationToken.None);
            }
            catch (SocketException)
            {
                // Leaving the parent is best-effort during shutdown.
            }
            catch (ObjectDisposedException)
            {
                // The socket may already be disposed during shutdown.
            }
        }

        // A borrowed Caster socket remains bound between broadcasts. ReceiveAsync
        // observes _lifetime cancellation. Wait for its loop before handing it back.
        if (_ownsSocket)
        {
            _socket.Dispose();
        }

        if (_receiveTask is not null)
        {
            await _receiveTask;
        }

        if (_maintenanceTask is not null)
        {
            await _maintenanceTask;
        }

        await Task.WhenAll(senders.Select(sender => sender.Completion));

        if (reverseSender is not null)
        {
            await reverseSender.Completion;
        }

        _verifier.Dispose();
        _connectLock.Dispose();
        _lifetime.Dispose();
    }
}
