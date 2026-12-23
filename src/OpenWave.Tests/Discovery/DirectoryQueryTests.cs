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

using System.Globalization;
using System.Net;
using System.Net.Http.Json;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.WebUtilities;
using OpenWave.Discovery.Queries;
using OpenWave.Network.Directory;
using OpenWave.Network.Nodes;
using OpenWave.Protocol.Identity;
using Xunit;

namespace OpenWave.Tests.Discovery;

public sealed class DirectoryQueryTests
{
    private const string Fingerprint = "aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa";
    private const string Publisher = "bbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbb";
    private const string Endpoint = "00000000000000000000000000000001";
    private const string Cursor = Fingerprint + "|" + Publisher + "|" + Endpoint;
    private const string EncodedCursor = Fingerprint + "%7C" + Publisher + "%7C" + Endpoint;

    [Theory]
    [InlineData("", null, null, 256, false, false)]
    [InlineData("?station=&after=&limit=1", null, null, 1, false, false)]
    [InlineData("?station=" + Fingerprint + "&after=" + EncodedCursor + "&limit=256", Fingerprint, Cursor, 256, false, false)]
    [InlineData("?station=" + Fingerprint + "&sample=true", Fingerprint, null, 64, true, false)]
    [InlineData("?STATION=" + Fingerprint + "&%73ample=TRUE&relaysOnly=true&limit=1", Fingerprint, null, 1, true, true)]
    [InlineData("?sample=false&relaysOnly=false&future=x&future=y", null, null, 256, false, false)]
    public void ValidDecodedQueriesPreserveDefaultsAndModes(string raw, string? station, string? after,
        int limit, bool sample, bool relaysOnly)
    {
        Assert.True(DirectoryListingQuery.TryParse(Decode(raw), out var query));
        Assert.Equal(new DirectoryListingQuery(station, after, limit, sample, relaysOnly), query);
    }

    [Theory]
    [InlineData("?station=abc")]
    [InlineData("?station=A" + "aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa")]
    [InlineData("?station=" + Fingerprint + "%26limit%3D1")]
    [InlineData("?station=" + Fingerprint + "%00")]
    [InlineData("?after=invalid")]
    [InlineData("?after=" + Fingerprint + "%257C" + Publisher + "%257C" + Endpoint)]
    [InlineData("?after=" + EncodedCursor + "%0A")]
    [InlineData("?limit=0")]
    [InlineData("?limit=257")]
    [InlineData("?limit=-1")]
    [InlineData("?limit=2147483648")]
    [InlineData("?limit=1.5")]
    [InlineData("?limit=")]
    [InlineData("?limit=invalid")]
    [InlineData("?limit=1%00")]
    [InlineData("?limit=%2B1")]
    [InlineData("?limit=%201")]
    [InlineData("?limit=%D9%A1")]
    [InlineData("?sample=1")]
    [InlineData("?sample=")]
    [InlineData("?sample=false%00")]
    [InlineData("?sample=%20false")]
    [InlineData("?relaysOnly=invalid")]
    [InlineData("?sample=true")]
    [InlineData("?sample=true&station=" + Fingerprint + "&limit=65")]
    [InlineData("?sample=true&station=" + Fingerprint + "&after=" + EncodedCursor)]
    [InlineData("?relaysOnly=true")]
    [InlineData("?station=&station=")]
    [InlineData("?after=&after=" + EncodedCursor)]
    [InlineData("?limit=1&limit=1")]
    [InlineData("?limit=1&LIMIT=2")]
    [InlineData("?limit=1&%6Cimit=2")]
    [InlineData("?sample=false&sample=true")]
    [InlineData("?relaysOnly=false&RELAYSOnly=false")]
    public void InvalidOrAmbiguousQueriesAreRejected(string raw)
    {
        Assert.False(DirectoryListingQuery.TryParse(Decode(raw), out var query));
        Assert.Null(query);
    }

    [Fact]
    public void OversizedFiltersAreRejected()
    {
        Assert.False(DirectoryListingQuery.TryParse(Decode("?station=" + new string('a', 65)), out _));
        Assert.False(DirectoryListingQuery.TryParse(Decode("?after=" + new string('a', 201)), out _));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("invalid")]
    [InlineData(Fingerprint + ":" + Publisher + "|" + Endpoint)]
    [InlineData(Fingerprint + "|" + Publisher + ":" + Endpoint)]
    [InlineData(Fingerprint + "|" + Publisher + "|00000000000000000000000000000000")]
    [InlineData(Fingerprint + "|" + Publisher + "|0000000000000000000000000000000G")]
    public void CursorRequiresCanonicalLeaseKey(string? value)
        => Assert.False(DirectoryQuerySyntax.IsCursor(value));

    [Fact]
    public void ActualLeaseKeysMatchCursorSyntax()
    {
        using var identity = StationIdentity.Create();
        var owner = new DirectoryRegistrationOwner(identity.StationId, identity.PublicKey, identity.PublicKey,
            Guid.NewGuid(), "caster");

        Assert.True(owner.TryGetKey(out var key, out var station, out _));
        Assert.True(DirectoryQuerySyntax.IsStationFingerprint(station));
        Assert.Equal(162, key.Length);
        Assert.True(DirectoryQuerySyntax.IsCursor(key));
        Assert.False(DirectoryQuerySyntax.IsCursor(Cursor.ToUpperInvariant()));
        Assert.True(DirectoryQuerySyntax.IsCursor(Cursor));
        Assert.True(DirectoryListingQuery.TryParse(Decode("?after=" + Uri.EscapeDataString(key)), out var query));
        Assert.Equal(key, query.After);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task CandidateClientUsesValidatedIdentityAndQueryParameters(bool relaysOnly)
    {
        using var identity = StationIdentity.Create();
        using var handler = new ListingHandler((string?)null);
        using var http = new HttpClient(handler);
        var client = new DirectoryClient(http, new Uri("https://directory.example/ignored?other=value"));
        var ct = TestContext.Current.CancellationToken;

        Assert.Empty(await client.CandidatesAsync(identity.StationId, identity.PublicKey, ct, relaysOnly));

        var uri = Assert.Single(handler.Requests);

        Assert.Equal("/stations", uri.AbsolutePath);

        var parameters = QueryHelpers.ParseQuery(uri.Query);

        Assert.Equal(4, parameters.Count);
        Assert.Equal(identity.Fingerprint, parameters["station"].ToString());
        Assert.Equal(RadioNodeLimits.MaximumUpstreamCandidates.ToString(CultureInfo.InvariantCulture), parameters["limit"].ToString());
        Assert.Equal("true", parameters["sample"].ToString());
        Assert.Equal(relaysOnly ? "true" : "false", parameters["relaysOnly"].ToString());
        await Assert.ThrowsAsync<ArgumentException>(() => client.CandidatesAsync(Guid.Empty, identity.PublicKey, ct));
        Assert.Single(handler.Requests);
    }

    [Fact]
    public async Task BrowsingEncodesCursorAndKeepsItAsOneParameter()
    {
        using var handler = new ListingHandler(Cursor, null);
        using var http = new HttpClient(handler);
        var client = new DirectoryClient(http, new Uri("https://directory.example/"));
        var ct = TestContext.Current.CancellationToken;
        var page = await client.ListPageAsync(null, null, 256, ct);

        Assert.Empty(page.Items);
        Assert.Equal(Cursor, page.NextCursor);
        Assert.Single(handler.Requests);

        var next = await client.ListPageAsync(null, page.NextCursor, 256, ct);

        Assert.Empty(next.Items);
        Assert.Null(next.NextCursor);
        Assert.Equal(2, handler.Requests.Count);
        Assert.Contains("%7C", handler.Requests[1].Query, StringComparison.OrdinalIgnoreCase);

        var first = QueryHelpers.ParseQuery(handler.Requests[0].Query);
        var second = QueryHelpers.ParseQuery(handler.Requests[1].Query);

        Assert.Equal(3, first.Count);
        Assert.Equal(3, second.Count);
        Assert.Equal("256", second["limit"].ToString());
        Assert.Equal(string.Empty, first["after"].ToString());
        Assert.Equal(string.Empty, second["station"].ToString());
        Assert.Equal(Cursor, second["after"].ToString());
        Assert.True(DirectoryListingQuery.TryParse(Decode(handler.Requests[1].Query), out var query));
        Assert.Equal(Cursor, query.After);
    }

    [Theory]
    [InlineData("bad")]
    [InlineData(Cursor + "&limit=1")]
    [InlineData(Fingerprint + "|" + Publisher + "|00000000000000000000000000000000")]
    public async Task ClientRejectsMalformedCursorBeforeSendingAnotherRequest(string cursor)
    {
        using var handler = new ListingHandler(cursor);
        using var http = new HttpClient(handler);
        var client = new DirectoryClient(http, new Uri("https://directory.example/"));

        await Assert.ThrowsAsync<HttpRequestException>(() => client.ListPageAsync(null, null, 256, TestContext.Current.CancellationToken));
        Assert.Single(handler.Requests);
    }

    [Theory]
    [InlineData(Cursor, Cursor)]
    [InlineData(Fingerprint + "|" + Publisher + "|00000000000000000000000000000002", Cursor)]
    public async Task ClientRejectsRepeatedOrDecreasingCanonicalCursor(string first, string second)
    {
        using var handler = new ListingHandler(first, second);
        using var http = new HttpClient(handler);
        var client = new DirectoryClient(http, new Uri("https://directory.example/"));
        var ct = TestContext.Current.CancellationToken;
        var page = await client.ListPageAsync(null, null, 256, ct);

        await Assert.ThrowsAsync<HttpRequestException>(() => client.ListPageAsync(null, page.NextCursor, 256, ct));
        Assert.Equal(2, handler.Requests.Count);
    }

    private static IQueryCollection Decode(string raw)
    {
        var context = new DefaultHttpContext();

        context.Request.QueryString = new QueryString(raw);

        return context.Request.Query;
    }

    private sealed class ListingHandler : HttpMessageHandler
    {
        private readonly Queue<string?> _cursors;
        internal List<Uri> Requests { get; } = [];

        internal ListingHandler(params string?[] cursors) => _cursors = new(cursors);

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            Assert.Equal(HttpMethod.Get, request.Method);
            Requests.Add(request.RequestUri!);

            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = JsonContent.Create(new DirectoryPage([], _cursors.Dequeue()), NetworkJsonContext.Default.DirectoryPage)
            });
        }
    }
}
