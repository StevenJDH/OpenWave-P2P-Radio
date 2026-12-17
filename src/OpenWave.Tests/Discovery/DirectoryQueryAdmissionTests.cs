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

using System.Net;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.AspNetCore.Routing.Patterns;
using Xunit;
using OpenWave.Discovery.Infrastructure.Logging;
using OpenWave.Discovery.Queries;
using OpenWave.Discovery.Registration;
using OpenWave.Discovery.Stations;

namespace OpenWave.Tests.Discovery;

public sealed class DirectoryQueryAdmissionTests
{
    [Fact]
    public void QueryAndRegistrationLimitsAreIndependentAndReset()
    {
        var limiter = new DirectoryRegistrationRateLimiter(new()
        {
            QueryClientPerMinute = 1,
            QueryGlobalPerMinute = 2,
            MaxQueryClients = 2,
            ClientPerMinute = 1,
            GlobalPerMinute = 1,
            MaxClients = 1
        });
        var now = DateTimeOffset.UtcNow;

        Assert.Equal(DirectoryAdmissionRejection.None, limiter.AdmitQuery("a", now));
        Assert.Equal(DirectoryAdmissionRejection.QueryClientRate, limiter.AdmitQuery("a", now));
        Assert.Equal(DirectoryAdmissionRejection.None, limiter.AdmitQuery("b", now));
        Assert.Equal(DirectoryAdmissionRejection.QueryGlobalRate, limiter.AdmitQuery("c", now));
        Assert.Equal(DirectoryAdmissionRejection.None, limiter.AdmitClient("c", now));
        Assert.Equal(DirectoryAdmissionRejection.GlobalRate, limiter.AdmitClient("a", now));
        Assert.Equal(DirectoryAdmissionRejection.None, limiter.AdmitQuery("a", now.AddMinutes(1)));
        Assert.Equal(DirectoryAdmissionRejection.None, limiter.AdmitClient("c", now.AddMinutes(1)));
    }

    [Fact]
    public void QueryTrackingHasIndependentBoundedCapacity()
    {
        var limiter = new DirectoryRegistrationRateLimiter(new() { MaxQueryClients = 1, MaxClients = 1 });
        var now = DateTimeOffset.UtcNow;

        Assert.Equal(DirectoryAdmissionRejection.None, limiter.AdmitQuery("a", now));
        Assert.Equal(DirectoryAdmissionRejection.QueryClientCapacity, limiter.AdmitQuery("b", now));
        Assert.Equal(DirectoryAdmissionRejection.None, limiter.AdmitClient("b", now));
        Assert.Equal(DirectoryAdmissionRejection.None, limiter.AdmitQuery("b", now.AddMinutes(1)));
    }

    [Fact]
    public async Task MiddlewareRejectsBeforeHandlerAndExemptsHealthAndRegistration()
    {
        var store = new StationDirectory(new() { QueryClientPerMinute = 1 });
        var calls = 0;
        Task Next(HttpContext context)
        {
            calls++;
            context.Response.StatusCode = StatusCodes.Status200OK;

            return Task.CompletedTask;
        }

        var first = Request("GET", "/stations");

        await DirectoryQueryAdmission.InvokeAsync(first, Next, store);

        var rejected = Request("GET", "/stations/browse");

        rejected.Request.QueryString = new QueryString("?limit=invalid");
        await DirectoryQueryAdmission.InvokeAsync(rejected, Next, store);
        Assert.Equal(StatusCodes.Status429TooManyRequests, rejected.Response.StatusCode);
        Assert.Equal(DirectoryAdmissionRejection.QueryClientRate, rejected.Features.Get<DirectoryOperationDetails>()!.Rejection);
        Assert.Equal(1, calls);

        var lookup = Request("GET", "/stations/lookup");

        await DirectoryQueryAdmission.InvokeAsync(lookup, Next, store);
        Assert.Equal(StatusCodes.Status429TooManyRequests, lookup.Response.StatusCode);
        Assert.Equal(1, calls);
        await DirectoryQueryAdmission.InvokeAsync(Request("GET", "/health"), Next, store);
        await DirectoryQueryAdmission.InvokeAsync(Request("POST", "/stations"), Next, store);
        Assert.Equal(3, calls);
    }

    private static DefaultHttpContext Request(string method, string route)
    {
        var context = new DefaultHttpContext();

        context.Request.Method = method;
        context.Connection.RemoteIpAddress = IPAddress.Loopback;
        context.Features.Set(new DirectoryOperationDetails());
        context.SetEndpoint(new RouteEndpoint(static _ => Task.CompletedTask,
            RoutePatternFactory.Parse(route), 0, EndpointMetadataCollection.Empty, route));

        return context;
    }
}
