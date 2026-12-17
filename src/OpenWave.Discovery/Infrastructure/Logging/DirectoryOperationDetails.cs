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

using OpenWave.Discovery.Stations;
using OpenWave.Network.Directory;
using OpenWave.Network.Discovery;

namespace OpenWave.Discovery.Infrastructure.Logging;

internal enum DirectoryAdmissionRejection
{
    None, ClientRate, GlobalRate, ClientCapacity, PublisherRate, PublisherCapacity,
    ChallengeCapacity, EntryCapacity, PublisherEntryCapacity,
    QueryClientRate, QueryGlobalRate, QueryClientCapacity, BrowseConcurrency
}

// Request-local observations contain only public, validated identities and immutable lease snapshots.
// Capture them under the same lock as the mutation, but never perform logging under that lock.
internal sealed record DirectoryLogIdentity(Guid StationId, string Role, string PublisherFingerprint, Guid EndpointId);

internal sealed record DirectoryLeaseSnapshot(DirectoryLogIdentity Identity, StationAnnouncement Announcement);

internal sealed record DirectoryExpiration(DirectoryLeaseSnapshot Lease, bool ClockMovedBackwards);

internal sealed class DirectoryOperationDetails
{
    internal DirectoryLogIdentity? Identity { get; set; }
    internal bool Authenticated { get; set; }
    internal DirectoryRegistrationResult? Result { get; set; }
    internal DirectoryAdmissionRejection Rejection { get; set; }
    internal DirectoryLeaseSnapshot? Previous { get; set; }
    internal DirectoryLeaseSnapshot? Current { get; set; }
    internal List<DirectoryExpiration>? Expirations { get; private set; }
    internal DirectoryPage? Page { get; set; }
    internal DirectoryStationPage? StationPage { get; set; }
    internal string? QueryStation { get; set; }
    internal bool Continuation { get; set; }
    internal int QueryLimit { get; set; }

    internal void SetIdentity(DirectoryRegistrationOwner owner, string publisher)
        => Identity = new(owner.StationId, owner.Role, publisher, owner.EndpointId);

    internal void AddExpiration(DirectoryLeaseSnapshot lease, bool clockMovedBackwards)
        => (Expirations ??= []).Add(new(lease, clockMovedBackwards));
}
