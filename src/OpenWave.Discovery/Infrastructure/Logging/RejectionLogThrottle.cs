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

using OpenWave.Discovery.Registration;

namespace OpenWave.Discovery.Infrastructure.Logging;

/// <summary>
/// Bounded by fixed HTTP rejection codes and admission reasons, never by client input.
/// </summary>
internal sealed class RejectionLogThrottle
{
    private static readonly TimeSpan Interval = TimeSpan.FromSeconds(10);
    private readonly Lock _gate = new();
    private readonly Dictionary<(int Status, DirectoryAdmissionRejection Reason), (DateTimeOffset Last, int Suppressed)> _buckets = new();

    internal bool TryLog(int status, DirectoryAdmissionRejection reason, DateTimeOffset now, out int suppressed)
    {
        lock (_gate)
        {
            var key = (status, reason);

            _buckets.TryGetValue(key, out var previous);

            if (now >= previous.Last && now - previous.Last < Interval)
            {
                _buckets[key] = (previous.Last, previous.Suppressed == int.MaxValue ? int.MaxValue : previous.Suppressed + 1);
                suppressed = 0;

                return false;
            }

            suppressed = previous.Suppressed;
            _buckets[key] = (now, 0);

            return true;
        }
    }
}
