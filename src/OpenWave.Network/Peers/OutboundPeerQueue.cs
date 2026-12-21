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
using System.Threading.Channels;
using OpenWave.Network.Nodes;

namespace OpenWave.Network.Peers;

/// <summary>
/// One downstream peer's bounded, non-blocking LIVE audio send queue.
/// Old audio is dropped rather than delaying fresh audio or blocking other peers.
/// The byte budget counts UDP application payload, not IP/UDP framing overhead.
/// </summary>
internal sealed class OutboundPeerQueue
{
    public const int DefaultQueueCapacity = RadioNodeLimits.OutboundQueueCapacity; // At 20 ms/frame, up to 160 ms waiting.
    public const int DefaultBytesPerSecond = RadioNodeLimits.DefaultPeerBytesPerSecond;
    private static readonly TimeSpan DefaultMaxFrameAge = RadioNodeLimits.OutboundMaxFrameAge;

    private readonly Channel<QueuedFrame> _queue;
    private readonly Func<ReadOnlyMemory<byte>, CancellationToken, ValueTask> _send;
    private readonly Action _onDrop;
    private readonly Action _onSendError;
    private readonly Action<OutboundPeerQueue, SocketException> _onUnhealthy;
    private readonly CancellationTokenSource _stop = new();
    private readonly Lock _gate = new();
    private readonly int _bytesPerSecond;
    private readonly TimeSpan _maxFrameAge;
    private readonly TimeProvider _timeProvider;
    private readonly int _burstBytes;
    private readonly AggregateOutboundBudget? _aggregateBudget;
    private readonly Task _worker;
    private long _droppedPackets;
    private long _sendErrors;
    private bool _closed;

    private readonly record struct QueuedFrame(ReadOnlyMemory<byte> Bytes, long EnqueuedAt);

    internal readonly record struct Callbacks(Action? OnDrop = null, Action? OnSendError = null,
        Action<OutboundPeerQueue, SocketException>? OnUnhealthy = null);

    public OutboundPeerQueue(
        Func<ReadOnlyMemory<byte>, CancellationToken, ValueTask> send,
        int bytesPerSecond = DefaultBytesPerSecond,
        int queueCapacity = DefaultQueueCapacity,
        Callbacks callbacks = default,
        TimeSpan? maxFrameAge = null,
        TimeProvider? timeProvider = null,
        AggregateOutboundBudget? aggregateBudget = null)
    {
        ArgumentNullException.ThrowIfNull(send);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(bytesPerSecond);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(queueCapacity);

        if (maxFrameAge <= TimeSpan.Zero)
        {
            throw new ArgumentOutOfRangeException(nameof(maxFrameAge));
        }

        _send = send;
        _bytesPerSecond = bytesPerSecond;
        _maxFrameAge = maxFrameAge ?? DefaultMaxFrameAge;
        _timeProvider = timeProvider ?? TimeProvider.System;
        _aggregateBudget = aggregateBudget;
        _burstBytes = checked(bytesPerSecond * RadioNodeLimits.OutboundBurstSeconds);
        _onDrop = callbacks.OnDrop ?? (() =>
        {
            // No drop callback was supplied.
        });
        _onSendError = callbacks.OnSendError ?? (() =>
        {
            // No send-error callback was supplied.
        });
        _onUnhealthy = callbacks.OnUnhealthy ?? ((_, _) =>
        {
            // No unhealthy-peer callback was supplied.
        });
        _queue = Channel.CreateBounded<QueuedFrame>(new BoundedChannelOptions(queueCapacity)
        {
            FullMode = BoundedChannelFullMode.Wait,
            SingleReader = false, // An enqueuer may evict the oldest queued packet.
            SingleWriter = false,
            AllowSynchronousContinuations = false
        });
        _worker = RunAsync();
    }

    public long DroppedPackets => Interlocked.Read(ref _droppedPackets);
    public long SendErrors => Interlocked.Read(ref _sendErrors);
    public Task Completion => _worker;

    /// <summary>
    /// Never waits for a child's UDP send. Caller retains packet ownership.
    /// </summary>
    public bool TryEnqueue(ReadOnlyMemory<byte> packet)
    {
        lock (_gate)
        {
            if (_closed)
            {
                return false;
            }

            var frame = new QueuedFrame(packet, _timeProvider.GetTimestamp());

            if (_queue.Writer.TryWrite(frame))
            {
                return true;
            }

            if (_queue.Reader.TryRead(out _))
            {
                CountDrop(); // Prefer the newest audio.
            }

            if (_queue.Writer.TryWrite(frame))
            {
                return true;
            }

            CountDrop();

            return false;
        }
    }

    /// <summary>
    /// Remove queued audio from a previous child session without interrupting a send.
    /// </summary>
    public void ClearPending()
    {
        lock (_gate)
        {
            while (_queue.Reader.TryRead(out _))
            {
                CountDrop();
            }
        }
    }

    public void Stop()
    {
        lock (_gate)
        {
            if (_closed)
            {
                return;
            }

            _closed = true;
            _queue.Writer.TryComplete();
            _stop.Cancel();
        }
    }

    private void CountDrop()
    {
        Interlocked.Increment(ref _droppedPackets);
        _onDrop();
    }

    private bool TryConsumeBudget(QueuedFrame frame, ref double tokens, ref long lastRefill)
    {
        if (_timeProvider.GetElapsedTime(frame.EnqueuedAt) > _maxFrameAge)
        {
            return false;
        }

        var now = _timeProvider.GetTimestamp();
        var elapsed = _timeProvider.GetElapsedTime(lastRefill, now).TotalSeconds;

        lastRefill = now;
        tokens = Math.Min(_burstBytes, tokens + elapsed * _bytesPerSecond);

        if (frame.Bytes.Length > tokens || _aggregateBudget?.TryConsume(frame.Bytes.Length) == false)
        {
            return false;
        }

        tokens -= frame.Bytes.Length;

        return true;
    }

    private async Task RunAsync()
    {
        var tokens = (double)_burstBytes;
        var lastRefill = _timeProvider.GetTimestamp();
        var consecutiveErrors = 0;

        try
        {
            await foreach (var frame in _queue.Reader.ReadAllAsync(_stop.Token))
            {
                if (!TryConsumeBudget(frame, ref tokens, ref lastRefill))
                {
                    CountDrop();
                    continue;
                }

                try
                {
                    await _send(frame.Bytes, _stop.Token);
                    consecutiveErrors = 0;
                }
                catch (OperationCanceledException) when (_stop.IsCancellationRequested)
                {
                    break;
                }
                catch (SocketException ex)
                {
                    Interlocked.Increment(ref _sendErrors);
                    _onSendError();

                    if (++consecutiveErrors < 3)
                    {
                        continue;
                    }

                    Stop();
                    _onUnhealthy(this, ex);
                    break;
                }
                catch (ObjectDisposedException)
                {
                    Stop();
                    break;
                }
            }
        }
        catch (OperationCanceledException) when (_stop.IsCancellationRequested)
        {
            // Expected cancellation when stopping the outbound queue.
        }
        finally
        {
            // Only Stop and this worker access _stop. Keep the lock through teardown.
            lock (_gate)
            {
                _closed = true;
                _queue.Writer.TryComplete();
                _stop.Dispose();
            }
        }
    }
}
