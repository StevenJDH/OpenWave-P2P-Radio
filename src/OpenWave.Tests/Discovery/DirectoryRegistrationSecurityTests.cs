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

using OpenWave.Discovery.Stations;
using OpenWave.Network.Directory;
using OpenWave.Network.Discovery;
using OpenWave.Protocol.Identity;
using Xunit;

namespace OpenWave.Tests.Discovery;

public sealed class DirectoryRegistrationSecurityTests
{
    internal static StationAnnouncement Listing(StationIdentity station, string role = "relay", int port = 43122)
        => new(station.StationId, "Test station", "127.0.0.1", port, station.PublicKey, false, role)
        { Descriptor = StationDescriptor.Sign(station, "Test station", 1) };

    internal static DirectoryRegistrationOwner Owner(
        StationIdentity station,
        StationIdentity publisher,
        string role = "relay")
        => new(station.StationId, station.PublicKey, publisher.PublicKey, Guid.NewGuid(), role);

    internal static DirectoryChallenge Challenge(
        StationDirectory directory,
        DirectoryRegistrationOwner owner,
        DateTimeOffset now)
    {
        Assert.Equal(DirectoryRegistrationResult.ChallengeIssued, directory.IssueChallenge(owner, out var challenge, now));

        return Assert.IsType<DirectoryChallenge>(challenge);
    }

    [Theory]
    [InlineData("caster")]
    [InlineData("relay")]
    public void OnlyTheOwnerCanChangeOrWithdrawItsLease(string role)
    {
        using var station = StationIdentity.Create();
        using var relay = StationIdentity.Create();
        using var attacker = StationIdentity.Create();
        var publisher = role == "caster" ? station : relay;
        var owner = Owner(station, publisher, role);
        var listing = Listing(station, role);
        var directory = new StationDirectory();
        var now = DateTimeOffset.UtcNow;
        var signed = DirectoryRegistrationSignatures.Sign(listing, owner, publisher, Challenge(directory, owner, now));

        Assert.Equal(DirectoryRegistrationResult.Created, directory.Register(signed, out var reply, now));
        Assert.Equal(DirectoryRegistrationResult.Replay, directory.Register(signed, out _, now));

        var next = Assert.IsType<DirectoryChallenge>(reply!.NextChallenge);
        var update = DirectoryRegistrationSignatures.Sign(listing with { Port = 43210 }, owner, publisher, next);
        var otherOwner = Owner(station, attacker);
        var forged = DirectoryRegistrationSignatures.Sign(listing with { Role = "relay" }, otherOwner, attacker,
            Challenge(directory, otherOwner, now));

        Assert.Equal(DirectoryRegistrationResult.InvalidSignature,
            directory.Register(update with { Signature = forged.Signature }, out _, now));
        Assert.Equal(DirectoryRegistrationResult.InvalidSignature,
            directory.Register(update with { Withdraw = true }, out _, now));
        Assert.Equal(listing, Assert.Single(directory.ListPage(clock: now).Items).Announcement);
        Assert.Equal(DirectoryRegistrationResult.Refreshed, directory.Register(update, out reply, now));
        Assert.Equal(43210, Assert.Single(directory.ListPage(clock: now).Items).Announcement.Port);

        var withdrawal = DirectoryRegistrationSignatures.Sign(update.Announcement, owner, publisher, reply!.NextChallenge!, true);

        Assert.Equal(DirectoryRegistrationResult.Withdrawn, directory.Register(withdrawal, out reply, now));
        Assert.Null(reply);
        Assert.Empty(directory.ListPage(clock: now).Items);
    }

    [Fact]
    public void RelayCannotBecomeCasterOrSubstituteStationKey()
    {
        using var origin = StationIdentity.Create();
        using var attacker = StationIdentity.Create();
        var directory = new StationDirectory();

        Assert.Equal(DirectoryRegistrationResult.InvalidSignature,
            directory.IssueChallenge(Owner(origin, attacker, "caster"), out _));
        Assert.Equal(DirectoryRegistrationResult.InvalidSignature,
            directory.IssueChallenge(Owner(origin, attacker) with { StationPublicKey = attacker.PublicKey }, out _));
        Assert.False(PublicKeyIdentity.Matches(origin.StationId, attacker.PublicKey));
        Assert.False(new StationInvite(origin.StationId, "127.0.0.1", 43120, attacker.PublicKey).IsValid());
    }

    [Fact]
    public void SameAddressAndStationMayHaveIndependentOwnersAndSessions()
    {
        using var origin = StationIdentity.Create();
        using var a = StationIdentity.Create();
        using var b = StationIdentity.Create();
        var directory = new StationDirectory();
        var now = DateTimeOffset.UtcNow;
        var listing = Listing(origin);

        foreach (var publisher in new[] { a, b, a })
        {
            var owner = Owner(origin, publisher);
            var signed = DirectoryRegistrationSignatures.Sign(listing, owner, publisher, Challenge(directory, owner, now));

            Assert.Equal(DirectoryRegistrationResult.Created, directory.Register(signed, out _, now));
        }

        Assert.Equal(3, directory.ListPage(clock: now).Items.Length);
    }

    [Fact]
    public async Task CompetingSubmissionsAndDelayedRefreshCannotResurrectLease()
    {
        using var origin = StationIdentity.Create();
        using var relay = StationIdentity.Create();
        var directory = new StationDirectory();
        var owner = Owner(origin, relay);
        var now = DateTimeOffset.UtcNow;
        var listing = Listing(origin);
        var older = Challenge(directory, owner, now);
        var fresh = Challenge(directory, owner, now);
        var signed = DirectoryRegistrationSignatures.Sign(listing, owner, relay, fresh);
        var results = await Task.WhenAll(Enumerable.Range(0, 8).Select(attempt => Task.Run(() =>
            directory.Register(signed, out _, now), TestContext.Current.CancellationToken)));

        Assert.Single(results, result => result == DirectoryRegistrationResult.Created);
        Assert.Equal(7, results.Count(result => result == DirectoryRegistrationResult.Replay));

        var withdraw = DirectoryRegistrationSignatures.Sign(listing, owner, relay, Challenge(directory, owner, now), true);

        Assert.Equal(DirectoryRegistrationResult.Withdrawn, directory.Register(withdraw, out _, now));
        Assert.Equal(DirectoryRegistrationResult.Replay,
            directory.Register(DirectoryRegistrationSignatures.Sign(listing, owner, relay, older), out _, now));
        Assert.Empty(directory.ListPage(clock: now).Items);
    }

    [Fact]
    public void ExpiryAndRestartInvalidateChallengesWithoutExpiringOtherLeasesEarly()
    {
        using var origin = StationIdentity.Create();
        using var relay = StationIdentity.Create();
        var directory = new StationDirectory();
        var owner = Owner(origin, relay);
        var now = DateTimeOffset.UtcNow;
        var signed = DirectoryRegistrationSignatures.Sign(Listing(origin), owner, relay, Challenge(directory, owner, now));

        Assert.Equal(DirectoryRegistrationResult.Replay, new StationDirectory().Register(signed, out _, now));
        Assert.Equal(DirectoryRegistrationResult.Replay, directory.Register(signed, out _, now.AddSeconds(15)));

        var later = now.AddSeconds(16);
        var renewed = DirectoryRegistrationSignatures.Sign(Listing(origin), owner, relay, Challenge(directory, owner, later));

        Assert.Equal(DirectoryRegistrationResult.Created, directory.Register(renewed, out _, later));
        Assert.Single(directory.ListPage(clock: later.AddSeconds(41)).Items);
        Assert.Empty(directory.ListPage(clock: later.AddSeconds(42)).Items);
    }

    [Fact]
    public void ExpiredLeaseIsCreatedAgainEvenBeforeTheNextCleanupSweep()
    {
        using var origin = StationIdentity.Create();
        using var relay = StationIdentity.Create();
        var directory = new StationDirectory(limits: new() { MaxEntries = 1, MaxEntriesPerPublisher = 1 });
        var owner = Owner(origin, relay);
        var listing = Listing(origin);
        var now = DateTimeOffset.UtcNow;
        var signed = DirectoryRegistrationSignatures.Sign(listing, owner, relay, Challenge(directory, owner, now));

        Assert.Equal(DirectoryRegistrationResult.Created, directory.Register(signed, out _, now));

        var beforeExpiry = now.AddSeconds(41);
        var challenge = Challenge(directory, owner, beforeExpiry);

        Assert.Single(directory.ListPage(clock: beforeExpiry).Items);

        var expired = now.AddSeconds(42);
        var renewal = DirectoryRegistrationSignatures.Sign(listing, owner, relay, challenge);

        Assert.Equal(DirectoryRegistrationResult.Created, directory.Register(renewal, out var reply, expired));
        Assert.NotNull(reply!.NextChallenge);
        Assert.Single(directory.ListPage(clock: expired).Items);
    }

    [Fact]
    public void WithdrawalOfAnAbsentLeaseSucceedsWithoutAReplyOrNextChallenge()
    {
        using var origin = StationIdentity.Create();
        using var relay = StationIdentity.Create();
        var directory = new StationDirectory();
        var owner = Owner(origin, relay);
        var now = DateTimeOffset.UtcNow;
        var withdrawal = DirectoryRegistrationSignatures.Sign(Listing(origin), owner, relay,
            Challenge(directory, owner, now), true);

        Assert.Equal(DirectoryRegistrationResult.Withdrawn, directory.Register(withdrawal, out var reply, now));
        Assert.Null(reply);
        Assert.Empty(directory.ListPage(clock: now).Items);
        Assert.Equal(DirectoryRegistrationResult.Replay, directory.Register(withdrawal, out _, now));
    }

    [Fact]
    public void SignatureBindsAllPublishedFields()
    {
        using var station = StationIdentity.Create();
        using var relay = StationIdentity.Create();
        var owner = Owner(station, relay);
        var listing = Listing(station);
        var now = DateTimeOffset.UtcNow;
        var signed = DirectoryRegistrationSignatures.Sign(listing, owner, relay, Challenge(new(), owner, now));

        Assert.True(DirectoryRegistrationSignatures.Verify(signed));

        foreach (var modified in new[]
        {
            signed with { Announcement = listing with { Name = "fake" } },
            signed with { Announcement = listing with { Host = "192.168.1.1" } },
            signed with { Announcement = listing with { Port = 12345 } },
            signed with { Announcement = listing with { IsRecast = true } },
            signed with { Announcement = listing with { Descriptor = null } },
            signed with { Owner = owner with { EndpointId = Guid.NewGuid() } },
            signed with { Challenge = signed.Challenge with { DirectoryInstance = Guid.NewGuid() } },
            signed with { Withdraw = true }
        })
        {
            Assert.False(DirectoryRegistrationSignatures.Verify(modified));
        }
    }
}
