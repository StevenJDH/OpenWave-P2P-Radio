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
using OpenWave.Network.Discovery;
using OpenWave.Network.Peers;
using OpenWave.Network.Transport;

namespace OpenWave.Network.Nodes;

public sealed partial class RadioNode
{
    /// <summary>
    /// Imports matching routes from a manual search without replacing the current upstream
    /// or modifying the background directory sample. Returns the number of newly admitted routes.
    /// </summary>
    public async Task<int> AddDiscoveredCandidatesAsync(IEnumerable<StationAnnouncement> announcements,
        CancellationToken ct, Action<string>? diagnostic = null)
    {
        ct.ThrowIfCancellationRequested();

        if (IsCaster || _acceptReverseUplink)
        {
            return 0;
        }

        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(ct, _lifetime.Token);

        deadline.CancelAfter(RadioNodeLimits.CandidateQueryTimeout);

        // Sample before resolving DNS: unrelated stations and excess results cannot
        // cause an unbounded series of hostname lookups. Keep the existing route ranking.
        var matching = announcements.Where(MatchesDiscoveredStation).DistinctBy(item => item.ToInvite());
        var candidates = PeerRouteSelection.Sample(matching, static item => item, RadioNodeLimits.MaximumUpstreamCandidates);
        var added = 0;

        try
        {
            foreach (var candidate in candidates)
            {
                deadline.Token.ThrowIfCancellationRequested();
                RememberUpstreamHostname(candidate.Host, candidate.Port);

                var endpoint = await ResolveDiscoveredEndpointAsync(candidate, deadline.Token, diagnostic);

                deadline.Token.ThrowIfCancellationRequested();

                if (endpoint is null || !CanUseUpstream(endpoint) || !_candidates.AddDiscovered(endpoint))
                {
                    continue;
                }

                added++;
                _connectionRetries.NewCandidate();
            }
        }
        catch (OperationCanceledException) when (deadline.IsCancellationRequested &&
            !ct.IsCancellationRequested && !_lifetime.IsCancellationRequested)
        {
            diagnostic?.Invoke("Manual discovery candidate resolution timed out. Keeping routes already imported.");
        }

        return added;
    }

    private bool MatchesDiscoveredStation(StationAnnouncement announcement)
        => announcement.StationId == _stationId && announcement.PublicKey == _stationPublicKey && announcement.IsValid();

    private static async Task<IPEndPoint?> ResolveDiscoveredEndpointAsync(StationAnnouncement candidate,
        CancellationToken ct, Action<string>? diagnostic)
    {
        try
        {
            return await NetworkAddresses.ResolveAsync(candidate.Host, candidate.Port, ct);
        }
        catch (Exception ex) when (ex is SocketException or ArgumentException or InvalidOperationException)
        {
            // A failed resolution must not discard other valid candidates or report a
            // connection-health error for the user's manual discovery operation.
            diagnostic?.Invoke($"Skipping unresolved discovered endpoint {candidate.Host}: {ex.Message}");

            return null;
        }
    }
}
