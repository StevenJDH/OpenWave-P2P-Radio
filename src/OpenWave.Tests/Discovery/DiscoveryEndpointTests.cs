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
using System.Text;
using OpenWave.Discovery.Infrastructure;
using OpenWave.Discovery.Registration;
using OpenWave.Network.Directory;
using OpenWave.Protocol.Identity;
using Xunit;
using static OpenWave.Tests.Discovery.DirectoryRegistrationSecurityTests;

namespace OpenWave.Tests.Discovery;

public sealed class DiscoveryEndpointTests
{
    [Fact]
    public async Task CasterAndRelayShareAListingButOwnSeparateLeases()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var directory = await LoopbackDirectory.StartAsync();
        using var origin = StationIdentity.Create();
        using var relay = StationIdentity.Create();
        using var direct = new DirectoryPublisher(directory.Client, origin);
        using var forwarded = new DirectoryPublisher(directory.Client, relay);
        var caster = Listing(origin, "caster", 43120);
        var route = Listing(origin) with { AvailableSlots = 3 };

        Assert.True(await direct.PublishAsync(caster, () => true, ct));
        Assert.Equal(HttpStatusCode.Created, direct.LastOperationStatusCode);
        Assert.True(await forwarded.PublishAsync(route, () => true, ct));

        var page = await directory.Client.BrowseAsync("test", 1, 10, ct);
        var station = Assert.Single(page.Stations);

        Assert.Equal(1, page.TotalCount);
        Assert.Equal(new[] { "caster", "relay" }, station.Items.Select(item => item.Announcement.Role).Order());
        Assert.Empty((await directory.Client.BrowseAsync("unrelated", 1, 10, ct)).Stations);

        var routes = await directory.Client.CandidatesAsync(origin.StationId, origin.PublicKey, ct, relaysOnly: true);

        Assert.Equal(route.ToInvite(), Assert.Single(routes).ToInvite());
        Assert.True(await forwarded.PublishAsync(route with { AvailableSlots = 0 }, () => true, ct));
        Assert.Equal(HttpStatusCode.OK, forwarded.LastOperationStatusCode);
        Assert.Empty(await directory.Client.CandidatesAsync(origin.StationId, origin.PublicKey, ct, relaysOnly: true));

        await direct.WithdrawAsync(ct);

        var remaining = await directory.Client.LookupAsync([(origin.StationId, origin.PublicKey)], ct);
        var entry = Assert.Single(Assert.Single(remaining.Stations).Items);

        Assert.Equal("relay", entry.Announcement.Role);
        Assert.Equal(0, entry.Announcement.AvailableSlots);
        await forwarded.WithdrawAsync(ct);
        Assert.Empty((await directory.Client.ListPageAsync(null, null, 10, ct)).Items);
    }

    [Fact]
    public async Task InvalidQueriesAndBodiesDoNotPopulateTheDirectory()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var directory = await LoopbackDirectory.StartAsync();

        foreach (var path in new[] { "/stations?limit=0", "/stations?sample=true", "/stations?limit=2&limit=3",
            "/stations/browse?page=0", "/stations/browse?unknown=x", "/stations/lookup?stations=bad" })
        {
            using var response = await directory.Http.GetAsync(path, ct);

            Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        }

        foreach (var path in new[] { "/stations/challenge", "/stations" })
        {
            using var body = new StringContent("{", Encoding.UTF8, "application/json");
            using var response = await directory.Http.PostAsync(path, body, ct);

            Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        }

        Assert.Empty((await directory.Client.ListPageAsync(null, null, 1, ct)).Items);
    }

    [Fact]
    public async Task ReusingANonceReturnsConflictWithoutReplacingThePublishedEndpoint()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var directory = await LoopbackDirectory.StartAsync();
        using var station = StationIdentity.Create();
        var owner = Owner(station, station, "caster");
        var listing = Listing(station, "caster", 43120);
        var challenge = await directory.Client.ChallengeAsync(owner, ct);
        var registration = DirectoryRegistrationSignatures.Sign(listing, owner, station, challenge);

        Assert.NotNull(await directory.Client.SubmitAsync(registration, ct));

        var staleUpdate = DirectoryRegistrationSignatures.Sign(listing with { Port = 45000 }, owner, station, challenge);

        Assert.Null(await directory.Client.SubmitAsync(staleUpdate, ct));
        var page = await directory.Client.ListPageAsync(null, null, 10, ct);

        Assert.Equal(listing.ToInvite(), Assert.Single(page.Items).Announcement.ToInvite());
    }

    [Fact]
    public async Task RegistrationAndChallengeShareAQuotaIndependentOfListing()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var directory = await LoopbackDirectory.StartAsync(new DirectoryLimits { ClientPerMinute = 1 });
        using var station = StationIdentity.Create();
        var owner = Owner(station, station, "caster");
        var challenge = await directory.Client.ChallengeAsync(owner, ct);
        var signed = DirectoryRegistrationSignatures.Sign(Listing(station, "caster", 43120), owner, station, challenge);

        var submit = await Assert.ThrowsAsync<HttpRequestException>(() => directory.Client.SubmitAsync(signed, ct));
        var retry = await Assert.ThrowsAsync<HttpRequestException>(() => directory.Client.ChallengeAsync(owner, ct));

        Assert.Equal(HttpStatusCode.TooManyRequests, submit.StatusCode);
        Assert.Equal(HttpStatusCode.TooManyRequests, retry.StatusCode);
        Assert.Empty((await directory.Client.ListPageAsync(null, null, 10, ct)).Items);
    }

    [Theory]
    [InlineData(null, HttpStatusCode.TooManyRequests)]
    [InlineData("192.0.2.1", HttpStatusCode.TooManyRequests)]
    [InlineData("127.0.0.1", HttpStatusCode.OK)]
    public async Task OnlyAnExplicitlyTrustedProxyCanSeparateClientQuotas(string? proxy, HttpStatusCode expectedSecond)
    {
        var ct = TestContext.Current.CancellationToken;
        var limits = new DirectoryLimits { QueryClientPerMinute = 1 };
        await using var directory = await LoopbackDirectory.StartAsync(limits, TrustedDiscoveryProxies.Create(proxy));

        async Task<HttpStatusCode> ListAsync(string client)
        {
            using var request = new HttpRequestMessage(HttpMethod.Get, "/stations");

            request.Headers.Add("X-Forwarded-For", client);
            request.Headers.Add("X-Forwarded-Proto", "https");
            using var response = await directory.Http.SendAsync(request, ct);

            return response.StatusCode;
        }

        Assert.Equal(HttpStatusCode.OK, await ListAsync("192.0.2.10"));
        Assert.Equal(expectedSecond, await ListAsync("192.0.2.20"));
        Assert.Equal(HttpStatusCode.TooManyRequests, await ListAsync("192.0.2.10"));
    }

    [Theory]
    [InlineData("/stations/challenge")]
    [InlineData("/stations")]
    public async Task RegistrationRequiresAJsonBodyAndRejectsOversizedRequests(string path)
    {
        var ct = TestContext.Current.CancellationToken;
        await using var directory = await LoopbackDirectory.StartAsync();
        using var text = new StringContent("{}", Encoding.UTF8, "text/plain");
        using var unsupported = await directory.Http.PostAsync(path, text, ct);

        Assert.Equal(HttpStatusCode.UnsupportedMediaType, unsupported.StatusCode);

        using var body = new StringContent(new string(' ', 8192) + "{}", Encoding.UTF8, "application/json");
        using var oversized = await directory.Http.PostAsync(path, body, ct);

        Assert.Equal(HttpStatusCode.RequestEntityTooLarge, oversized.StatusCode);
        Assert.Empty((await directory.Client.ListPageAsync(null, null, 10, ct)).Items);
    }

    [Fact]
    public async Task ListingQuotaIsSharedAcrossRoutesAndIndependentOfHealthAndRegistration()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var directory = await LoopbackDirectory.StartAsync(new DirectoryLimits { QueryClientPerMinute = 1 });
        using var first = await directory.Http.GetAsync("/stations?limit=0", ct);

        Assert.Equal(HttpStatusCode.BadRequest, first.StatusCode);

        using var browse = await directory.Http.GetAsync("/stations/browse", ct);
        using var lookup = await directory.Http.GetAsync("/stations/lookup", ct);
        using var icon = await directory.Http.GetAsync("/favicon.ico", ct);

        Assert.Equal(HttpStatusCode.TooManyRequests, browse.StatusCode);
        Assert.Equal(HttpStatusCode.TooManyRequests, lookup.StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, icon.StatusCode);
        Assert.Equal("ok", await directory.Http.GetStringAsync("/health", ct));

        using var station = StationIdentity.Create();
        using var publisher = new DirectoryPublisher(directory.Client, station);

        Assert.True(await publisher.PublishAsync(Listing(station, "caster", 43120), () => true, ct));
        await publisher.WithdrawAsync(ct);
    }
}
