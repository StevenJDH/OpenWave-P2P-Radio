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

using OpenWave.Desktop.ViewModels;
using OpenWave.Discovery.Registration;
using OpenWave.Network.Directory;
using OpenWave.Network.Nodes;
using OpenWave.Protocol.Identity;
using OpenWave.Tests.Discovery;
using Xunit;
using static OpenWave.Tests.Desktop.DesktopSessionFixture;
using static OpenWave.Tests.Discovery.DirectoryRegistrationSecurityTests;

namespace OpenWave.Tests.Desktop;

public sealed class DesktopFavoriteTests
{
    [Fact]
    public async Task FilteredBrowseRecoversAnUnavailableFavoriteWithoutChangingTheSearchResults()
    {
        await using var directory = await LoopbackDirectory.StartAsync();
        await using var origin = new DesktopSessionFixture();
        var station = origin.Shell.Station;

        station.RegistrationDirectoryUrl = directory.Address.AbsoluteUri;
        station.RegisterInDirectory = true;
        await ExecuteAsync(origin.Shell.Caster.GoLiveCommand);
        await origin.WaitUntilAsync(() => station.ShowRegistrationStatusCheck);
        Assert.True(StationInvite.TryParse(station.Invitation, out var direct));
        Assert.NotNull(direct);

        // The saved Relay has no upstream. Only an exact directory lookup can find the Caster.
        await using var relay = new RadioNode(direct, acceptReverseUplink: true);
        await using var session = new DesktopSessionFixture();
        var favorites = session.Shell.Favorites;
        var discover = session.Shell.Discover;
        var saved = direct with { Port = relay.Port };

        relay.Start();
        favorites.Invitation = saved.ToUri().ToString();
        await ExecuteAsync(favorites.AddCommand);
        var row = Assert.Single(favorites.Stations!.Cast<FavoriteStationRowViewModel>());

        await ExecuteAsync(favorites.JoinFavoriteCommand, row);
        Assert.Equal(FavoriteAvailability.Checking, row.Status);
        Assert.Empty(row.Station.LastVerifiedInvite);

        discover.DirectoryUrl = directory.Address.AbsoluteUri;
        discover.SearchText = "No matching station";
        await ExecuteAsync(discover.ScanDirectoryCommand);
        await session.WaitUntilAsync(() => row.Status == FavoriteAvailability.Streaming && session.Audio.Audible > 0);

        Assert.Empty(discover.Stations!.Cast<DiscoveryTreeItemViewModel>());
        Assert.Equal("No matching station", discover.SearchText);
        Assert.Contains($"{direct.Host}:{direct.Port}", session.Shell.PeerDetails);
        Assert.Equal(saved.ToUri().ToString(), Assert.Single(session.Favorites.Load()).OriginalInvite);
    }

    [Fact]
    public async Task PlaybackStartupFailureResetsTheFavoriteAndAllowsAnotherJoin()
    {
        await using var origin = new DesktopSessionFixture();
        await using var session = new DesktopSessionFixture();
        var favorites = session.Shell.Favorites;

        await ExecuteAsync(origin.Shell.Caster.GoLiveCommand);
        favorites.Invitation = origin.Shell.Station.Invitation;
        await ExecuteAsync(favorites.AddCommand);
        var row = Assert.Single(favorites.Stations!.Cast<FavoriteStationRowViewModel>());

        session.Audio.Failures.Enqueue(new UnauthorizedAccessException("Device access denied."));
        await ExecuteAsync(favorites.JoinFavoriteCommand, row);
        Assert.Equal(FavoriteAvailability.Unknown, row.Status);
        Assert.False(session.Shell.CanStopSession);
        Assert.Contains("Device access denied", session.Shell.ConnectionStatus);

        await ExecuteAsync(favorites.JoinFavoriteCommand, row);
        await session.WaitUntilAsync(() => row.Status == FavoriteAvailability.Streaming && session.Audio.Audible > 0);
        Assert.Single(session.Favorites.Load());
    }

    [Theory]
    [InlineData("", "Test station")]
    [InlineData("My preset", "My preset")]
    public async Task RefreshLearnsTheDirectoryAndUpdatesOnlyGeneratedNames(string name, string expected)
    {
        await using var directory = await LoopbackDirectory.StartAsync();
        await using var session = new DesktopSessionFixture();
        using var station = StationIdentity.Create();
        var favorites = session.Shell.Favorites;
        var original = station.CreateInvite("127.0.0.1", 43121);

        favorites.Invitation = original.ToUri().ToString();
        favorites.StationName = name;
        favorites.DirectoryUrl = string.Empty;
        await ExecuteAsync(favorites.AddCommand);
        directory.RegisterCaster(station, "Test station");
        session.Shell.Discover.DirectoryUrl = directory.Address.AbsoluteUri;
        favorites.IncludeLanScan = false;
        await ExecuteAsync(favorites.RefreshCommand);

        var stored = Assert.Single(session.Favorites.Load());
        var row = Assert.Single(favorites.Stations!.Cast<FavoriteStationRowViewModel>());

        Assert.Equal(expected, row.Name);
        Assert.Equal(expected, stored.Name);
        Assert.Equal(directory.Address.AbsoluteUri, stored.DirectoryUrl);
        Assert.Equal(new[] { original, station.CreateInvite("127.0.0.1", 43120) }, stored.Candidates());
        Assert.Empty(stored.LastVerifiedInvite);
    }

    [Fact]
    public async Task FailedRefreshSaveLeavesRoutesUnchangedAndCanBeRetried()
    {
        await using var session = new DesktopSessionFixture();
        using var station = StationIdentity.Create();
        var favorites = session.Shell.Favorites;
        var original = station.CreateInvite("127.0.0.1", 43120);
        var moved = Listing(station, "caster", 43125);

        favorites.Invitation = original.ToUri().ToString();
        favorites.StationName = "Local radio";
        await ExecuteAsync(favorites.AddCommand);
        var row = Assert.Single(favorites.Stations!.Cast<FavoriteStationRowViewModel>());

        session.Shell.Discover.DirectoryUrl = string.Empty;
        session.Nearby.Add(moved);
        favorites.IncludeLanScan = true;

        // A directory at the destination prevents an atomic save on every supported OS.
        string path = Path.Combine(session.Root, "favorites.json");

        File.Move(path, path + ".bak");
        Directory.CreateDirectory(path);
        await ExecuteAsync(favorites.RefreshCommand);
        Assert.Contains("Favorites refresh failed", favorites.FavoriteMessageText);
        Assert.True(favorites.CanFavoriteRefresh);
        Assert.Equal(original, Assert.Single(row.Station.Candidates()));

        Directory.Delete(path);
        File.Move(path + ".bak", path);
        await ExecuteAsync(favorites.RefreshCommand);
        Assert.Contains(moved.ToInvite(), row.Station.Candidates());
        Assert.Contains(moved.ToInvite(), Assert.Single(session.Favorites.Load()).Candidates());
    }

    [Fact]
    public async Task RemovingADiscoveredFavoritePreservesTheSelectedStationAndIgnoresStaleCommands()
    {
        await using var session = new DesktopSessionFixture();
        using var first = StationIdentity.Create();
        using var second = StationIdentity.Create();
        var discover = session.Shell.Discover;
        var favorites = session.Shell.Favorites;

        session.Nearby.Add(Listing(first, "caster", 43120));
        session.Nearby.Add(Listing(second, "caster", 43122));
        await ExecuteAsync(discover.ScanLanCommand);
        var groups = discover.Stations!.Cast<DiscoveryTreeItemViewModel>().ToArray();

        discover.SelectedStation = groups[0];
        await ExecuteAsync(discover.ToggleDiscoveredFavoriteCommand, groups[0]);
        await ExecuteAsync(discover.ToggleDiscoveredFavoriteCommand, groups[1]);
        var removed = favorites.Stations!.Cast<FavoriteStationRowViewModel>().Last();

        await ExecuteAsync(discover.ToggleDiscoveredFavoriteCommand, groups[1]);
        Assert.False(groups[1].IsFavorite);
        Assert.True(groups[0].IsFavorite);
        Assert.Same(groups[0], discover.SelectedStation);

        session.Confirm = true;
        await ExecuteAsync(favorites.RemoveFavoriteCommand, removed);
        await ExecuteAsync(favorites.JoinFavoriteCommand, removed);
        Assert.Empty(session.Audio.Attempts);
        Assert.Equal(groups[0].Group.StationId, Assert.Single(session.Favorites.Load()).StationId);
    }

    [Fact]
    public async Task ReadingAStationPreservesIdentityAndMergesRoutes()
    {
        await using var session = new DesktopSessionFixture();
        using var station = StationIdentity.Create();
        var favorites = session.Shell.Favorites;
        var direct = station.CreateInvite("127.0.0.1", 43120);
        var relay = station.CreateInvite("127.0.0.1", 43122);

        favorites.Invitation = direct.ToUri().ToString();
        favorites.StationName = "  Local radio  ";
        favorites.DirectoryUrl = "https://directory.example";
        await ExecuteAsync(favorites.AddCommand);

        var row = Assert.Single(favorites.Stations!.Cast<FavoriteStationRowViewModel>());

        Assert.Equal("Local radio", row.Name);
        Assert.True(favorites.CanFavoriteRefresh);
        Assert.False(favorites.ShowFavoritesEmptyText);
        Assert.Equal(string.Empty, favorites.Invitation);

        favorites.Invitation = relay.ToUri().ToString();
        favorites.StationName = "Updated name";
        favorites.DirectoryUrl = string.Empty;
        await ExecuteAsync(favorites.AddCommand);

        var stored = Assert.Single(session.Favorites.Load());

        Assert.Equal("Updated name", row.Name);
        Assert.Equal(station.StationId, stored.StationId);
        Assert.Equal("https://directory.example", stored.DirectoryUrl);
        Assert.Equal(new[] { direct, relay }, stored.Candidates());

        await ExecuteAsync(favorites.RemoveFavoriteCommand, row);
        Assert.Single(session.Favorites.Load());
        session.Confirm = true;
        await ExecuteAsync(favorites.RemoveFavoriteCommand, row);
        Assert.Empty(session.Favorites.Load());
        Assert.True(favorites.ShowFavoritesEmptyText);
        Assert.False(favorites.CanFavoriteRefresh);
    }

    [Fact]
    public async Task RejectedInputLeavesTheFavoriteFormEditable()
    {
        await using var session = new DesktopSessionFixture();
        var shell = session.Shell;
        var favorites = shell.Favorites;

        favorites.Invitation = "invalid";
        await ExecuteAsync(favorites.AddCommand);
        Assert.StartsWith("Error", shell.ConnectionStatus);
        Assert.Equal("invalid", favorites.Invitation);

        favorites.Invitation = shell.Station.Invitation;
        favorites.DirectoryUrl = "http://directory.example";
        await ExecuteAsync(favorites.AddCommand);
        Assert.Contains("HTTPS", shell.ConnectionStatus);

        favorites.DirectoryUrl = string.Empty;
        favorites.StationName = new string('a', 81);
        await ExecuteAsync(favorites.AddCommand);
        Assert.Contains("80 characters", shell.ConnectionStatus);
        Assert.Empty(session.Favorites.Load());
        Assert.True(favorites.CanFavoriteAdd);

        favorites.StationName = "Local radio";
        await ExecuteAsync(favorites.AddCommand);
        favorites.IncludeLanScan = false;
        await ExecuteAsync(favorites.RefreshCommand);
        Assert.Contains("No directory sources", favorites.FavoriteMessageText);
        Assert.Equal("Local radio", Assert.Single(session.Favorites.Load()).Name);
    }

    [Fact]
    public async Task TunerTracksFavoritesByStationAcrossEndpointChanges()
    {
        await using var session = new DesktopSessionFixture();
        using var station = StationIdentity.Create();
        var tuner = session.Shell.Tuner;

        tuner.Invitation = "invalid";
        await ExecuteAsync(tuner.JoinCommand);
        Assert.Contains("Invalid openwave", session.Shell.ConnectionStatus);
        Assert.False(tuner.CanTunerFavorite);
        Assert.True(tuner.CanJoin);

        tuner.Invitation = station.CreateInvite("127.0.0.1", 43120).ToUri().ToString();
        Assert.True(tuner.CanTunerFavorite);
        await ExecuteAsync(tuner.ToggleFavoriteCommand);
        Assert.True(session.Starred);
        Assert.Equal(station.StationId, Assert.Single(session.Favorites.Load()).StationId);

        tuner.Invitation = station.CreateInvite("127.0.0.1", 43122).ToUri().ToString();
        Assert.True(session.Starred);
        await ExecuteAsync(tuner.ToggleFavoriteCommand);
        Assert.False(session.Starred);
        Assert.Empty(session.Favorites.Load());
    }

    [Fact]
    public async Task FailedRefreshKeepsThePreviousDirectorySelectionAvailableForFavorites()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var directory = await LoopbackDirectory.StartAsync(new DirectoryLimits { QueryClientPerMinute = 1 });
        await using var session = new DesktopSessionFixture();
        using var station = StationIdentity.Create();
        using var publisher = new DirectoryPublisher(directory.Client, station);
        var discover = session.Shell.Discover;

        Assert.True(await publisher.PublishAsync(Listing(station, "caster", 43120), () => true, ct));
        discover.DirectoryUrl = directory.Address.AbsoluteUri;
        await ExecuteAsync(discover.ScanDirectoryCommand);
        var cached = Assert.Single(discover.Stations!.Cast<DiscoveryTreeItemViewModel>());

        discover.SelectedStation = cached;
        await ExecuteAsync(discover.ScanDirectoryCommand);
        Assert.Contains("Previous results retained", discover.DiscoveryStatusText);
        Assert.Same(cached, discover.SelectedStation);
        Assert.Same(cached, Assert.Single(discover.Stations!.Cast<DiscoveryTreeItemViewModel>()));
        Assert.True(discover.CanTuneSelectedStation);

        await ExecuteAsync(discover.ToggleDiscoveredFavoriteCommand, cached);
        Assert.Equal(station.StationId, Assert.Single(session.Favorites.Load()).StationId);

        discover.SearchText = "another station";
        discover.DirectoryUrl = string.Empty;
        Assert.Empty(discover.Stations!.Cast<DiscoveryTreeItemViewModel>());
        Assert.False(discover.CanTuneSelectedStation);
        Assert.Single(session.Favorites.Load());
    }

    [Fact]
    public async Task DiscoverAndFavoritesFollowPublishedEndpointChanges()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var directory = await LoopbackDirectory.StartAsync();
        await using var session = new DesktopSessionFixture();
        using var station = StationIdentity.Create();
        using var publisher = new DirectoryPublisher(directory.Client, station);
        var listing = Listing(station, "caster", 43120);
        var discover = session.Shell.Discover;
        var favorites = session.Shell.Favorites;

        Assert.True(await publisher.PublishAsync(listing, () => true, ct));
        discover.DirectoryUrl = directory.Address.AbsoluteUri;
        await ExecuteAsync(discover.ScanDirectoryCommand);

        var group = Assert.Single(discover.Stations!.Cast<DiscoveryTreeItemViewModel>());
        var endpoint = Assert.Single(group.Children);

        Assert.Contains(listing.Name, group.Title);
        Assert.True(endpoint.IsCasterEndpoint);
        Assert.Contains("43120", endpoint.Title);
        discover.SelectedStation = endpoint;
        Assert.True(discover.CanTuneSelectedStation);
        await ExecuteAsync(discover.ToggleDiscoveredFavoriteCommand, endpoint);
        Assert.Empty(session.Favorites.Load());
        await ExecuteAsync(discover.ToggleDiscoveredFavoriteCommand, group);
        Assert.True(group.IsFavorite);

        var row = Assert.Single(favorites.Stations!.Cast<FavoriteStationRowViewModel>());

        Assert.Equal(directory.Address.AbsoluteUri, row.Station.DirectoryUrl);
        favorites.IncludeLanScan = false;
        var moved = listing with { Port = 43125 };

        Assert.True(await publisher.PublishAsync(moved, () => true, ct));
        await ExecuteAsync(favorites.RefreshCommand);
        Assert.Equal(FavoriteAvailability.Listed, row.Status);
        Assert.Contains(moved.ToInvite(), Assert.Single(session.Favorites.Load()).Candidates());

        await publisher.WithdrawAsync(ct);
        await ExecuteAsync(favorites.RefreshCommand);
        Assert.Equal(FavoriteAvailability.Unknown, row.Status);

        discover.DirectoryUrl = "http://directory.example";
        Assert.Empty(discover.Stations!.Cast<DiscoveryTreeItemViewModel>());
        Assert.False(discover.CanTuneSelectedStation);
        await ExecuteAsync(discover.ToggleDiscoveredFavoriteCommand, group);
        Assert.Single(session.Favorites.Load());
        await ExecuteAsync(discover.ScanDirectoryCommand);
        Assert.Contains("HTTPS", discover.DiscoveryStatusText);
    }
}
