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
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using OpenWave.Discovery;
using OpenWave.Discovery.Infrastructure;
using OpenWave.Discovery.Registration;
using OpenWave.Discovery.Stations;
using OpenWave.Network.Directory;
using OpenWave.Network.Discovery;
using OpenWave.Protocol.Identity;
using Xunit;
using static OpenWave.Tests.Discovery.DirectoryRegistrationSecurityTests;

namespace OpenWave.Tests.Discovery;

/// <summary>
/// Hosts the production Discovery endpoints on an OS-assigned loopback port.
/// </summary>
internal sealed class LoopbackDirectory : IAsyncDisposable
{
    private readonly WebApplication _app;

    internal Uri Address { get; }
    internal HttpClient Http { get; }
    internal DirectoryClient Client { get; }

    private LoopbackDirectory(WebApplication app)
    {
        _app = app;
        Address = new Uri(app.Urls.Single());
        Http = new HttpClient(new HttpClientHandler { UseProxy = false })
        {
            BaseAddress = Address,
            Timeout = TimeSpan.FromSeconds(10)
        };
        Client = new DirectoryClient(Http, Address);
    }

    internal static async Task<LoopbackDirectory> StartAsync(DirectoryLimits? limits = null,
        TrustedDiscoveryProxies? trustedProxies = null)
    {
        var builder = WebApplication.CreateSlimBuilder(new WebApplicationOptions
        {
            ApplicationName = typeof(DiscoveryApplication).Assembly.GetName().Name,
            EnvironmentName = "Production"
        });

        builder.Configuration.Sources.Clear();
        builder.Logging.ClearProviders();
        builder.WebHost.ConfigureKestrel(options => options.Listen(IPAddress.Loopback, 0));

        var app = DiscoveryApplication.Build(builder, trustedProxies, limits ?? new DirectoryLimits());

        try
        {
            await app.StartAsync(TestContext.Current.CancellationToken);

            return new LoopbackDirectory(app);
        }
        catch
        {
            await app.DisposeAsync();

            throw;
        }
    }

    // Seed signed listings directly so a paging test needs only the actual browse requests.
    internal void RegisterCaster(StationIdentity station, string name, int port = 43120)
    {
        var directory = _app.Services.GetRequiredService<StationDirectory>();
        var now = DateTimeOffset.UtcNow;
        var owner = Owner(station, station, "caster");
        var listing = new StationAnnouncement(station.StationId, name, "127.0.0.1", port, station.PublicKey, false, "caster")
        {
            Descriptor = StationDescriptor.Sign(station, name, 1)
        };
        var signed = DirectoryRegistrationSignatures.Sign(listing, owner, station, Challenge(directory, owner, now));

        Assert.Equal(DirectoryRegistrationResult.Created, directory.Register(signed, out _, now));
    }

    public async ValueTask DisposeAsync()
    {
        Http.Dispose();

        try
        {
            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(10));

            await _app.StopAsync(timeout.Token);
        }
        finally
        {
            await _app.DisposeAsync();
        }
    }
}
