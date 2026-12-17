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

using System.Reflection;
using OpenWave.Discovery.Infrastructure;
using OpenWave.Discovery.Infrastructure.Logging;
using OpenWave.Discovery.Queries;
using OpenWave.Discovery.Registration;
using OpenWave.Discovery.Stations;
using OpenWave.Network.Directory;
using OpenWave.Logging;

if (!Console.IsOutputRedirected)
{
    try
    {
        Console.Title = Assembly.GetExecutingAssembly()
            .GetCustomAttribute<AssemblyProductAttribute>()!.Product;
    }
    catch (IOException)
    {
        // Detached or incompatible terminal.
    }
    catch (PlatformNotSupportedException)
    {
        // Unsupported host.
    }
}

var builder = WebApplication.CreateSlimBuilder(args);
builder.Configuration.AddOpenWaveLoggingDefaults();
builder.Logging.AddOpenWaveConsole(DiscoveryLoggingProfile.Profile);
// Registration payloads contain only bounded public keys, signatures and metadata.
builder.WebHost.ConfigureKestrel(options => options.Limits.MaxRequestBodySize = 8192);

builder.Services.ConfigureHttpJsonOptions(options =>
    options.SerializerOptions.TypeInfoResolverChain.Insert(0, NetworkJsonContext.Default));

// Trust forwarded client IPs only from explicitly configured proxy addresses/ranges.
// Unrestricted framework forwarding must not silently override this allowlist.
var trustedProxies = TrustedDiscoveryProxies.FromEnvironment();

if (trustedProxies is not null)
{
    builder.Services.Configure<Microsoft.AspNetCore.Builder.ForwardedHeadersOptions>(trustedProxies.Configure);
}

var limits = DirectoryLimits.FromEnvironment();
var store = new StationDirectory(limits);
builder.Services.AddSingleton(limits);
builder.Services.AddSingleton(store);
builder.Services.AddSingleton<DiscoveryLog>();
builder.Services.AddHostedService<DirectoryExpiryService>();

var app = builder.Build();
var log = app.Services.GetRequiredService<DiscoveryLog>();
app.Lifetime.ApplicationStarted.Register(() => log.Startup(app.Environment.EnvironmentName, app.Urls, trustedProxies is not null));
app.Lifetime.ApplicationStopping.Register(log.Shutdown);

if (trustedProxies is not null)
{
    app.UseForwardedHeaders();
}

app.UseRouting();
app.Use((HttpContext context, RequestDelegate next) => DiscoveryRequestLogging.InvokeAsync(context, next, log));
// Admit matched listing requests before parameter binding or directory work.
app.Use((HttpContext context, RequestDelegate next) => DirectoryQueryAdmission.InvokeAsync(context, next, store));

app.MapGet("/health", () => Results.Text("ok"));
// Browsers request a tab icon automatically. Discovery is an API without one.
app.MapGet("/favicon.ico", () => Results.NoContent());
app.MapGet("/stations", (HttpContext request) =>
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
});
app.MapGet("/stations/browse", (HttpContext request) =>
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
});
app.MapGet("/stations/lookup", (HttpContext request) =>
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
});
app.MapPost("/stations/challenge", (DirectoryRegistrationOwner owner, HttpContext request) =>
{
    var details = DiscoveryRequestLogging.Details(request);

    if (!Admit(request, details))
    {
        return Results.StatusCode(StatusCodes.Status429TooManyRequests);
    }

    var result = store.IssueChallenge(owner, out var challenge, null, details);

    details.Result = result;

    return DirectoryRegistrationResponses.Challenge(result, challenge);
});
app.MapPost("/stations", (SignedStationRegistration registration, HttpContext request) =>
{
    var details = DiscoveryRequestLogging.Details(request);

    if (!Admit(request, details))
    {
        return Results.StatusCode(StatusCodes.Status429TooManyRequests);
    }

    var result = store.Register(registration, out var reply, null, details);

    details.Result = result;

    return DirectoryRegistrationResponses.Registration(result, reply);
});
app.Run();

bool Admit(HttpContext request, DirectoryOperationDetails details)
    => store.MayRegister(request.Connection.RemoteIpAddress?.ToString() ?? "unknown", details);
