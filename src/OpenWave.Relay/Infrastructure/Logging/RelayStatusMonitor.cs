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

namespace OpenWave.Relay.Infrastructure.Logging;

/// <summary>
/// Reports transitions from sampled network state, without parsing diagnostic strings.
/// </summary>
internal sealed class RelayStatusMonitor(RelayLog log, bool reverseUplink)
{
    private string? _parent;
    private bool _ready;
    private string? _name;
    private bool _recast;
    private bool _verifiedName;

    internal void Observe(PeerStatus status, bool ready, StationAnnouncement announcement)
    {
        if (!string.Equals(_parent, status.Parent, StringComparison.Ordinal))
        {
            log.ParentChanged(_parent, status.Parent, reverseUplink);
            _parent = status.Parent;
        }

        if (ready)
        {
            ObserveAudio(announcement);
        }
        else if (_ready)
        {
            log.AudioStale();
        }

        _ready = ready;
    }

    private void ObserveAudio(StationAnnouncement announcement)
    {
        string name = announcement.Descriptor?.Name ?? announcement.Name;
        var verified = announcement.Descriptor is not null;

        if (!_ready || _name != name || _recast != announcement.IsRecast || _verifiedName != verified)
        {
            log.VerifiedAudio(name, announcement.IsRecast, verified, !_ready);
        }

        _name = name;
        _recast = announcement.IsRecast;
        _verifiedName = verified;
    }
}
