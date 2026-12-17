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
/// Bounds ECDSA verification per RadioNode. Normal 50fps Opus streams use less than half
/// the default steady-state allowance, but bursts up to 240 frames are tolerated.
/// </summary>
public sealed class VerificationBudget
{
    private readonly TimeProvider _clock;
    private readonly int _perSecond;
    private readonly int _capacity;
    private long _lastTimestamp;
    private double _tokens;

    public VerificationBudget(int perSecond = RadioNodeLimits.AudioVerificationsPerSecond,
        int capacity = RadioNodeLimits.AudioVerificationCapacity, TimeProvider? clock = null)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(perSecond);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(capacity);
        _clock = clock ?? TimeProvider.System;
        _perSecond = perSecond;
        _capacity = capacity;
        _tokens = capacity;
        _lastTimestamp = _clock.GetTimestamp();
    }

    /// <summary>
    /// Single-consumer use from RadioNode's sequential UDP receive loop.
    /// </summary>
    public bool TryConsume()
    {
        var now = _clock.GetTimestamp();
        var elapsed = Math.Max(0, _clock.GetElapsedTime(_lastTimestamp, now).TotalSeconds);

        _lastTimestamp = now;
        _tokens = Math.Min(_capacity, _tokens + elapsed * _perSecond);

        if (_tokens < 1)
        {
            return false;
        }

        _tokens--;

        return true;
    }
}
