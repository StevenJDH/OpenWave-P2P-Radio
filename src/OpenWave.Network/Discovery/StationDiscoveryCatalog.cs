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

using OpenWave.Network.Peers;

namespace OpenWave.Network.Discovery;

/// <summary>
/// Groups advertisements of the same signed-audio station without losing relay routes.
/// </summary>
public sealed class StationDiscoveryCatalog
{
    private readonly List<DiscoveredStationGroup> _stations = [];

    public IReadOnlyList<DiscoveredStationGroup> Stations => _stations;

    public void Clear() => _stations.Clear();

    public (DiscoveredStationGroup Group, bool Changed) Add(StationAnnouncement announcement)
    {
        if (!announcement.IsValid())
        {
            throw new ArgumentException("Invalid station announcement.", nameof(announcement));
        }

        var group = _stations.FirstOrDefault(item =>
            item.StationId == announcement.StationId && item.PublicKey == announcement.PublicKey);

        if (group is null)
        {
            group = new DiscoveredStationGroup(announcement.StationId, announcement.PublicKey);
            _stations.Add(group);
        }

        return (group, group.AddOrUpdate(announcement));
    }
}

public sealed class DiscoveredStationGroup(Guid stationId, string publicKey)
{
    private readonly List<StationAnnouncement> _endpoints = [];
    private StationDescriptor? _descriptor;

    public Guid StationId { get; } = stationId;
    public string PublicKey { get; } = publicKey;
    public string ReportedName => _endpoints.Count == 0 ? string.Empty :
        (_endpoints.FirstOrDefault(endpoint => endpoint.Role == "caster") ?? _endpoints[0]).Name;
    public string Name => _descriptor?.Name ?? (ReportedName.Length == 0 || ReportedName.EndsWith(" (unverified)", StringComparison.Ordinal)
        ? ReportedName : $"{ReportedName} (unverified)");
    public IReadOnlyList<StationAnnouncement> Endpoints => _endpoints;

    internal bool AddOrUpdate(StationAnnouncement endpoint)
    {
        var metadataChanged = UpdateDescriptor(endpoint.Descriptor);
        var index = _endpoints.FindIndex(existing => SameEndpoint(existing, endpoint));

        if (index < 0)
        {
            _endpoints.Add(endpoint);

            return true;
        }

        // An independent relay cannot replace the Caster's route in the grouped view.
        if (_endpoints[index].Role == "caster" && endpoint.Role == "relay" ||
            _endpoints[index] == endpoint)
        {
            return metadataChanged;
        }

        _endpoints[index] = endpoint;

        return true;
    }

    private bool UpdateDescriptor(StationDescriptor? descriptor)
    {
        // Add already validated the origin signature. Retain the newest descriptor
        // for the lifetime of this catalog, even if a stale endpoint is seen later.
        if (descriptor is null || (_descriptor is { } previous && descriptor.Revision <= previous.Revision))
        {
            return false;
        }

        _descriptor = descriptor;

        return true;
    }

    public StationAnnouncement[] OrderedEndpoints(StationAnnouncement? preferred)
        => PeerRouteSelection.Order(_endpoints, endpoint => endpoint, preferred).ToArray();

    public static bool SameEndpoint(StationAnnouncement left, StationAnnouncement right)
        => left.Port == right.Port && string.Equals(left.Host, right.Host, StringComparison.OrdinalIgnoreCase);
}
