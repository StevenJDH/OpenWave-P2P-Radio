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

using System.Diagnostics;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;

namespace OpenWave.Discovery.Infrastructure.Logging;

/// <summary>
/// One operation summary after the HTTP response, including serialization time.
/// </summary>
internal static class DiscoveryRequestLogging
{
    internal static DirectoryOperationDetails Details(HttpContext context)
        => context.Features.Get<DirectoryOperationDetails>()!;

    internal static async Task InvokeAsync(HttpContext context, RequestDelegate next, DiscoveryLog log)
    {
        string route = Route(context);
        var details = new DirectoryOperationDetails();

        context.Features.Set(details);

        var started = Stopwatch.GetTimestamp();

        try
        {
            await next(context);
        }
        catch (OperationCanceledException) when (context.RequestAborted.IsCancellationRequested)
        {
            Complete("Response cancelled");

            throw;
        }
        catch (Exception exception)
        {
            try
            {
                log.Failed(route, exception);
            }
            finally
            {
                Complete("Response failed");
            }

            throw;
        }

        Complete();

        void Complete(string? failure = null)
        {
            int? status = null;
            string outcome;

            // Never claim a successful HTTP response when writing it failed, even if the lease committed.
            if (failure is null)
            {
                status = context.Response.StatusCode;
                outcome = $"HTTP {status}";
            }
            else if (context.Response.HasStarted)
            {
                status = context.Response.StatusCode;
                outcome = $"{failure} after HTTP {status} started";
            }
            else
            {
                outcome = failure;
            }

            log.Complete(details, route, outcome, status, Stopwatch.GetElapsedTime(started).TotalMilliseconds);
        }
    }

    private static string Route(HttpContext context)
    {
        // Use the matched route, not user-supplied paths, hosts or query strings.
        string? pattern = (context.GetEndpoint() as RouteEndpoint)?.RoutePattern.RawText;

        return (context.Request.Method, pattern) switch
        {
            ("POST", "/stations/challenge") => "POST /stations/challenge",
            ("POST", "/stations") => "POST /stations",
            ("GET", "/stations") => "GET /stations",
            ("GET", "/stations/browse") => "GET /stations/browse",
            ("GET", "/stations/lookup") => "GET /stations/lookup",
            ("GET", "/health") => "GET /health",
            ("GET", "/favicon.ico") => "GET /favicon.ico",
            _ => "Other request"
        };
    }
}
