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

using OpenWave.Network.Nodes;

namespace OpenWave.Network.Peers;

/// <summary>
/// One monotonic token bucket shared by every forwarded datagram sender in a node.
/// </summary>
internal sealed class AggregateOutboundBudget
{
    private readonly Lock _gate = new();
    private readonly TimeProvider _clock;
    private readonly double _burst;
    private double _tokens;
    private long _lastRefill;
    private long _droppedPackets;

    internal AggregateOutboundBudget(int bytesPerSecond, TimeProvider? timeProvider = null)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(bytesPerSecond);
        BytesPerSecond = bytesPerSecond;
        _clock = timeProvider ?? TimeProvider.System;
        _burst = (double)bytesPerSecond * RadioNodeLimits.OutboundBurstSeconds;
        _tokens = _burst;
        _lastRefill = _clock.GetTimestamp();
    }

    internal int BytesPerSecond { get; }
    internal long DroppedPackets => Interlocked.Read(ref _droppedPackets);

    // Count the real IPv4/UDP framing as well as the signed application payload.
    // There is no waiting for tokens: expired audio must never be replayed later.
    internal bool TryConsume(int payloadBytes)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(payloadBytes);

        lock (_gate)
        {
            var now = _clock.GetTimestamp();

            _tokens = Math.Min(_burst, _tokens + _clock.GetElapsedTime(_lastRefill, now).TotalSeconds * BytesPerSecond);
            _lastRefill = now;

            var cost = (long)payloadBytes + RadioNodeLimits.Ipv4UdpHeaderBytes;

            if (_tokens >= cost)
            {
                _tokens -= cost;

                return true;
            }

            Interlocked.Increment(ref _droppedPackets);

            return false;
        }
    }
}
