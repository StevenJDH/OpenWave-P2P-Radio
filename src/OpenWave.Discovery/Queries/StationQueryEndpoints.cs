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

using OpenWave.Discovery.Infrastructure.Logging;
using OpenWave.Discovery.Stations;
using OpenWave.Network.Directory;

namespace OpenWave.Discovery.Queries;

internal static class StationQueryEndpoints
{
    internal static void MapStationQueries(this IEndpointRouteBuilder app, StationDirectory store)
    {
        app.MapGet("/stations", (HttpContext request) => ListStations(request, store));
        app.MapGet("/stations/browse", (HttpContext request) => BrowseStations(request, store));
        app.MapGet("/stations/lookup", (HttpContext request) => LookupStations(request, store));
    }

    private static IResult ListStations(HttpContext request, StationDirectory store)
    {
        if (!DirectoryListingQuery.TryParse(request.Request.Query, out var query))
        {
            return Results.BadRequest();
        }

        var details = DiscoveryRequestLogging.Details(request);

        details.QueryStation = query.Station;
        details.Continuation = query.After is not null;
        details.QueryLimit = query.Limit;

        var page = query.Sample
            ? store.ListCandidates(query.Station!, query.Limit, query.RelaysOnly, null, details)
            : store.ListPage(query.Station, query.After, query.Limit, null, details);

        details.Page = page;

        return Results.Json(page, NetworkJsonContext.Default.DirectoryPage);
    }

    private static IResult BrowseStations(HttpContext request, StationDirectory store)
    {
        if (!DirectoryBrowseQuery.TryBrowse(request.Request.Query, out var search, out var page, out var limit))
        {
            return Results.BadRequest();
        }

        var details = DiscoveryRequestLogging.Details(request);
        var result = store.Browse(search, page, limit, null, details, request.RequestAborted);

        if (result is null)
        {
            return Results.StatusCode(StatusCodes.Status429TooManyRequests);
        }

        details.StationPage = result;

        return Results.Json(result, NetworkJsonContext.Default.DirectoryStationPage);
    }

    private static IResult LookupStations(HttpContext request, StationDirectory store)
    {
        if (!DirectoryBrowseQuery.TryLookup(request.Request.Query, out var stations))
        {
            return Results.BadRequest();
        }

        var details = DiscoveryRequestLogging.Details(request);
        var result = store.Lookup(stations, null, details, request.RequestAborted);

        if (result is null)
        {
            return Results.StatusCode(StatusCodes.Status429TooManyRequests);
        }

        details.StationPage = result;

        return Results.Json(result, NetworkJsonContext.Default.DirectoryStationPage);
    }
}
