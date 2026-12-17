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

using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using OpenWave.Discovery.Infrastructure.Logging;
using OpenWave.Discovery.Stations;

namespace OpenWave.Discovery.Queries;

/// <summary>
/// Independent read admission, after trusted forwarding and before endpoint binding.
/// </summary>
internal static class DirectoryQueryAdmission
{
    internal static Task InvokeAsync(HttpContext context, RequestDelegate next, StationDirectory store)
    {
        if (HttpMethods.IsGet(context.Request.Method) &&
            (context.GetEndpoint() as RouteEndpoint)?.RoutePattern.RawText is ("/stations" or "/stations/browse" or "/stations/lookup") &&
            !store.MayQuery(context.Connection.RemoteIpAddress?.ToString() ?? "unknown",
                DiscoveryRequestLogging.Details(context)))
        {
            context.Response.StatusCode = StatusCodes.Status429TooManyRequests;

            return Task.CompletedTask;
        }

        return next(context);
    }
}
