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
using System.Net.Http.Headers;
using System.Net.Http.Json;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using OpenWave.Discovery.Registration;
using OpenWave.Discovery.Stations;
using OpenWave.Network.Directory;
using OpenWave.Persistence;
using OpenWave.Protocol.Identity;
using Xunit;
using static OpenWave.Tests.Discovery.DirectoryRegistrationSecurityTests;

namespace OpenWave.Tests.Network;

public sealed class DirectoryPublisherTests
{
    [Fact]
    public async Task SuccessfulRefreshReusesServerIssuedNextChallengeInOneRequest()
    {
        using var origin = StationIdentity.Create();
        using var relay = StationIdentity.Create();
        using var handler = new DirectoryTestHandler();
        using var http = new HttpClient(handler);
        using var publisher = new DirectoryPublisher(new DirectoryClient(http, new Uri("http://localhost")), relay);
        var ct = TestContext.Current.CancellationToken;

        Assert.False(await publisher.PublishAsync(Listing(origin), () => false, ct));
        Assert.Equal(0, handler.ChallengePosts);
        Assert.True(await publisher.PublishAsync(Listing(origin), () => true, ct));
        Assert.Equal(1, handler.ChallengePosts);
        Assert.Equal(1, handler.RegistrationPosts);

        var firstOwner = Assert.Single(handler.Directory.ListPage(clock: handler.Now).Items).Owner;

        handler.Now = handler.Now.AddSeconds(12);
        Assert.True(await publisher.PublishAsync(Listing(origin, port: 43210), () => true, ct));
        Assert.Equal(1, handler.ChallengePosts);
        Assert.Equal(2, handler.RegistrationPosts);

        var updated = Assert.Single(handler.Directory.ListPage(clock: handler.Now).Items);

        Assert.Equal(firstOwner, updated.Owner);
        Assert.Equal(43210, updated.Announcement.Port);
        handler.Directory = new StationDirectory();
        Assert.True(await publisher.PublishAsync(Listing(origin), () => true, ct));
        Assert.Equal(2, handler.ChallengePosts);
        Assert.Equal(4, handler.RegistrationPosts);
        await publisher.WithdrawAsync(ct);
        Assert.Empty(handler.Directory.ListPage(clock: handler.Now).Items);
        Assert.Equal(2, handler.ChallengePosts);
        Assert.Equal(5, handler.RegistrationPosts);
        Assert.Equal(new[] { HttpStatusCode.Created, HttpStatusCode.OK, HttpStatusCode.Conflict,
            HttpStatusCode.Created, HttpStatusCode.NoContent }, handler.RegistrationResponses);
        Assert.Equal(new[] { HttpStatusCode.OK, HttpStatusCode.OK }, handler.ChallengeResponses);
    }

    [Fact]
    public async Task WithdrawalAfterDirectoryRestartRetriesWithoutRecreatingLease()
    {
        using var origin = StationIdentity.Create();
        using var relay = StationIdentity.Create();
        using var handler = new DirectoryTestHandler();
        using var http = new HttpClient(handler);
        using var publisher = new DirectoryPublisher(new DirectoryClient(http, new Uri("http://localhost")), relay);
        var ct = TestContext.Current.CancellationToken;

        Assert.True(await publisher.PublishAsync(Listing(origin), () => true, ct));
        handler.Directory = new StationDirectory();
        await publisher.WithdrawAsync(ct);
        Assert.Empty(handler.Directory.ListPage(clock: handler.Now).Items);
        // A successful bodyless withdrawal clears the publisher's last attempt.
        await publisher.WithdrawAsync(ct);
        Assert.Equal(2, handler.ChallengePosts);
        Assert.Equal(new[] { HttpStatusCode.Created, HttpStatusCode.Conflict, HttpStatusCode.NoContent },
            handler.RegistrationResponses);
        Assert.True(await publisher.PublishAsync(Listing(origin), () => true, ct));
        Assert.Equal(3, handler.ChallengePosts);
        Assert.Equal(HttpStatusCode.Created, handler.RegistrationResponses[^1]);
    }

    [Fact]
    public async Task ChangingStationOrRoleCannotReplaceAnExistingLease()
    {
        var ct = TestContext.Current.CancellationToken;
        using var origin = StationIdentity.Create();
        using var other = StationIdentity.Create();
        using var relay = StationIdentity.Create();
        using var handler = new DirectoryTestHandler();
        using var http = new HttpClient(handler);
        using var publisher = new DirectoryPublisher(new DirectoryClient(http, new Uri("http://localhost")), relay);
        var listing = Listing(origin);

        Assert.True(await publisher.PublishAsync(listing, () => true, ct));
        await Assert.ThrowsAsync<InvalidOperationException>(() => publisher.PublishAsync(Listing(other), () => true, ct));
        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            publisher.PublishAsync(listing with { Role = "caster" }, () => true, ct));
        Assert.Equal(1, handler.RegistrationPosts);
        Assert.Equal(listing, Assert.Single(handler.Directory.ListPage(clock: handler.Now).Items).Announcement);
        await publisher.WithdrawAsync(ct);
        Assert.Empty(handler.Directory.ListPage(clock: handler.Now).Items);
    }

    [Fact]
    public async Task StoppingDuringTheChallengeDoesNotSubmitALease()
    {
        var ct = TestContext.Current.CancellationToken;
        using var origin = StationIdentity.Create();
        using var relay = StationIdentity.Create();
        using var handler = new DirectoryTestHandler();
        using var http = new HttpClient(handler);
        using var publisher = new DirectoryPublisher(new DirectoryClient(http, new Uri("http://localhost")), relay);

        Assert.False(await publisher.PublishAsync(Listing(origin), () => handler.ChallengePosts == 0, ct));
        await publisher.WithdrawAsync(ct);
        Assert.Equal(1, handler.ChallengePosts);
        Assert.Equal(0, handler.RegistrationPosts);
        Assert.True(await publisher.PublishAsync(Listing(origin), () => true, ct));
        Assert.Equal(2, handler.ChallengePosts);
        Assert.Equal(1, handler.RegistrationPosts);
    }

    [Fact]
    public async Task FailedChallengeDoesNotCreateWithdrawalWork()
    {
        using var origin = StationIdentity.Create();
        using var relay = StationIdentity.Create();
        using var handler = new RegistrationFaultHandler(new DirectoryTestHandler(), failChallenge: true);
        using var http = new HttpClient(handler);
        using var publisher = new DirectoryPublisher(new DirectoryClient(http, new Uri("http://localhost")), relay);
        var ct = TestContext.Current.CancellationToken;

        await Assert.ThrowsAsync<HttpRequestException>(() => publisher.PublishAsync(Listing(origin), () => true, ct));
        await publisher.WithdrawAsync(ct);

        Assert.Equal(1, handler.Requests);
    }

    [Fact]
    public async Task LostSubmissionResponseStillAllowsWithdrawal()
    {
        using var origin = StationIdentity.Create();
        using var relay = StationIdentity.Create();
        using var directory = new DirectoryTestHandler();
        using var handler = new RegistrationFaultHandler(directory, failChallenge: false);
        using var http = new HttpClient(handler);
        using var publisher = new DirectoryPublisher(new DirectoryClient(http, new Uri("http://localhost")), relay);
        var ct = TestContext.Current.CancellationToken;

        await Assert.ThrowsAsync<HttpRequestException>(() => publisher.PublishAsync(Listing(origin), () => true, ct));
        Assert.Single(directory.Directory.ListPage().Items);

        await publisher.WithdrawAsync(ct);
        Assert.Empty(directory.Directory.ListPage().Items);
    }

    private sealed class RegistrationFaultHandler(DirectoryTestHandler inner, bool failChallenge) : DelegatingHandler(inner)
    {
        private bool _loseSubmission = !failChallenge;

        internal int Requests { get; private set; }

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Requests++;

            if (failChallenge && request.RequestUri!.AbsolutePath == "/stations/challenge")
            {
                throw new HttpRequestException("Challenge unavailable.");
            }

            var response = await base.SendAsync(request, cancellationToken);

            if (_loseSubmission && request.RequestUri!.AbsolutePath == "/stations")
            {
                _loseSubmission = false;
                response.Dispose();

                throw new HttpRequestException("Registration response lost after commit.");
            }

            return response;
        }
    }

    [Theory]
    [InlineData(DirectoryRegistrationResult.InvalidSignature, 401)]
    [InlineData(DirectoryRegistrationResult.Replay, 409)]
    [InlineData(DirectoryRegistrationResult.RateLimited, 429)]
    public void RegistrationErrorsRetainTheirHttpStatusCodes(DirectoryRegistrationResult result, int statusCode)
    {
        var challenge = Assert.IsAssignableFrom<IStatusCodeHttpResult>(DirectoryRegistrationResponses.Challenge(result, null));
        var registration = Assert.IsAssignableFrom<IStatusCodeHttpResult>(DirectoryRegistrationResponses.Registration(result, null));

        Assert.Equal<int?>(statusCode, challenge.StatusCode);
        Assert.Equal<int?>(statusCode, registration.StatusCode);
    }

    [Fact]
    public void SeparatePublisherKeysPersistAndStoredStationIdIsDerivedFromSigningKey()
    {
        string folder = Path.Combine(Path.GetTempPath(), $"OpenWave-DirectoryTests-{Guid.NewGuid():N}");

        Directory.CreateDirectory(folder);

        try
        {
            string stationPath = Path.Combine(folder, "station.txt");
            string relayPath = Path.Combine(folder, "relay.txt");
            using var original = StationIdentity.Create();

            File.WriteAllLines(stationPath, [Guid.NewGuid().ToString("D"), Convert.ToBase64String(original.ExportPrivateKey())]);

            using var restored = new StationIdentityStore(stationPath).LoadOrCreate();
            using var relay = StationIdentityStore.ForRelay(relayPath).LoadOrCreate();
            using var restoredRelay = StationIdentityStore.ForRelay(relayPath).LoadOrCreate();

            Assert.Equal(original.StationId, restored.StationId);
            Assert.Equal(original.PublicKey, restored.PublicKey);
            Assert.NotEqual(restored.PublicKey, relay.PublicKey);
            Assert.Equal(relay.Fingerprint, restoredRelay.Fingerprint);
        }
        finally
        {
            Directory.Delete(folder, recursive: true);
        }
    }
}

internal sealed class DirectoryTestHandler : HttpMessageHandler
{
    public StationDirectory Directory { get; set; } = new();
    public DateTimeOffset Now { get; set; } = DateTimeOffset.UtcNow;
    public int ChallengePosts { get; private set; }
    public int RegistrationPosts { get; private set; }
    public List<HttpStatusCode> ChallengeResponses { get; } = [];
    public List<HttpStatusCode> RegistrationResponses { get; } = [];

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        Assert.Equal(HttpMethod.Post, request.Method);

        if (request.RequestUri!.AbsolutePath == "/stations/challenge")
        {
            ChallengePosts++;

            var owner = await request.Content!.ReadFromJsonAsync(NetworkJsonContext.Default.DirectoryRegistrationOwner, cancellationToken);
            var result = Directory.IssueChallenge(owner, out var challenge, Now);
            var challengeResponse = await ToResponseAsync(DirectoryRegistrationResponses.Challenge(result, challenge), cancellationToken);

            ChallengeResponses.Add(challengeResponse.StatusCode);

            return challengeResponse;
        }

        Assert.Equal("/stations", request.RequestUri.AbsolutePath);
        RegistrationPosts++;

        var registration = await request.Content!.ReadFromJsonAsync(NetworkJsonContext.Default.SignedStationRegistration, cancellationToken);
        var submitted = Directory.Register(registration, out var reply, Now);
        var response = await ToResponseAsync(DirectoryRegistrationResponses.Registration(submitted, reply), cancellationToken);

        RegistrationResponses.Add(response.StatusCode);

        return response;
    }

    // Execute the production ASP.NET Core results rather than duplicate HTTP mapping in the test.
    private static async Task<HttpResponseMessage> ToResponseAsync(IResult result, CancellationToken ct)
    {
        using var services = new ServiceCollection().AddLogging().AddOptions().BuildServiceProvider();
        using var body = new MemoryStream();
        var context = new DefaultHttpContext { RequestServices = services, RequestAborted = ct };

        context.Response.Body = body;
        await result.ExecuteAsync(context);

        var bytes = body.ToArray();

        if (context.Response.StatusCode == StatusCodes.Status204NoContent)
        {
            Assert.Empty(bytes);
        }

        var response = new HttpResponseMessage((HttpStatusCode)context.Response.StatusCode)
        {
            Content = new ByteArrayContent(bytes)
        };

        if (context.Response.ContentType is { } contentType)
        {
            response.Content.Headers.ContentType = MediaTypeHeaderValue.Parse(contentType);
        }

        return response;
    }
}
