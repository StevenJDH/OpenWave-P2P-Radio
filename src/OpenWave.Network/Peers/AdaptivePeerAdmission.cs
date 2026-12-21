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
/// Bounds new child admission in response to local queue drops and send errors.
/// The maintenance loop is the only writer. JOIN handling reads the published limit.
/// Existing children are never evicted by this policy.
/// </summary>
internal sealed class AdaptivePeerAdmission
{
    private readonly int _ceiling;
    private int _limit;
    private long _lastDrops;
    private long _lastErrors;
    private int _cleanSamples;

    internal AdaptivePeerAdmission(int ceiling)
    {
        _ceiling = ceiling;
        _limit = ceiling;
    }

    internal int Limit => Volatile.Read(ref _limit);

    internal void Observe(int children, long drops, long errors)
    {
        var pressured = drops > _lastDrops || errors > _lastErrors;

        _lastDrops = drops;
        _lastErrors = errors;

        if (pressured)
        {
            _cleanSamples = 0;
            // Stop admitting new peers while this population is showing pressure.
            Volatile.Write(ref _limit, Math.Min(Limit, Math.Max(0, children - 1)));

            return;
        }

        if (Limit == _ceiling)
        {
            return;
        }

        if (++_cleanSamples < RadioNodeLimits.AdmissionRecoverySamples)
        {
            return;
        }

        _cleanSamples = 0;
        // Probe admission capacity gradually, never change the configured ceiling.
        Volatile.Write(ref _limit, Math.Min(_ceiling, Limit + Math.Max(1, _ceiling / 8)));
    }
}
