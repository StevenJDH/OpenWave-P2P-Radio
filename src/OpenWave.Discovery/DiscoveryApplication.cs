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
using OpenWave.Discovery.Queries;
using OpenWave.Discovery.Registration;
using OpenWave.Discovery.Services;
using OpenWave.Discovery.Stations;
using OpenWave.Network.Directory;

namespace OpenWave.Discovery;

internal static class DiscoveryApplication
{
    internal static WebApplication Build(WebApplicationBuilder builder,
        TrustedDiscoveryProxies? trustedProxies, DirectoryLimits limits)
    {
        // Registration payloads contain only bounded public keys, signatures and metadata.
        builder.WebHost.ConfigureKestrel(options => options.Limits.MaxRequestBodySize = 8192);

        builder.Services.ConfigureHttpJsonOptions(options =>
            options.SerializerOptions.TypeInfoResolverChain.Insert(0, NetworkJsonContext.Default));

        // Trust forwarded client IPs only from explicitly configured proxy addresses/ranges.
        // Unrestricted framework forwarding must not silently override this allowlist.
        if (trustedProxies is not null)
        {
            builder.Services.Configure<Microsoft.AspNetCore.Builder.ForwardedHeadersOptions>(trustedProxies.Configure);
        }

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
        app.MapStationQueries(store);
        app.MapStationRegistration(store);

        return app;
    }
}
