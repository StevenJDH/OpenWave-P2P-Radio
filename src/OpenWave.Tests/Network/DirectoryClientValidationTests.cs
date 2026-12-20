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
using OpenWave.Discovery.Stations;
using OpenWave.Network.Directory;
using OpenWave.Protocol.Identity;
using Xunit;
using static OpenWave.Tests.Discovery.DirectoryRegistrationSecurityTests;

namespace OpenWave.Tests.Network;

public sealed class DirectoryClientValidationTests
{
    private static readonly Uri Address = new("http://localhost");

    [Theory]
    [InlineData("{")]
    [InlineData("null")]
    [InlineData("{}")]
    [InlineData("""{"Items":[null,null]}""")]
    [InlineData("""{"Items":[],"NextCursor":"invalid"}""")]
    public async Task MalformedOrOversizedPagesAreRejected(string json)
    {
        using var http = new HttpClient(new ReplyHandler(HttpStatusCode.OK, json));
        var client = new DirectoryClient(http, Address);

        await Assert.ThrowsAsync<HttpRequestException>(() =>
            client.ListPageAsync(null, null, 1, TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task InvalidQueryParametersAreRejectedBeforeSendingARequest()
    {
        var ct = TestContext.Current.CancellationToken;
        using var handler = new ReplyHandler(HttpStatusCode.OK, "{}");
        using var http = new HttpClient(handler);
        var client = new DirectoryClient(http, Address);

        await Assert.ThrowsAsync<ArgumentException>(() => client.ListPageAsync("bad", null, 10, ct));
        await Assert.ThrowsAsync<ArgumentException>(() => client.ListPageAsync(null, "bad", 10, ct));
        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() => client.ListPageAsync(null, null, 0, ct));
        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() =>
            client.ListPageAsync(null, null, DirectoryQuerySyntax.MaximumPageSize + 1, ct));

        Assert.Equal(0, handler.Requests);
    }

    [Fact]
    public async Task CandidateSampleMustBeCompleteAndUnpaginated()
    {
        using var origin = StationIdentity.Create();
        using var http = new HttpClient(new ReplyHandler(HttpStatusCode.OK, """{"Items":[],"NextCursor":"more"}"""));
        var client = new DirectoryClient(http, Address);

        await Assert.ThrowsAsync<HttpRequestException>(() =>
            client.CandidatesAsync(origin.StationId, origin.PublicKey, TestContext.Current.CancellationToken));
    }

    [Theory]
    [InlineData(HttpStatusCode.NoContent, false)]
    [InlineData(HttpStatusCode.OK, true)]
    [InlineData(HttpStatusCode.Created, false)]
    public async Task RegistrationAndWithdrawalRequireTheExpectedStatusAndChallenge(HttpStatusCode status, bool withdraw)
    {
        using var origin = StationIdentity.Create();
        using var relay = StationIdentity.Create();
        using var http = new HttpClient(new ReplyHandler(status, "{}"));
        var client = new DirectoryClient(http, Address);
        var owner = Owner(origin, relay);
        var challenge = Challenge(new StationDirectory(), owner, DateTimeOffset.UtcNow);
        var registration = DirectoryRegistrationSignatures.Sign(Listing(origin), owner, relay, challenge, withdraw);

        await Assert.ThrowsAsync<HttpRequestException>(() =>
            client.SubmitAsync(registration, TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task InvalidChallengeStopsPublicationBeforeSubmission()
    {
        using var origin = StationIdentity.Create();
        using var relay = StationIdentity.Create();
        using var handler = new ReplyHandler(HttpStatusCode.OK, "{}");
        using var http = new HttpClient(handler);
        using var publisher = new DirectoryPublisher(new DirectoryClient(http, Address), relay);

        await Assert.ThrowsAsync<HttpRequestException>(() =>
            publisher.PublishAsync(Listing(origin), () => true, TestContext.Current.CancellationToken));

        Assert.Equal(1, handler.Requests);
        Assert.Null(publisher.LastOperationStatusCode);
    }

    private sealed class ReplyHandler(HttpStatusCode status, string body) : HttpMessageHandler
    {
        internal int Requests { get; private set; }

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Requests++;

            return Task.FromResult(new HttpResponseMessage(status)
            {
                Content = new StringContent(body, Encoding.UTF8, "application/json")
            });
        }
    }
}
