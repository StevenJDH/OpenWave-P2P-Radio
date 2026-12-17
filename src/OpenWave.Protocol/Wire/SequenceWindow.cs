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

namespace OpenWave.Protocol.Wire;

/// <summary>
/// Sliding 64-frame replay/duplicate window with uint wraparound semantics.
/// </summary>
public sealed class SequenceWindow
{
    private uint _latest;
    private ulong _seen;
    private bool _started;

    /// <summary>
    /// Reset only after confirming a new upstream session. A restarted broadcaster
    /// begins its packet sequence at zero, while its persistent identity remains unchanged.
    /// </summary>
    public void Reset()
    {
        _latest = 0;
        _seen = 0;
        _started = false;
    }

    /// <summary>
    /// Non-mutating duplicate/stale check for pre-verification filtering.
    /// </summary>
    public bool WouldAccept(uint sequence)
    {
        if (!_started)
        {
            return true;
        }

        var delta = unchecked((int)(sequence - _latest));

        if (delta > 0)
        {
            return true;
        }

        var age = -(long)delta;

        return age < 64 && (_seen & (1UL << (int)age)) == 0;
    }

    public bool Accept(uint sequence)
    {
        if (!_started)
        {
            _started = true;
            _latest = sequence;
            _seen = 1;

            return true;
        }

        var delta = unchecked((int)(sequence - _latest));

        if (delta > 0)
        {
            _seen = delta >= 64 ? 1UL : (_seen << delta) | 1UL;
            _latest = sequence;

            return true;
        }

        var age = -(long)delta;

        if (age >= 64)
        {
            return false;
        }

        var mask = 1UL << (int)age;

        if ((_seen & mask) != 0)
        {
            return false;
        }

        _seen |= mask;

        return true;
    }
}
