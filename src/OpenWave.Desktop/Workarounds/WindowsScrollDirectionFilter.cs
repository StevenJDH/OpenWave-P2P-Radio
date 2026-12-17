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

namespace OpenWave.Desktop.Workarounds;

// Pure decision logic. Timestamps are monotonic milliseconds, not wall-clock times.
internal sealed class WindowsScrollDirectionFilter
{
    internal const int ConfirmationMilliseconds = 50;
    private const int BurstGapMilliseconds = 75;
    private const int MinimumSamples = 2;
    private const int MinimumFractionalSamples = 2;

    private int _direction;
    private int _samples;
    private int _fractionalSamples;
    private long _lastSample;
    private long? _pendingSince;

    internal enum Decision
    {
        Pass, Defer, DiscardPending, ReplayPending
    }

    internal Decision Observe(int direction, bool fractional, bool atTop, bool atBottom, long now)
    {
        var atBoundary = _direction > 0 ? atTop : atBottom;

        if (_pendingSince is { } pendingSince)
        {
            var discard = direction == _direction && atBoundary &&
                now - pendingSince <= ConfirmationMilliseconds;

            _pendingSince = null;

            if (!discard)
            {
                Reset();
            }

            Record(direction, fractional, now);

            return discard ? Decision.DiscardPending : Decision.ReplayPending;
        }

        // A conventional mouse wheel has integral deltas. Require evidence of a rapid
        // high-resolution burst before deferring the first reversal at its boundary.
        if (direction != _direction && _samples >= MinimumSamples &&
            _fractionalSamples >= MinimumFractionalSamples && atBoundary &&
            now - _lastSample <= ConfirmationMilliseconds)
        {
            _pendingSince = now;

            return Decision.Defer;
        }

        Record(direction, fractional, now);

        return Decision.Pass;
    }

    internal void Reset()
    {
        _direction = 0;
        _samples = 0;
        _fractionalSamples = 0;
        _lastSample = 0;
        _pendingSince = null;
    }

    private void Record(int direction, bool fractional, long now)
    {
        if (direction != _direction || now - _lastSample > BurstGapMilliseconds)
        {
            _samples = 0;
            _fractionalSamples = 0;
        }

        _direction = direction;
        _lastSample = now;
        _samples = Math.Min(_samples + 1, MinimumSamples);

        if (fractional)
        {
            _fractionalSamples = Math.Min(_fractionalSamples + 1, MinimumFractionalSamples);
        }
    }
}
