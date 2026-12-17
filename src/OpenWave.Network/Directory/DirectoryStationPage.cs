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

namespace OpenWave.Network.Directory;

/// <summary>
/// Bounded station-group browsing and exact multi-station retrieval.
/// </summary>
public sealed record DirectoryStationGroup(string Fingerprint, DirectoryListing[] Items, bool HasMoreEndpoints);
public sealed record DirectoryStationPage(
    DirectoryStationGroup[] Stations,
    int TotalCount,
    int PageNumber,
    int PageSize);

public static class DirectoryBrowseLimits
{
    public const int MaximumSearchLength = 256;
    public const int MaximumGroups = 50;
    public const int MaximumEndpointsPerGroup = 32;
    public const int MaximumLookupStations = 16;
    public const int MaximumPageNumber = 1000000;
    public const int MaximumConcurrentGroupedReads = 2;
    public const int MaximumResponseBytes = 8 * 1024 * 1024;

    public static bool IsSearchValid(string value)
        => value.Length <= MaximumSearchLength && !value.Any(char.IsControl);
}

/// <summary>
/// Shared text matching rules for LAN and directory station groups.
/// </summary>
public static class StationSearch
{
    public static bool MatchesIdentity(string name, Guid stationId, string query)
        => query.Length == 0 || name.Contains(query, StringComparison.OrdinalIgnoreCase) ||
            stationId.ToString("D").Contains(query, StringComparison.OrdinalIgnoreCase) ||
            stationId.ToString("N").Contains(query, StringComparison.OrdinalIgnoreCase);

    public static bool MatchesEndpoint(StationAnnouncement endpoint, string query)
        => endpoint.Host.Contains(query, StringComparison.OrdinalIgnoreCase) ||
            $"{endpoint.Host}:{endpoint.Port}".Contains(query, StringComparison.OrdinalIgnoreCase);
}
