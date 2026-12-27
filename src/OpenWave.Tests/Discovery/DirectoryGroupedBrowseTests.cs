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
using System.Net.Http.Json;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.WebUtilities;
using OpenWave.Desktop.Discovery;
using OpenWave.Discovery.Queries;
using OpenWave.Discovery.Stations;
using OpenWave.Network.Directory;
using OpenWave.Network.Discovery;
using OpenWave.Protocol.Identity;
using Xunit;
using static OpenWave.Tests.Discovery.DirectoryRegistrationSecurityTests;

namespace OpenWave.Tests.Discovery;

public sealed class DirectoryGroupedBrowseTests
{
    [Fact]
    public void BrowseMatchesVerifiedNamesAndEndpointsAndPagesWholeStationIdentities()
    {
        var directory = new StationDirectory();
        var now = DateTimeOffset.UtcNow;
        using var jazz = StationIdentity.Create();
        using var classical = StationIdentity.Create();
        using var relay = StationIdentity.Create();

        Register(directory, jazz, jazz, new Route("caster", "jazz.example.net", 43120), "Jazz", now, 1);
        Register(directory, jazz, relay, new Route("relay", "relay.example.net", 43122), "Jazz Updated", now, 2);
        Register(directory, classical, classical, new Route("caster", "classical.example.net", 43120), "Classical", now, 1);

        var first = directory.Browse(string.Empty, 1, 1, now, null, TestContext.Current.CancellationToken)!;

        Assert.Equal(2, first.TotalCount);
        Assert.Equal(classical.Fingerprint, Assert.Single(first.Stations).Fingerprint);

        var second = directory.Browse(string.Empty, 2, 1, now, null, TestContext.Current.CancellationToken)!;

        Assert.Equal(2, Assert.Single(second.Stations).Items.Length);

        foreach (var query in new[] { "jAZZ updated", "relay.example.net:43122", jazz.StationId.ToString("N")[..10] })
        {
            var match = directory.Browse(query, 1, 50, now, null, TestContext.Current.CancellationToken)!;

            Assert.Equal(1, match.TotalCount);
            Assert.Equal(jazz.Fingerprint, Assert.Single(match.Stations).Fingerprint);
            Assert.Equal(2, match.Stations[0].Items.Length);
        }

        Assert.Empty(directory.Browse("unverified publisher label", 1, 50, now, null, TestContext.Current.CancellationToken)!.Stations);

        var lookup = directory.Lookup([jazz.Fingerprint, new string('a', 64)], now, null, TestContext.Current.CancellationToken)!;

        Assert.Equal(jazz.Fingerprint, Assert.Single(lookup.Stations).Fingerprint);
        Assert.Equal(2, lookup.PageSize);
        Assert.Empty(directory.Browse(string.Empty, 1, 50, now.AddSeconds(42), null, TestContext.Current.CancellationToken)!.Stations);
    }

    [Theory]
    [InlineData(1, "Caster title", "Relay title")]
    [InlineData(2, "Relay title", "Caster title")]
    public void DirectorySearchAndCatalogAgreeOnTheLatestSignedName(int relayRevision, string expected, string stale)
    {
        using var first = StationIdentity.Create();
        using var second = StationIdentity.Create();
        // Lease keys sort by publisher fingerprint within a station. Put the relay first to exercise ties.
        var (relay, station) = string.CompareOrdinal(first.Fingerprint, second.Fingerprint) < 0
            ? (first, second) : (second, first);
        var directory = new StationDirectory();
        var now = DateTimeOffset.UtcNow;
        var ct = TestContext.Current.CancellationToken;

        Register(directory, station, relay, new Route("relay", "relay.example.net", 43122), "Relay title", now, (ulong)relayRevision);
        Register(directory, station, station, new Route("caster", "origin.example.net", 43120), "Caster title", now, 1);

        var group = Assert.Single(directory.Browse(expected, 1, 10, now, null, ct)!.Stations);

        Assert.Empty(directory.Browse(stale, 1, 10, now, null, ct)!.Stations);
        Assert.Equal("caster", group.Items[0].Announcement.Role);

        var catalog = new StationDiscoveryCatalog();

        foreach (var listing in group.Items)
        {
            catalog.Add(listing.Announcement);
        }

        var displayed = Assert.Single(catalog.Stations);

        Assert.Equal(expected, displayed.Name);
        Assert.Equal(2, displayed.Endpoints.Count);
    }

    [Theory]
    [InlineData("Community radio")]
    [InlineData("Community radio (unverified)")]
    public void RelayOnlyStationWithoutADescriptorIsSearchableWithOneUnverifiedLabel(string name)
    {
        using var origin = StationIdentity.Create();
        using var relay = StationIdentity.Create();
        var directory = new StationDirectory();
        var now = DateTimeOffset.UtcNow;
        var ct = TestContext.Current.CancellationToken;
        var owner = Owner(origin, relay);
        var announcement = Listing(origin) with { Name = name, Descriptor = null };
        var registration = DirectoryRegistrationSignatures.Sign(announcement, owner, relay, Challenge(directory, owner, now));

        Assert.Equal(DirectoryRegistrationResult.Created, directory.Register(registration, out _, now));

        const string expected = "Community radio (unverified)";
        var group = Assert.Single(directory.Browse(expected, 1, 10, now, null, ct)!.Stations);
        var listing = Assert.Single(group.Items);

        Assert.Equal(origin.Fingerprint, group.Fingerprint);
        Assert.Equal("relay", listing.Announcement.Role);
        Assert.Equal(expected, new StationDiscoveryCatalog().Add(listing.Announcement).Group.Name);
        Assert.Empty(directory.Browse("(unverified) (unverified)", 1, 10, now, null, ct)!.Stations);
    }

    [Fact]
    public void EmptySearchAndLargeEndpointGroupAreBounded()
    {
        var directory = new StationDirectory();
        var now = DateTimeOffset.UtcNow;
        using var origin = StationIdentity.Create();
        using var relay = StationIdentity.Create();

        Register(directory, origin, origin, new Route("caster", "origin.example.net", 43120), "Large station", now, 1);

        for (var index = 0; index < 40; index++)
        {
            Register(directory, origin, relay, new Route("relay", $"route{index}.example.net", 43122), "Large station", now, 2);
        }

        for (var index = 0; index < 50; index++)
        {
            using var station = StationIdentity.Create();

            Register(directory, station, station, new Route("caster", "other.example.net", 43120), $"Station {index:D2}", now, 1);
        }

        var page = directory.Browse(string.Empty, 1, 50, now, null, TestContext.Current.CancellationToken)!;

        Assert.Equal(51, page.TotalCount);
        Assert.Equal(50, page.Stations.Length);

        var group = Assert.Single(page.Stations, item => item.Fingerprint == origin.Fingerprint);

        Assert.True(group.HasMoreEndpoints);
        Assert.Equal(32, group.Items.Length);
        Assert.Contains(group.Items, item => item.Announcement.Role == "caster");

        var matched = Assert.Single(directory.Browse("route39.example.net", 1, 50, now, null, TestContext.Current.CancellationToken)!.Stations);

        Assert.Contains(matched.Items, item => item.Announcement.Host == "route39.example.net");
        Assert.Equal(32, matched.Items.Length);
        Assert.Single(directory.Browse(string.Empty, 2, 50, now, null, TestContext.Current.CancellationToken)!.Stations);
        Assert.Empty(directory.Browse(string.Empty, 3, 50, now, null, TestContext.Current.CancellationToken)!.Stations);
        // Existing raw listing capability still exposes all leases for the identity.
        Assert.Equal(41, directory.ListPage(origin.Fingerprint, clock: now).Items.Length);
    }

    [Theory]
    [InlineData("?search=", true)]
    [InlineData("?search=%20%20&page=2&limit=1", true)]
    [InlineData("?SEARCH=jazz&search=other", false)]
    [InlineData("?page=0", false)]
    [InlineData("?page=1000001", false)]
    [InlineData("?limit=51", false)]
    [InlineData("?limit=1&LIMIT=2", false)]
    [InlineData("?search=%00", false)]
    [InlineData("?sample=true", false)]
    public void BrowseQueryIsBoundedAndStrict(string raw, bool expected)
        => Assert.Equal(expected, DirectoryBrowseQuery.TryBrowse(Decode(raw), out _, out _, out _));

    [Fact]
    public void LookupRequiresNonEmptyDistinctCanonicalFingerprints()
    {
        string first = new('a', 64);
        string second = new('b', 64);

        Assert.True(DirectoryBrowseQuery.TryLookup(Decode($"?stations={first}%2C{second}"), out var stations));
        Assert.Equal(new[] { first, second }, stations);

        foreach (var raw in new[] { "", "?stations=", $"?stations={first},{first}", $"?stations={first}&STATIONS={second}",
            $"?stations={first}&search=", "?stations=" + new string('A', 64), "?stations=" + new string('a', 1041) })
        {
            Assert.False(DirectoryBrowseQuery.TryLookup(Decode(raw), out _));
        }

        Assert.False(DirectoryBrowseQuery.TryBrowse(Decode("?search=" + new string('a', 257)), out _, out _, out _));
    }

    [Fact]
    public async Task EmptyBrowseIsOneRequestAndLookupRejectsUnrequestedGroups()
    {
        using var identity = StationIdentity.Create();
        using var other = StationIdentity.Create();
        var group = new DirectoryStationGroup(identity.Fingerprint,
            [new(Owner(identity, identity, "caster"), Listing(identity, "caster"))], false);
        using var handler = new GroupHandler(new([group], 200, 1, 1));
        using var http = new HttpClient(handler);
        var client = new DirectoryClient(http, new Uri("https://directory.example/"));
        var ct = TestContext.Current.CancellationToken;
        var result = await client.BrowseAsync(string.Empty, 1, 1, ct);

        Assert.Equal(200, result.TotalCount);
        Assert.Single(result.Stations);

        var request = Assert.Single(handler.Requests);

        Assert.Equal("/stations/browse", request.AbsolutePath);
        Assert.Equal(string.Empty, QueryHelpers.ParseQuery(request.Query)["search"].ToString());
        handler.Page = new([group], 1, 1, 1);
        await Assert.ThrowsAsync<HttpRequestException>(() => client.LookupAsync([(other.StationId, other.PublicKey)], ct));
        Assert.Equal(other.Fingerprint, QueryHelpers.ParseQuery(handler.Requests[^1].Query)["stations"].ToString());
        Assert.Equal("/stations/lookup", handler.Requests[^1].AbsolutePath);
        Assert.Single((await client.LookupAsync([(identity.StationId, identity.PublicKey)], ct)).Stations);
        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() => client.LookupAsync([], ct));
        Assert.Equal(3, handler.Requests.Count);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task ClientDiscardsForeignAndMismatchedListingsWithoutLosingValidRoutes(bool lookup)
    {
        using var station = StationIdentity.Create();
        using var other = StationIdentity.Create();
        var valid = new DirectoryListing(Owner(station, station, "caster"), Listing(station, "caster"));
        var foreign = new DirectoryListing(Owner(other, other, "caster"), Listing(other, "caster"));
        var mismatched = new DirectoryListing(valid.Owner, Listing(station, "relay"));
        var group = new DirectoryStationGroup(station.Fingerprint, [foreign, mismatched, valid], false);
        using var handler = new GroupHandler(new([group], 1, 1, 1));
        using var http = new HttpClient(handler);
        var client = new DirectoryClient(http, new Uri("https://directory.example/"));
        var ct = TestContext.Current.CancellationToken;

        Task<DirectoryStationPage> ReadAsync() => lookup
            ? client.LookupAsync([(station.StationId, station.PublicKey)], ct)
            : client.BrowseAsync(null, 1, 1, ct);

        var result = await ReadAsync();

        Assert.Equal(valid, Assert.Single(Assert.Single(result.Stations).Items));

        handler.Page = new([group with { Items = [foreign, mismatched] }], 1, 1, 1);
        var empty = await ReadAsync();

        Assert.Empty(empty.Stations);
    }

    [Fact]
    public async Task ClientRejectsMalformedGroupedResponsesAndUnboundedRequests()
    {
        using var identity = StationIdentity.Create();
        var group = new DirectoryStationGroup(identity.Fingerprint,
            [new(Owner(identity, identity, "caster"), Listing(identity, "caster"))], false);
        using var handler = new GroupHandler(new([group, group], 2, 1, 2));
        using var http = new HttpClient(handler);
        var client = new DirectoryClient(http, new Uri("https://directory.example/"));
        var ct = TestContext.Current.CancellationToken;

        await Assert.ThrowsAsync<HttpRequestException>(() => client.BrowseAsync(null, 1, 2, ct));
        handler.Page = new([group with { Items = [.. Enumerable.Repeat(group.Items[0], 33)] }], 1, 1, 1);
        await Assert.ThrowsAsync<HttpRequestException>(() => client.BrowseAsync(null, 1, 1, ct));
        handler.Page = new([group], 1, 2, 1);
        await Assert.ThrowsAsync<HttpRequestException>(() => client.BrowseAsync(null, 1, 1, ct));
        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() => client.BrowseAsync(null, 1, 51, ct));
        await Assert.ThrowsAsync<ArgumentException>(() => client.BrowseAsync(new string('a', 257), 1, 1, ct));
        await Assert.ThrowsAsync<ArgumentException>(() => client.LookupAsync(
            [(identity.StationId, identity.PublicKey), (identity.StationId, identity.PublicKey)], ct));
        Assert.Equal(3, handler.Requests.Count);
    }

    [Fact]
    public void CancelledGroupedReadsReleaseTheirConcurrencySlots()
    {
        var directory = new StationDirectory();
        using var identity = StationIdentity.Create();
        var now = DateTimeOffset.UtcNow;

        Register(directory, identity, identity, new Route("caster", "station.example.net", 43120), "Station", now, 1);

        using var cancellation = new CancellationTokenSource();

        cancellation.Cancel();
        Assert.Throws<OperationCanceledException>(() => directory.Browse(string.Empty, 1, 1, now, null, cancellation.Token));
        Assert.Throws<OperationCanceledException>(() => directory.Lookup([identity.Fingerprint], now, null, cancellation.Token));
        Assert.Single(directory.Browse(string.Empty, 1, 1, now, null, TestContext.Current.CancellationToken)!.Stations);
        Assert.Single(directory.Lookup([identity.Fingerprint], now, null, TestContext.Current.CancellationToken)!.Stations);
    }

    [Fact]
    public void CachedPageOrderSurvivesAppendingLiveResults()
    {
        var catalog = new StationDiscoveryCatalog();
        using var first = StationIdentity.Create();
        using var second = StationIdentity.Create();

        catalog.Add(Listing(first, "caster") with
        {
            Name = "Zulu",
            Descriptor = StationDescriptor.Sign(first, "Zulu", 1)
        });

        var cached = StationBrowseFilter.GetCachedPage(catalog.Stations, 1, 10);

        catalog.Add(Listing(second, "caster") with
        {
            Name = "Alpha",
            Descriptor = StationDescriptor.Sign(second, "Alpha", 1)
        });

        var extended = StationBrowseFilter.GetCachedPage(catalog.Stations, 1, 10);

        Assert.Same(cached.Stations[0], extended.Stations[0]);
        Assert.Equal(first.StationId, extended.Stations[0].StationId);
        Assert.Equal(second.StationId, extended.Stations[1].StationId);
        Assert.Equal(second.StationId, StationBrowseFilter.GetPage(catalog.Stations, null, 1, 10).Stations[0].StationId);
    }

    private sealed record Route(string Role, string Host, int Port);

    private static void Register(StationDirectory directory, StationIdentity station, StationIdentity publisher,
        Route route, string name, DateTimeOffset now, ulong revision)
    {
        var owner = Owner(station, publisher, route.Role);
        var announcement = new StationAnnouncement(station.StationId, name, route.Host, route.Port, station.PublicKey, false, route.Role)
        {
            Descriptor = StationDescriptor.Sign(station, name, revision)
        };
        var signed = DirectoryRegistrationSignatures.Sign(announcement, owner, publisher, Challenge(directory, owner, now));

        Assert.Equal(DirectoryRegistrationResult.Created, directory.Register(signed, out _, now));
    }

    private static IQueryCollection Decode(string raw)
    {
        var context = new DefaultHttpContext();

        context.Request.QueryString = new QueryString(raw);

        return context.Request.Query;
    }

    private sealed class GroupHandler(DirectoryStationPage page) : HttpMessageHandler
    {
        internal DirectoryStationPage Page { get; set; } = page;
        internal List<Uri> Requests { get; } = [];

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            ct.ThrowIfCancellationRequested();
            Requests.Add(request.RequestUri!);

            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
            { Content = JsonContent.Create(Page, NetworkJsonContext.Default.DirectoryStationPage) });
        }
    }
}
