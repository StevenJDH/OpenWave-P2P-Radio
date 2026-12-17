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
using OpenWave.Discovery.Stations;
using OpenWave.Network.Directory;

namespace OpenWave.Discovery.Registration;

/// <summary>
/// HTTP responses for authenticated directory operations, kept separate from lease storage.
/// </summary>
internal static class DirectoryRegistrationResponses
{
    internal static IResult Challenge(DirectoryRegistrationResult result, DirectoryChallenge? challenge)
        => result == DirectoryRegistrationResult.ChallengeIssued
            ? Results.Json(challenge!, NetworkJsonContext.Default.DirectoryChallenge) : Error(result);

    internal static IResult Registration(DirectoryRegistrationResult result, DirectoryRegistrationReply? reply)
        => result switch
        {
            DirectoryRegistrationResult.Created => Results.Json(reply!, NetworkJsonContext.Default.DirectoryRegistrationReply,
                statusCode: StatusCodes.Status201Created),
            DirectoryRegistrationResult.Refreshed => Results.Json(reply!, NetworkJsonContext.Default.DirectoryRegistrationReply),
            DirectoryRegistrationResult.Withdrawn => Results.NoContent(),
            _ => Error(result)
        };

    private static IResult Error(DirectoryRegistrationResult result) => result switch
    {
        DirectoryRegistrationResult.InvalidSignature => Results.Unauthorized(),
        DirectoryRegistrationResult.Replay => Results.Conflict(),
        DirectoryRegistrationResult.RateLimited => Results.StatusCode(StatusCodes.Status429TooManyRequests),
        _ => Results.BadRequest()
    };
}
