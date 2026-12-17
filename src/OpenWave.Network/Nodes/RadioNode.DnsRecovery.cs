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
using OpenWave.Network.Peers;
using OpenWave.Network.Transport;

namespace OpenWave.Network.Nodes;

public sealed partial class RadioNode
{
    internal void RememberUpstreamHostname(string host, int port, int priority = int.MaxValue, bool retain = false)
    {
        if (!IsCaster && !_acceptReverseUplink)
        {
            _dnsRecovery.Remember(host, port, priority, retain);
        }
    }

    private async Task<IPEndPoint?> ResolveUpstreamCandidateAsync(string host, int port, int priority,
        bool retain, CancellationToken ct)
    {
        if (!UpstreamDnsRecovery.IsHostname(host))
        {
            return await NetworkAddresses.ResolveAsync(host, port, ct);
        }

        // Record even an initially unavailable name, so JoinAsync can finish and
        // the ordinary maintenance retry loop can recover without a fresh invitation.
        ct.ThrowIfCancellationRequested();
        RememberUpstreamHostname(host, port, priority, retain);

        var endpoint = await _dnsRecovery.ResolveInitialAsync(host, port, ct);

        if (endpoint is null)
        {
            Diagnostic?.Invoke($"Unable to resolve upstream hostname {host}.");
        }

        return endpoint;
    }

    private async Task RefreshUpstreamDnsAsync(CancellationToken ct)
    {
        foreach (var (endpoint, priority) in await _dnsRecovery.RefreshAsync(ct))
        {
            ct.ThrowIfCancellationRequested();

            if (CanUseUpstream(endpoint) && _candidates.AddDnsResolved(endpoint, priority))
            {
                _connectionRetries.NewCandidate();
            }
        }
    }
}
