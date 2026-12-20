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

using OpenWave.Desktop.Models;
using OpenWave.Desktop.Services;
using OpenWave.Network.Directory;
using OpenWave.Network.Discovery;
using OpenWave.Protocol.Identity;
using Xunit;

namespace OpenWave.Tests.Desktop;

public sealed class FavoriteDirectoryRefreshTests
{
    private const string Preferred = "https://preferred.example";
    private const string Fallback = "https://discover.example";

    [Fact]
    public async Task PreferredMatchStaysAssociatedAndOnlyUnresolvedFavoritesUseFallback()
    {
        var known = Favorite(Preferred);
        var moved = Favorite(Preferred);
        var unassociated = Favorite(string.Empty);
        var calls = new List<(string Url, Guid[] Ids)>();
        var result = await FavoriteDirectoryRefresh.ReadAsync([known, moved, unassociated], Fallback, (url, ids, ct) =>
        {
            ct.ThrowIfCancellationRequested();
            calls.Add((url, ids.Select(item => item.StationId).ToArray()));

            return Task.FromResult<IReadOnlyList<StationAnnouncement>>(url == Preferred
                ? [Announcement(known)] : [Announcement(moved), Announcement(unassociated)]);
        }, TestContext.Current.CancellationToken);

        Assert.Equal(0, result.Failures);
        Assert.Collection(calls,
            call =>
            {
                Assert.Equal(Preferred, call.Url);
                Assert.Equal(new[] { known.StationId, moved.StationId }, call.Ids);
            },
            call =>
            {
                Assert.Equal(Fallback, call.Url);
                Assert.Equal(new[] { moved.StationId, unassociated.StationId }, call.Ids);
            });
        Assert.False(Learn(known, result));
        Assert.True(Learn(moved, result));
        Assert.True(Learn(unassociated, result));
        Assert.Equal(Preferred, known.DirectoryUrl);
        Assert.Equal(Fallback, moved.DirectoryUrl);
        Assert.Equal(Fallback, unassociated.DirectoryUrl);
    }

    [Fact]
    public async Task PreferredFailureFallsBackButAnUnsuccessfulFallbackKeepsTheSavedSource()
    {
        var moved = Favorite(Preferred);
        var missing = Favorite(Preferred);
        var result = await FavoriteDirectoryRefresh.ReadAsync([moved, missing], Fallback, (url, _, ct) =>
        {
            ct.ThrowIfCancellationRequested();

            if (url == Preferred)
            {
                throw new HttpRequestException("Unavailable");
            }

            return Task.FromResult<IReadOnlyList<StationAnnouncement>>([Announcement(moved)]);
        }, TestContext.Current.CancellationToken);

        Assert.Equal(1, result.Failures);
        Assert.True(Learn(moved, result));
        Assert.False(Learn(missing, result));
        Assert.Equal(Fallback, moved.DirectoryUrl);
        Assert.Equal(Preferred, missing.DirectoryUrl);
    }

    [Fact]
    public async Task EquivalentDirectoryUrlsAreNotRetriedForTheSameIdentity()
    {
        var station = Favorite("https://DISCOVER.example:443/ignored-path");
        var calls = 0;
        var result = await FavoriteDirectoryRefresh.ReadAsync([station], Fallback, (_, _, ct) =>
        {
            ct.ThrowIfCancellationRequested();
            calls++;

            return Task.FromResult<IReadOnlyList<StationAnnouncement>>([]);
        }, TestContext.Current.CancellationToken);

        Assert.Equal(1, calls);
        Assert.Empty(result.Matches);
        Assert.Equal("https://DISCOVER.example:443/ignored-path", station.DirectoryUrl);
    }

    [Fact]
    public async Task NoConfiguredFallbackOnlyQueriesAssociatedFavorites()
    {
        var known = Favorite(Preferred);
        var unknown = Favorite(string.Empty);

        Assert.True(FavoriteDirectoryRefresh.HasSource(known, null));
        Assert.False(FavoriteDirectoryRefresh.HasSource(unknown, null));

        var result = await FavoriteDirectoryRefresh.ReadAsync([known, unknown], null, (url, ids, ct) =>
        {
            ct.ThrowIfCancellationRequested();
            Assert.Equal(Preferred, url);
            Assert.Equal(known.StationId, Assert.Single(ids).StationId);

            return Task.FromResult<IReadOnlyList<StationAnnouncement>>([Announcement(known)]);
        }, TestContext.Current.CancellationToken);

        Assert.Single(result.Matches);
        Assert.False(Learn(known, result));
        Assert.False(Learn(unknown, result));
        Assert.Empty(unknown.DirectoryUrl);

        var noSources = await FavoriteDirectoryRefresh.ReadAsync([unknown], " ", (_, _, _) =>
            throw new InvalidOperationException("No request should be sent."), TestContext.Current.CancellationToken);

        Assert.Empty(noSources.Matches);
        Assert.Equal(0, noSources.Failures);
    }

    [Fact]
    public async Task FallbackLookupsRemainBatchedAndNeverDownloadUnrelatedStations()
    {
        var favorites = Enumerable.Range(0, DirectoryBrowseLimits.MaximumLookupStations + 1)
            .Select(_ => Favorite(string.Empty)).ToArray();
        var sizes = new List<int>();
        var unrelated = Favorite(string.Empty);
        var result = await FavoriteDirectoryRefresh.ReadAsync(favorites, Fallback, (url, ids, ct) =>
        {
            ct.ThrowIfCancellationRequested();
            Assert.Equal(Fallback, url);
            sizes.Add(ids.Length);

            var found = favorites.Where(station => ids.Contains((station.StationId, station.PublicKey)))
                .Select(Announcement).Append(Announcement(unrelated)).ToArray();

            return Task.FromResult<IReadOnlyList<StationAnnouncement>>(found);
        }, TestContext.Current.CancellationToken);

        Assert.Equal(new[] { DirectoryBrowseLimits.MaximumLookupStations, 1 }, sizes);
        Assert.Equal(favorites.Length, result.Matches.Count);
        Assert.False(result.Matches.ContainsKey((unrelated.StationId, unrelated.PublicKey)));
        Assert.All(favorites, station => Assert.True(Learn(station, result)));
    }

    [Fact]
    public async Task AWrongKeyOrConcurrentManualChangeCannotReplaceAnAssociation()
    {
        var station = Favorite(Preferred);
        var other = Favorite(string.Empty);
        var wrongKey = Announcement(station) with { PublicKey = other.PublicKey };
        var result = await FavoriteDirectoryRefresh.ReadAsync([station], Fallback, (_, _, ct) =>
        {
            ct.ThrowIfCancellationRequested();

            return Task.FromResult<IReadOnlyList<StationAnnouncement>>([wrongKey]);
        }, TestContext.Current.CancellationToken);

        Assert.Empty(result.Matches);
        Assert.Equal(Preferred, station.DirectoryUrl);

        var match = new FavoriteDirectoryMatch(Preferred, Fallback, [Announcement(station)]);

        station.DirectoryUrl = "https://manual.example";
        Assert.False(FavoriteDirectoryRefresh.TryLearnAssociation(station, match));
        Assert.Equal("https://manual.example", station.DirectoryUrl);
    }

    [Fact]
    public async Task CancellationDuringPreferredLookupDoesNotStartFallback()
    {
        var station = Favorite(Preferred);
        using var stop = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
        var calls = 0;

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            FavoriteDirectoryRefresh.ReadAsync([station], Fallback, (_, _, ct) =>
            {
                calls++;
                stop.Cancel();
                ct.ThrowIfCancellationRequested();

                return Task.FromResult<IReadOnlyList<StationAnnouncement>>([]);
            }, stop.Token));
        Assert.Equal(1, calls);
        Assert.Equal(Preferred, station.DirectoryUrl);
    }

    [Fact]
    public async Task LearnedAssociationSurvivesPersistenceWithoutChangingTheInvitationOrName()
    {
        var station = Favorite(string.Empty);
        var result = await FavoriteDirectoryRefresh.ReadAsync([station], Fallback, (_, _, ct) =>
        {
            ct.ThrowIfCancellationRequested();

            return Task.FromResult<IReadOnlyList<StationAnnouncement>>([Announcement(station)]);
        }, TestContext.Current.CancellationToken);

        Assert.True(Learn(station, result));

        string folder = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"));

        Directory.CreateDirectory(folder);

        try
        {
            var store = new FavoriteStationStore(Path.Combine(folder, "favorites.json"));

            store.Save([station]);

            var restored = Assert.Single(store.Load());

            Assert.Equal(Fallback, restored.DirectoryUrl);
            Assert.Equal(station.OriginalInvite, restored.OriginalInvite);
            Assert.Equal(station.PublicKey, restored.PublicKey);
            Assert.Equal(station.Name, restored.Name);
        }
        finally
        {
            Directory.Delete(folder, recursive: true);
        }
    }

    [Fact]
    public void TunerSavePrefersTheOriginalDirectoryAndRequiresTheExactStationIdentity()
    {
        var station = Favorite(string.Empty);
        var identity = (station.StationId, station.PublicKey);
        var other = Favorite(string.Empty);
        var sources = new Dictionary<(Guid, string), string> { [identity] = Fallback };

        Assert.Equal(Preferred, FavoriteDirectoryRefresh.ResolveKnownDirectory(identity, identity, Preferred, sources));
        sources.Clear();
        Assert.Equal(Preferred, FavoriteDirectoryRefresh.ResolveKnownDirectory(identity, identity, Preferred, sources));
        Assert.Null(FavoriteDirectoryRefresh.ResolveKnownDirectory((station.StationId, other.PublicKey), identity, Preferred, sources));
        Assert.Null(FavoriteDirectoryRefresh.ResolveKnownDirectory(identity, null, null, sources));
        sources[identity] = Fallback;
        Assert.Equal(Fallback, FavoriteDirectoryRefresh.ResolveKnownDirectory(identity, null, null, sources));
    }

    [Fact]
    public void CompletionFeedbackReportsAssociationsFailuresAndMissingSources()
    {
        Assert.Equal("Refresh complete: 3 listed, 1 unverified.",
            FavoriteDirectoryRefresh.CompletionText(3, 4, 0, 0, 0, false));

        string message = FavoriteDirectoryRefresh.CompletionText(1, 4, 1, 2, 1, true);

        Assert.Contains("1 directory association(s) updated", message, StringComparison.Ordinal);
        Assert.Contains("2 directory request(s) failed", message, StringComparison.Ordinal);
        Assert.Contains("1 favorite(s) without a directory source", message, StringComparison.Ordinal);
        Assert.Contains("LAN scan unavailable", message, StringComparison.Ordinal);
    }

    private static bool Learn(FavoriteStation station, FavoriteDirectoryResult result)
        => result.Matches.TryGetValue((station.StationId, station.PublicKey), out var match) &&
            FavoriteDirectoryRefresh.TryLearnAssociation(station, match);

    private static FavoriteStation Favorite(string url)
    {
        using var identity = StationIdentity.Create();
        var invite = new StationInvite(identity.StationId, "127.0.0.1", 43120, identity.PublicKey);

        return new()
        {
            StationId = identity.StationId,
            PublicKey = identity.PublicKey,
            Name = "My favorite",
            OriginalInvite = invite.ToUri().ToString(),
            DirectoryUrl = url
        };
    }

    private static StationAnnouncement Announcement(FavoriteStation station)
        => new(station.StationId, "Radio", "127.0.0.1", 43120, station.PublicKey, false, "relay");
}
