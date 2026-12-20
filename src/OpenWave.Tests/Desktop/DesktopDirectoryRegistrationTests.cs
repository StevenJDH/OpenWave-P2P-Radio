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
using System.Net;
using System.Security.Cryptography;
using System.Text.Json;
using OpenWave.Desktop.Services;
using OpenWave.Network.Directory;
using OpenWave.Network.Discovery;
using OpenWave.Protocol.Identity;
using OpenWave.Tests.Network;
using Xunit;
using static OpenWave.Tests.Discovery.DirectoryRegistrationSecurityTests;

namespace OpenWave.Tests.Desktop;

public sealed class DesktopDirectoryRegistrationTests
{
    private static readonly Uri DirectoryUrl = new("http://localhost");

    [Fact]
    public void DraftDoesNotChangeAppliedUrlUntilValidApply()
    {
        var settings = new RegistrationDirectorySettings();

        settings.SetIdle("https://first.example");

        Assert.False(settings.ShouldShowApply(false, "https://next.example"));
        Assert.False(settings.ShouldShowApply(true, " https://first.example "));
        Assert.True(settings.ShouldShowApply(true, "https://next.example"));
        Assert.True(settings.HasChanges("https://"));
        Assert.False(settings.TryApply("https://"));
        Assert.False(settings.TryApply("http://remote.example"));
        Assert.Equal("https://first.example", settings.Applied);
        Assert.True(settings.TryApply(" http://localhost:5000 "));
        Assert.Equal("http://localhost:5000", settings.Applied);
        Assert.False(settings.ShouldShowApply(true, "http://localhost:5000"));

        // Stopping the session makes the current text the next-session preference.
        settings.SetIdle("https://next.example");
        Assert.Equal("https://next.example", settings.Applied);
    }

    [Fact(Timeout = 10000)]
    public async Task RetiredWithdrawalDoesNotBlockOrRemoveNewRegistration()
    {
        var ct = TestContext.Current.CancellationToken;
        using var origin = StationIdentity.Create();
        using var directory = new DirectoryTestHandler();
        using var blocked = new BlockWithdrawalHandler(directory);
        using var http = new HttpClient(blocked);
        var client = new DirectoryClient(http, DirectoryUrl);
        var announcement = Listing(origin, role: "caster");
        var old = Start(client, origin, announcement);
        DesktopDirectoryRegistration? current = null;
        Task? retirement = null;

        try
        {
            await WaitForSuccessAsync(old, ct);

            var oldOwner = Assert.Single(directory.Directory.ListPage().Items).Owner;

            retirement = old.RetireAsync();
            await blocked.WithdrawalEntered.Task.WaitAsync(ct);
            Assert.False(retirement.IsCompleted);

            // The coordinator need not await retirement before starting the next generation.
            current = Start(client, origin, announcement);
            await WaitForSuccessAsync(current, ct);

            var owners = directory.Directory.ListPage().Items.Select(item => item.Owner).ToArray();

            Assert.Equal(2, owners.Length);
            Assert.Contains(oldOwner, owners);
            Assert.False(retirement.IsCompleted);
            blocked.ReleaseWithdrawal.TrySetResult();
            await retirement.WaitAsync(ct);

            var remaining = Assert.Single(directory.Directory.ListPage().Items).Owner;

            Assert.NotEqual(oldOwner.EndpointId, remaining.EndpointId);
            Assert.Equal(oldOwner.PublisherPublicKey, remaining.PublisherPublicKey);
        }
        finally
        {
            blocked.ReleaseWithdrawal.TrySetResult();
            await (retirement ?? old.RetireAsync());

            if (current is not null)
            {
                await current.RetireAsync();
            }
        }
    }

    [Fact(Timeout = 10000)]
    public async Task SwitchingDirectoryDoesNotWaitForOldWithdrawal()
    {
        var ct = TestContext.Current.CancellationToken;
        using var origin = StationIdentity.Create();
        using var first = new DirectoryTestHandler();
        using var blocked = new BlockWithdrawalHandler(first);
        using var firstHttp = new HttpClient(blocked);
        using var second = new DirectoryTestHandler();
        using var secondHttp = new HttpClient(second);
        var announcement = Listing(origin, role: "caster");
        var old = Start(new DirectoryClient(firstHttp, DirectoryUrl), origin, announcement);
        DesktopDirectoryRegistration? current = null;
        Task? retirement = null;

        try
        {
            await WaitForSuccessAsync(old, ct);
            retirement = old.RetireAsync();
            await blocked.WithdrawalEntered.Task.WaitAsync(ct);

            var newUrl = new Uri("http://localhost:5001");
            var client = new DirectoryClient(secondHttp, newUrl);

            current = new(client, newUrl, false, new(announcement), "Private endpoint",
                StationIdentity.Create, Copy(origin));
            await WaitForSuccessAsync(current, ct);
            Assert.False(retirement.IsCompleted);
            Assert.Single(first.Directory.ListPage().Items);
            Assert.Single(second.Directory.ListPage().Items);
            blocked.ReleaseWithdrawal.TrySetResult();
            await retirement.WaitAsync(ct);
            Assert.Empty(first.Directory.ListPage().Items);
            Assert.Single(second.Directory.ListPage().Items);
        }
        finally
        {
            blocked.ReleaseWithdrawal.TrySetResult();
            await (retirement ?? old.RetireAsync());

            if (current is not null)
            {
                await current.RetireAsync();
            }
        }
    }

    [Fact(Timeout = 10000)]
    public async Task RelayWaitsForVerifiedAudioBeforePublishing()
    {
        var ct = TestContext.Current.CancellationToken;
        using var origin = StationIdentity.Create();
        using var relay = StationIdentity.Create();
        using var handler = new DirectoryTestHandler();
        using var http = new HttpClient(handler);
        var client = new DirectoryClient(http, DirectoryUrl);
        var registration = new DesktopDirectoryRegistration(client, DirectoryUrl, true,
            new(null), "Private endpoint", () => Copy(relay));

        try
        {
            Assert.Equal(RegistrationVisualState.Pending, registration.Status.State);
            await Task.Delay(TimeSpan.FromMilliseconds(1200), ct);
            Assert.Equal(0, handler.ChallengePosts);

            registration.Update(new(Listing(origin)));
            await WaitForSuccessAsync(registration, ct);
            Assert.Equal(relay.PublicKey, Assert.Single(handler.Directory.ListPage().Items).Owner.PublisherPublicKey);
        }
        finally
        {
            await registration.RetireAsync();
        }

        Assert.Empty(handler.Directory.ListPage().Items);
    }

    [Fact(Timeout = 10000)]
    public async Task RetirementCancelsChallengeWithoutSendingWithdrawal()
    {
        var ct = TestContext.Current.CancellationToken;
        using var origin = StationIdentity.Create();
        using var handler = new BlockChallengeHandler();
        using var http = new HttpClient(handler);
        var registration = Start(new DirectoryClient(http, DirectoryUrl), origin, Listing(origin, role: "caster"));

        try
        {
            await handler.Entered.Task.WaitAsync(ct);
        }
        finally
        {
            await registration.RetireAsync();
        }

        Assert.Equal(1, handler.Requests);
    }

    [Fact]
    public void FastFailedRetryRemainsPendingUntilTheDisplayWindowExpires()
    {
        var started = Stopwatch.GetTimestamp();
        string retryMessage = "Retrying registration with directory…";
        var failure = new DirectoryRegistrationStatus("Registration failed: unavailable", RegistrationVisualState.Error)
        {
            RetryStarted = started
        };

        var duringRetry = failure.ForDisplay(started + Stopwatch.Frequency, retryMessage);
        var afterRetry = failure.ForDisplay(started + 2 * Stopwatch.Frequency, retryMessage);
        var initialFailure = failure with { RetryStarted = null };
        var recovered = new DirectoryRegistrationStatus("Registered", RegistrationVisualState.Success);

        Assert.Equal(RegistrationVisualState.Pending, duringRetry.State);
        Assert.Equal(retryMessage, duringRetry.Text);
        Assert.Equal(failure, afterRetry);
        Assert.Equal(initialFailure, initialFailure.ForDisplay(started, retryMessage));
        Assert.Equal(recovered, recovered.ForDisplay(started, retryMessage));
    }

    [Fact(Timeout = 40000)]
    public async Task FailedRegistrationReturnsToPendingOnRetryAndRecovers()
    {
        var ct = TestContext.Current.CancellationToken;
        using var origin = StationIdentity.Create();
        using var directory = new DirectoryTestHandler();
        using var handler = new FailFirstTwoChallengesHandler(directory);
        using var http = new HttpClient(handler);
        var registration = Start(new DirectoryClient(http, DirectoryUrl), origin, Listing(origin, role: "caster"));

        try
        {
            await WaitForStateAsync(registration, RegistrationVisualState.Error, ct);
            await handler.RetryEntered.Task.WaitAsync(ct);

            Assert.Equal(RegistrationVisualState.Pending, registration.Status.State);
            Assert.Equal("Retrying registration with directory…", registration.Status.Text);

            handler.ReleaseRetry.TrySetResult();
            await WaitForStateAsync(registration, RegistrationVisualState.Error, ct);
            await WaitForStateAsync(registration, RegistrationVisualState.Success, ct);

            Assert.Single(directory.Directory.ListPage().Items);
        }
        finally
        {
            handler.ReleaseRetry.TrySetResult();
            await registration.RetireAsync();
        }
    }

    private static async Task WaitForStateAsync(DesktopDirectoryRegistration registration,
        RegistrationVisualState state, CancellationToken ct)
    {
        while (registration.Status.State != state)
        {
            await Task.Delay(20, ct);
        }
    }

    private sealed class FailFirstTwoChallengesHandler(DirectoryTestHandler inner) : DelegatingHandler(inner)
    {
        private int _challenges;

        internal TaskCompletionSource RetryEntered { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        internal TaskCompletionSource ReleaseRetry { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            if (request.RequestUri!.AbsolutePath == "/stations/challenge")
            {
                _challenges++;

                if (_challenges == 1)
                {
                    return new(HttpStatusCode.ServiceUnavailable);
                }

                if (_challenges == 2)
                {
                    RetryEntered.TrySetResult();
                    await ReleaseRetry.Task.WaitAsync(ct);

                    return new(HttpStatusCode.ServiceUnavailable);
                }
            }

            return await base.SendAsync(request, ct);
        }
    }

    private static DesktopDirectoryRegistration Start(DirectoryClient client, StationIdentity origin,
        StationAnnouncement announcement)
        => new(client, DirectoryUrl, false, new(announcement), "Private endpoint", StationIdentity.Create, Copy(origin));

    private static StationIdentity Copy(StationIdentity origin)
    {
        var secret = origin.ExportPrivateKey();

        try
        {
            return StationIdentity.Import(origin.StationId, secret);
        }
        finally
        {
            CryptographicOperations.ZeroMemory(secret);
        }
    }

    private static async Task WaitForSuccessAsync(DesktopDirectoryRegistration registration, CancellationToken ct)
    {
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(ct);

        deadline.CancelAfter(TimeSpan.FromSeconds(5));

        while (registration.Status.State != RegistrationVisualState.Success)
        {
            await Task.Delay(20, deadline.Token);
        }
    }

    private sealed class BlockWithdrawalHandler(DirectoryTestHandler inner) : DelegatingHandler(inner)
    {
        internal TaskCompletionSource WithdrawalEntered { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        internal TaskCompletionSource ReleaseWithdrawal { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            if (request.RequestUri!.AbsolutePath == "/stations")
            {
                // Buffer without consuming the stream used by the inner test directory.
                string json = await request.Content!.ReadAsStringAsync(ct);
                var registration = JsonSerializer.Deserialize(json, NetworkJsonContext.Default.SignedStationRegistration);

                if (registration?.Withdraw == true)
                {
                    WithdrawalEntered.TrySetResult();
                    await ReleaseWithdrawal.Task.WaitAsync(ct);
                }
            }

            return await base.SendAsync(request, ct);
        }
    }

    private sealed class BlockChallengeHandler : HttpMessageHandler
    {
        internal TaskCompletionSource Entered { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        internal int Requests { get; private set; }

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            Requests++;
            Entered.TrySetResult();
            await Task.Delay(Timeout.InfiniteTimeSpan, ct);

            return new(HttpStatusCode.ServiceUnavailable);
        }
    }
}
