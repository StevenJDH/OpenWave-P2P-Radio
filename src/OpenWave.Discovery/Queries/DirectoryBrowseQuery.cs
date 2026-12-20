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

using System.Globalization;
using Microsoft.AspNetCore.Http;
using OpenWave.Network.Directory;

namespace OpenWave.Discovery.Queries;

internal static class DirectoryBrowseQuery
{
    internal static bool TryBrowse(IQueryCollection parameters, out string search, out int page, out int limit)
    {
        search = parameters["search"].ToString();
        page = 1;
        limit = DirectoryBrowseLimits.MaximumGroups;

        if (parameters.Keys.Any(key => !IsBrowseParameter(key)) || parameters["search"].Count > 1 ||
            !DirectoryBrowseLimits.IsSearchValid(search))
        {
            return false;
        }

        search = search.Trim();

        return ReadNumber(parameters, "page", DirectoryBrowseLimits.MaximumPageNumber, ref page) &&
            ReadNumber(parameters, "limit", DirectoryBrowseLimits.MaximumGroups, ref limit);
    }

    internal static bool TryLookup(IQueryCollection parameters, out string[] stations)
    {
        stations = [];

        if (parameters.Count != 1 || parameters["stations"].Count != 1)
        {
            return false;
        }

        string raw = parameters["stations"].ToString();

        if (raw.Length > DirectoryBrowseLimits.MaximumLookupStations * 65 - 1)
        {
            return false;
        }

        stations = raw.Split(',');

        return stations.Length <= DirectoryBrowseLimits.MaximumLookupStations &&
            stations.All(DirectoryQuerySyntax.IsStationFingerprint) &&
            stations.Distinct(StringComparer.Ordinal).Count() == stations.Length;
    }

    private static bool IsBrowseParameter(string key)
        => key.Equals("search", StringComparison.OrdinalIgnoreCase) ||
            key.Equals("page", StringComparison.OrdinalIgnoreCase) || key.Equals("limit", StringComparison.OrdinalIgnoreCase);

    private static bool ReadNumber(IQueryCollection parameters, string name, int maximum, ref int result)
    {
        if (!parameters.TryGetValue(name, out var values))
        {
            return true;
        }

        return values.Count == 1 && values[0] is { Length: > 0 } text &&
            text.All(c => c is >= '0' and <= '9') && int.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out result) &&
            result >= 1 && result <= maximum;
    }
}
