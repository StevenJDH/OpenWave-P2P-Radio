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

using OpenWave.Network.Discovery;
using OpenWave.Network.Nodes;

namespace OpenWave.Network.Peers;

/// <summary>
/// Advisory capacity-weighted selection, with unknown/full endpoints retained as fallbacks.
/// </summary>
public static class PeerRouteSelection
{
    private static int Group(StationAnnouncement route, StationAnnouncement? preferred)
    {
        if (preferred is not null && DiscoveredStationGroup.SameEndpoint(route, preferred))
        {
            return 0;
        }

        return route.AvailableSlots switch
        {
            > 0 => 1,
            0 => 4,
            _ when route.Role == "caster" => 2,
            _ => 3
        };
    }

    // Exponential-race weighted sampling without replacement. Larger reported capacity
    // improves selection probability without deterministically funneling every client to one relay.
    private static (int Group, double Score) Rank(StationAnnouncement route, StationAnnouncement? preferred)
        => (Group(route, preferred), -Math.Log(Math.Max(double.Epsilon, Random.Shared.NextDouble())) /
            Math.Max(1, route.AvailableSlots ?? 1));

    public static IEnumerable<T> Order<T>(IEnumerable<T> routes, Func<T, StationAnnouncement> announcement,
        StationAnnouncement? preferred = null)
        => routes.OrderBy(item => Rank(announcement(item), preferred));

    /// <summary>
    /// Keep only the best k weighted draws while scanning a station's live leases.
    /// </summary>
    public static T[] Sample<T>(IEnumerable<T> routes, Func<T, StationAnnouncement> announcement, int limit)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(limit, 1);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(limit, RadioNodeLimits.MaximumUpstreamCandidates);

        // Negate the rank so the heap root is the worst retained draw.
        var heap = new PriorityQueue<T, (int Group, double Score)>();

        foreach (var route in routes)
        {
            var rank = Rank(announcement(route), null);
            var reversed = (-rank.Group, -rank.Score);

            if (heap.Count < limit)
            {
                heap.Enqueue(route, reversed);
            }
            else
            {
                heap.EnqueueDequeue(route, reversed);
            }
        }

        var result = new T[heap.Count];

        for (var i = result.Length - 1; i >= 0; i--)
        {
            result[i] = heap.Dequeue();
        }

        return result;
    }
}
