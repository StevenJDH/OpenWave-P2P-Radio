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

using OpenWave.Discovery.Infrastructure;
using OpenWave.Discovery.Infrastructure.Logging;
using OpenWave.Discovery.Stations;
using OpenWave.Network.Directory;

namespace OpenWave.Discovery.Registration;

internal static class StationRegistrationEndpoints
{
    internal static void MapStationRegistration(this IEndpointRouteBuilder app, StationDirectory store)
    {
        app.MapPost("/stations/challenge", (DirectoryRegistrationOwner owner, HttpContext request) =>
            IssueChallenge(owner, request, store));
        app.MapPost("/stations", (SignedStationRegistration registration, HttpContext request) =>
            RegisterStation(registration, request, store));
    }

    private static IResult IssueChallenge(DirectoryRegistrationOwner owner,
        HttpContext request, StationDirectory store)
    {
        var details = DiscoveryRequestLogging.Details(request);

        if (!Admit(request, details, store))
        {
            return Results.StatusCode(StatusCodes.Status429TooManyRequests);
        }

        var result = store.IssueChallenge(owner, out var challenge, null, details);

        details.Result = result;

        return DirectoryRegistrationResponses.Challenge(result, challenge);
    }

    private static IResult RegisterStation(SignedStationRegistration registration,
        HttpContext request, StationDirectory store)
    {
        var details = DiscoveryRequestLogging.Details(request);

        if (!Admit(request, details, store))
        {
            return Results.StatusCode(StatusCodes.Status429TooManyRequests);
        }

        var result = store.Register(registration, out var reply, null, details);

        details.Result = result;

        return DirectoryRegistrationResponses.Registration(result, reply);
    }

    private static bool Admit(HttpContext request, DirectoryOperationDetails details, StationDirectory store)
        => store.MayRegister(request.Connection.RemoteIpAddress?.ToString() ?? "unknown", details);
}
