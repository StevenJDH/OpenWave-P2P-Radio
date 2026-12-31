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

using OpenWave.Discovery.Registration;
using OpenWave.Discovery.Stations;
using OpenWave.Network.Directory;
using OpenWave.Protocol.Identity;
using Xunit;
using static OpenWave.Tests.Discovery.DirectoryRegistrationSecurityTests;

namespace OpenWave.Tests.Discovery;

public sealed class DirectoryRegistrationRateLimiterTests
{
    [Theory(DisableParallelization = true)]
    [InlineData(null, 120)]
    [InlineData("1", 1)]
    [InlineData("1000000", 1000000)]
    [InlineData("0", null)]
    [InlineData("1000001", null)]
    [InlineData("invalid", null)]
    public void ClientRateLimitUsesTheDefaultAndRejectsInvalidOverrides(string? value, int? expected)
    {
        const string variable = "OPENWAVE_DISCOVERY_CLIENT_PER_MINUTE";
        string? original = Environment.GetEnvironmentVariable(variable);

        try
        {
            Environment.SetEnvironmentVariable(variable, value);

            if (expected is int limit)
            {
                Assert.Equal(limit, DirectoryLimits.FromEnvironment().ClientPerMinute);
            }
            else
            {
                var error = Assert.Throws<ArgumentException>(() => DirectoryLimits.FromEnvironment());
                Assert.Contains(variable, error.Message, StringComparison.Ordinal);
            }
        }
        finally
        {
            Environment.SetEnvironmentVariable(variable, original);
        }
    }

    [Fact]
    public void NetworkLimitsRemainBoundedAndReset()
    {
        var directory = new StationDirectory(limits: new() { ClientPerMinute = 2, GlobalPerMinute = 3 });
        var now = DateTimeOffset.UtcNow;

        Assert.True(directory.MayRegister("a", now));
        Assert.True(directory.MayRegister("a", now));
        Assert.False(directory.MayRegister("a", now));
        Assert.True(directory.MayRegister("b", now));
        Assert.False(directory.MayRegister("c", now));
        Assert.True(directory.MayRegister("a", now.AddMinutes(1)));
    }

    [Fact]
    public void PublisherSlotsExpireIndependentlyOfClientAndQueryQuotas()
    {
        var limits = new DirectoryLimits { PublisherPerMinute = 1, MaxPublishers = 1 };
        var limiter = new DirectoryRegistrationRateLimiter(limits);
        var now = DateTimeOffset.UtcNow;

        Assert.Equal(DirectoryAdmissionRejection.None, limiter.AdmitPublisher("a", now));
        Assert.Equal(DirectoryAdmissionRejection.PublisherRate, limiter.AdmitPublisher("a", now));
        Assert.Equal(DirectoryAdmissionRejection.PublisherCapacity, limiter.AdmitPublisher("b", now));

        Assert.Equal(DirectoryAdmissionRejection.None, limiter.AdmitClient("b", now));
        Assert.Equal(DirectoryAdmissionRejection.None, limiter.AdmitQuery("b", now));
        Assert.Equal(DirectoryAdmissionRejection.None, limiter.AdmitPublisher("b", now.AddMinutes(1)));
    }

    [Fact]
    public void PublisherQuotaDoesNotBlockOtherRelaysOfSameStation()
    {
        using var station = StationIdentity.Create();
        var directory = new StationDirectory(limits: new() { PublisherPerMinute = 1 });
        var now = DateTimeOffset.UtcNow;

        for (var index = 0; index < 130; index++)
        {
            using var relay = StationIdentity.Create();
            var owner = Owner(station, relay);
            var signed = DirectoryRegistrationSignatures.Sign(Listing(station), owner, relay, Challenge(directory, owner, now));

            Assert.Equal(DirectoryRegistrationResult.InvalidSignature,
                directory.Register(signed with { Signature = "invalid" }, out _, now));
            Assert.Equal(DirectoryRegistrationResult.Created, directory.Register(signed, out var reply, now));

            var refresh = DirectoryRegistrationSignatures.Sign(Listing(station), owner, relay, reply!.NextChallenge!);

            Assert.Equal(DirectoryRegistrationResult.RateLimited, directory.Register(refresh, out _, now));
        }

        var page = directory.ListPage(station.Fingerprint, limit: 100, clock: now);

        Assert.Equal(100, page.Items.Length);
        Assert.NotNull(page.NextCursor);

        var next = directory.ListPage(station.Fingerprint, page.NextCursor, 100, now);

        Assert.Equal(30, next.Items.Length);
        Assert.Null(next.NextCursor);
        Assert.Empty(page.Items.Select(x => x.Owner).Intersect(next.Items.Select(x => x.Owner)));
    }

    [Fact]
    public void OutstandingChallengesAndStoredEntriesAreBounded()
    {
        using var station = StationIdentity.Create();
        using var relay = StationIdentity.Create();
        var directory = new StationDirectory(limits: new() { MaxChallenges = 1, MaxEntries = 1 });
        var owner = Owner(station, relay);
        var now = DateTimeOffset.UtcNow;
        var token = Challenge(directory, owner, now);

        Assert.Equal(DirectoryRegistrationResult.RateLimited, directory.IssueChallenge(owner, out _, now));

        var signed = DirectoryRegistrationSignatures.Sign(Listing(station), owner, relay, token);

        Assert.Equal(DirectoryRegistrationResult.Created, directory.Register(signed, out var reply, now));
        Assert.NotNull(reply!.NextChallenge);

        var later = now.AddSeconds(16);
        var another = Owner(station, relay);
        var other = DirectoryRegistrationSignatures.Sign(Listing(station), another, relay, Challenge(directory, another, later));

        Assert.Equal(DirectoryRegistrationResult.RateLimited, directory.Register(other, out _, later));
        Assert.Single(directory.ListPage(clock: later).Items);
    }
}
