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

using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using Microsoft.AspNetCore.Http;
using OpenWave.Network.Directory;
using OpenWave.Network.Nodes;

namespace OpenWave.Discovery.Queries;

/// <summary>
/// Validates decoded listing parameters after read admission and before directory work.
/// </summary>
internal sealed record DirectoryListingQuery(string? Station, string? After, int Limit, bool Sample, bool RelaysOnly)
{
    private static readonly string[] ParameterNames = ["station", "after", "limit", "sample", "relaysOnly"];

    internal static bool TryParse(IQueryCollection parameters, [NotNullWhen(true)] out DirectoryListingQuery? query)
    {
        query = null;

        // ASP.NET Core's decoded query collection combines case-insensitive names.
        // Reject repeated recognized parameters rather than accepting an arbitrary value.
        if (ParameterNames.Any(name => parameters[name].Count > 1))
        {
            return false;
        }

        string station = parameters["station"].ToString();
        string after = parameters["after"].ToString();

        if (!IsValidFilter(station, after))
        {
            return false;
        }

        if (!TryReadBoolean(parameters, "sample", out var sample) ||
            !TryReadBoolean(parameters, "relaysOnly", out var relaysOnly))
        {
            return false;
        }

        if (!IsValidMode(station, after, sample, relaysOnly))
        {
            return false;
        }

        var maximum = sample ? RadioNodeLimits.MaximumUpstreamCandidates : DirectoryQuerySyntax.MaximumPageSize;

        if (!TryReadLimit(parameters, maximum, out var limit))
        {
            return false;
        }

        query = new(station.Length == 0 ? null : station, after.Length == 0 ? null : after, limit, sample, relaysOnly);

        return true;
    }

    private static bool IsValidFilter(string station, string after)
        => (station.Length == 0 || DirectoryQuerySyntax.IsStationFingerprint(station)) &&
            (after.Length == 0 || DirectoryQuerySyntax.IsCursor(after));

    private static bool IsValidMode(string station, string after, bool sample, bool relaysOnly)
        => (!sample || (station.Length != 0 && after.Length == 0)) && (!relaysOnly || sample);

    private static bool TryReadBoolean(IQueryCollection parameters, string name, out bool value)
    {
        value = false;

        if (!parameters.TryGetValue(name, out var values))
        {
            return true;
        }

        if (values.Count != 1)
        {
            return false;
        }

        value = string.Equals(values[0], "true", StringComparison.OrdinalIgnoreCase);

        return value || string.Equals(values[0], "false", StringComparison.OrdinalIgnoreCase);
    }

    private static bool TryReadLimit(IQueryCollection parameters, int maximum, out int limit)
    {
        limit = maximum;

        if (!parameters.TryGetValue("limit", out var values))
        {
            return true;
        }

        // Require ASCII decimal digits. Numeric parsers may accept trailing NULs.
        return values.Count == 1 && values[0] is { Length: > 0 } text &&
            text.All(character => character is >= '0' and <= '9') &&
            int.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out limit) &&
            limit >= 1 && limit <= maximum;
    }
}
