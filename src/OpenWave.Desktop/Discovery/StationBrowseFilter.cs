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

using OpenWave.Network.Directory;
using OpenWave.Network.Discovery;

namespace OpenWave.Desktop.Discovery;

/// <summary>
/// Searches and pages station identities without splitting their endpoint groups.
/// </summary>
public static class StationBrowseFilter
{
    public static StationBrowsePage GetPage(IEnumerable<DiscoveredStationGroup> stations,
        string? searchText, int pageNumber, int pageSize)
    {
        ArgumentNullException.ThrowIfNull(stations);

        string query = searchText?.Trim() ?? string.Empty;
        var matching = stations.Where(station => Matches(station, query))
            .OrderBy(station => station.Name, StringComparer.OrdinalIgnoreCase)
            .ThenBy(station => station.StationId)
            .ThenBy(station => station.PublicKey, StringComparer.Ordinal)
            .ToArray();

        return CreatePage(matching, pageNumber, pageSize);
    }

    /// <summary>
    /// Page an ordered directory snapshot without filtering or reordering cached groups.
    /// </summary>
    public static StationBrowsePage GetCachedPage(
        IEnumerable<DiscoveredStationGroup> stations,
        int pageNumber,
        int pageSize)
        => CreatePage([.. stations], pageNumber, pageSize);

    private static StationBrowsePage CreatePage(DiscoveredStationGroup[] matching, int pageNumber, int pageSize)
    {
        if (pageSize is not (10 or 25 or 50))
        {
            throw new ArgumentOutOfRangeException(nameof(pageSize));
        }

        var pageCount = Math.Max(1, (matching.Length + pageSize - 1) / pageSize);
        var currentPage = Math.Clamp(pageNumber, 1, pageCount);
        var items = matching.Skip((currentPage - 1) * pageSize).Take(pageSize).ToArray();

        return new StationBrowsePage(items, matching.Length, currentPage, pageCount, pageSize);
    }

    private static bool Matches(DiscoveredStationGroup station, string query)
    {
        return StationSearch.MatchesIdentity(station.Name, station.StationId, query) ||
            station.Endpoints.Any(endpoint => StationSearch.MatchesEndpoint(endpoint, query));
    }
}

public sealed record StationBrowsePage(IReadOnlyList<DiscoveredStationGroup> Stations,
    int TotalCount, int PageNumber, int PageCount, int PageSize)
{
    public int FirstItem => TotalCount == 0 ? 0 : (PageNumber - 1) * PageSize + 1;
    public int LastItem => Math.Min(PageNumber * PageSize, TotalCount);
}
