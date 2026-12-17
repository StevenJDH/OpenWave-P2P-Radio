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
using OpenWave.Protocol.Identity;

namespace OpenWave.Network.Discovery;

public sealed record StationAnnouncement(Guid StationId, string Name, string Host,
    int Port, string PublicKey, bool IsRecast, string Role)
{
    public StationDescriptor? Descriptor { get; init; }

    /// <summary>
    /// Publisher-reported direct admission slots, where null means unknown.
    /// </summary>
    public int? AvailableSlots { get; init; }

    public StationInvite ToInvite() => new(StationId, Host, Port, PublicKey);

    public bool IsValid() => Name is { Length: > 0 and <= 80 } &&
        (Role is "caster" or "relay") && ToInvite().IsValid() &&
        (AvailableSlots is null or ( >= 0 and <= RadioNodeLimits.MaximumDownstreamPeers)) &&
        (Descriptor is null || Descriptor.Verify(StationId, PublicKey));
}
