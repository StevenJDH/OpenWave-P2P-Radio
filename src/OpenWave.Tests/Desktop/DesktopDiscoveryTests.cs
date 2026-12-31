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
using OpenWave.Network.Directory;
using OpenWave.Network.Discovery;
using OpenWave.Protocol.Identity;
using OpenWave.Tests.Discovery;
using Xunit;
using static OpenWave.Tests.Desktop.DesktopSessionFixture;

namespace OpenWave.Tests.Desktop;

public sealed class DesktopDiscoveryTests
{
    [Fact]
    public async Task LoadMoreKeepsTheCachedSelectionWhenListingsShiftAndStopsAtFourBatches()
    {
        await using var directory = await LoopbackDirectory.StartAsync();
        await using var session = new DesktopSessionFixture();
        var discover = session.Shell.Discover;
        const int batchSize = DirectoryBrowseLimits.MaximumGroups;

        using var boundary = StationIdentity.Create();
        string boundaryName = $"Radio {batchSize:D3}";

        directory.RegisterCaster(boundary, boundaryName);
        foreach (var index in Enumerable.Range(1, 4 * batchSize).Where(index => index != batchSize))
        {
            using var station = StationIdentity.Create();

            directory.RegisterCaster(station, $"Radio {index:D3}");
        }

        discover.PageSizeIndex = 2;
        discover.DirectoryUrl = directory.Address.AbsoluteUri;
        await ExecuteAsync(discover.ScanDirectoryCommand);
        var stations = discover.Stations!.Cast<DiscoveryTreeItemViewModel>();
        var selected = stations.Last();

        Assert.Equal(boundary.StationId, selected.Group.StationId);
        discover.SelectedStation = selected;
        Assert.True(discover.CanLoadMoreDirectory);

        // A new first result moves the last cached station onto the next directory page.
        using var earlier = StationIdentity.Create();

        directory.RegisterCaster(earlier, "Earlier");
        directory.RegisterCaster(boundary, boundaryName, 43122);
        await ExecuteAsync(discover.LoadMoreDirectoryCommand);
        Assert.Same(selected, discover.SelectedStation);
        Assert.Same(selected, stations.Last());
        Assert.Equal(43120, Assert.Single(selected.Children).Endpoint!.Port);
        discover.NextPageCommand.Execute(null);
        Assert.Equal(batchSize - 1, stations.Count());
        Assert.DoesNotContain(stations, item => item.Group.StationId == selected.Group.StationId);

        await ExecuteAsync(discover.LoadMoreDirectoryCommand);
        await ExecuteAsync(discover.LoadMoreDirectoryCommand);
        Assert.False(discover.CanLoadMoreDirectory);
        Assert.False(discover.ShowLoadMoreDirectory);
        Assert.Contains("Result limit reached", discover.DiscoveryStatusText);
    }

    [Fact]
    public async Task FreshDirectoryBrowseClearsTheTruncatedEndpointsWarning()
    {
        await using var directory = await LoopbackDirectory.StartAsync();
        await using var session = new DesktopSessionFixture();
        using var large = StationIdentity.Create();
        using var small = StationIdentity.Create();
        var discover = session.Shell.Discover;

        for (var index = 0; index <= DirectoryBrowseLimits.MaximumEndpointsPerGroup; index++)
        {
            directory.RegisterCaster(large, "National", 43120 + index);
        }

        directory.RegisterCaster(small, "Local");
        discover.DirectoryUrl = directory.Address.AbsoluteUri;
        await ExecuteAsync(discover.ScanDirectoryCommand);
        var stations = discover.Stations!.Cast<DiscoveryTreeItemViewModel>();
        var group = Assert.Single(stations, item => item.Group.StationId == large.StationId);

        Assert.Equal(DirectoryBrowseLimits.MaximumEndpointsPerGroup, group.Children.Count);
        Assert.Contains("additional endpoints", discover.DiscoveryStatusText);

        discover.SearchText = "Local";
        await ExecuteAsync(discover.ScanDirectoryCommand);
        Assert.Equal(small.StationId, Assert.Single(stations).Group.StationId);
        Assert.DoesNotContain("additional endpoints", discover.DiscoveryStatusText);
    }

    [Fact]
    public async Task LanScanGroupsRoutesFiltersPagesAndClearsAnInvisibleSelection()
    {
        await using var session = new DesktopSessionFixture();
        var discover = session.Shell.Discover;

        session.Shell.ShowDiscoverCommand.Execute(null);
        discover.PageSizeIndex = 0;
        for (var i = 0; i < 12; i++)
        {
            using var station = StationIdentity.Create();
            var broadcast = new StationAnnouncement(station.StationId, $"Radio {i:D2}", "127.0.0.1",
                45000 + i, station.PublicKey, false, "caster");

            session.Nearby.Add(broadcast);
            session.Nearby.Add(broadcast with { Role = "relay", Port = 46000 + i });
        }

        await ExecuteAsync(discover.ScanLanCommand);
        Assert.True(discover.ShowStationPager);
        Assert.Equal("Page 1 of 2", discover.StationPageIndicatorText);
        var first = discover.Stations!.Cast<DiscoveryTreeItemViewModel>().ToArray();

        Assert.Equal(10, first.Length);
        Assert.All(first, item => Assert.Equal(2, item.Children.Count));
        discover.SelectedStation = first[0];
        Assert.True(discover.CanTuneSelectedStation);
        discover.NextPageCommand.Execute(null);
        Assert.Null(discover.SelectedStation);
        Assert.False(discover.CanStationNextPage);
        Assert.Equal("Page 2 of 2", discover.StationPageIndicatorText);
        discover.PreviousPageCommand.Execute(null);
        Assert.False(discover.CanStationPreviousPage);

        discover.SearchText = "Radio 07";
        var match = Assert.Single(discover.Stations!.Cast<DiscoveryTreeItemViewModel>());

        Assert.Equal("Radio 07 (unverified)", match.Group.Name);
        Assert.False(discover.ShowStationPager);
        discover.SearchText = "Unknown";
        Assert.True(discover.ShowStationEmptyMessage);
    }

    [Fact]
    public async Task LanFailureAndEmptyResultsEachLeaveTheScanAvailable()
    {
        await using var session = new DesktopSessionFixture();
        var discover = session.Shell.Discover;

        session.ScanError = new IOException("Unable to listen");
        await ExecuteAsync(discover.ScanLanCommand);
        Assert.Contains("Unable to listen", discover.DiscoveryStatusText);
        Assert.True(discover.CanScanLan);

        session.ScanError = null;
        await ExecuteAsync(discover.ScanLanCommand);
        Assert.Contains("no stations found", discover.DiscoveryStatusText);
        await ExecuteAsync(discover.TuneSelectedCommand);
        Assert.Contains("Select a station", session.Shell.ConnectionStatus);
        Assert.Empty(session.Audio.Attempts);
    }

    [Fact]
    public async Task FavoriteRefreshDistinguishesAListingFromVerifiedPlayback()
    {
        await using var origin = new DesktopSessionFixture();
        await using var session = new DesktopSessionFixture();
        var shell = session.Shell;
        var discover = shell.Discover;
        var favorites = shell.Favorites;

        await ExecuteAsync(origin.Shell.Caster.GoLiveCommand);
        Assert.True(StationInvite.TryParse(origin.Shell.Station.Invitation, out var invite));
        var broadcast = new StationAnnouncement(invite!.StationId, "Nearby", invite.Host, invite.Port,
            invite.PublicKey, false, "caster");

        session.Nearby.Add(broadcast);
        discover.DirectoryUrl = string.Empty;
        await ExecuteAsync(discover.ScanLanCommand);
        var item = Assert.Single(discover.Stations!.Cast<DiscoveryTreeItemViewModel>());

        await ExecuteAsync(discover.ToggleDiscoveredFavoriteCommand, item);
        Assert.True(item.IsFavorite);
        var row = Assert.Single(favorites.Stations!.Cast<FavoriteStationRowViewModel>());

        Assert.Equal("Nearby (unverified)", row.Name);
        favorites.IncludeLanScan = false;
        await ExecuteAsync(favorites.RefreshCommand);
        Assert.Contains("No directory sources", favorites.FavoriteMessageText);
        favorites.IncludeLanScan = true;
        await ExecuteAsync(favorites.RefreshCommand);
        Assert.Equal(FavoriteAvailability.Listed, row.Status);
        Assert.NotNull(row.LastListedUtc);

        session.ScanError = new IOException("Network unavailable");
        await ExecuteAsync(favorites.RefreshCommand);
        Assert.Equal(FavoriteAvailability.Unknown, row.Status);
        session.ScanError = null;
        await ExecuteAsync(favorites.JoinFavoriteCommand, row);
        await session.WaitUntilAsync(() => row.Status == FavoriteAvailability.Streaming && session.Audio.Audible > 0);
        await ExecuteAsync(discover.ScanLanCommand);
        Assert.True(Assert.Single(discover.Stations!.Cast<DiscoveryTreeItemViewModel>()).IsFavorite);
        await ExecuteAsync(shell.StopCommand);
        Assert.NotEqual(FavoriteAvailability.Streaming, row.Status);
        session.Confirm = true;
        await ExecuteAsync(favorites.RemoveFavoriteCommand, row);
        Assert.Empty(session.Favorites.Load());
    }

    [Fact]
    public async Task DirectoryBrowseAndJoinRegisterTheRelayUnderTheSameStation()
    {
        await using var directory = await LoopbackDirectory.StartAsync();
        await using var origin = new DesktopSessionFixture();
        await using var listener = new DesktopSessionFixture();
        var station = origin.Shell.Station;
        var shell = listener.Shell;
        var discover = shell.Discover;

        station.StationName = "Directory Radio";
        station.RegistrationDirectoryUrl = directory.Address.AbsoluteUri;
        station.RegisterInDirectory = true;
        await ExecuteAsync(origin.Shell.Caster.GoLiveCommand);
        await origin.WaitUntilAsync(() => station.ShowRegistrationStatusCheck);
        shell.Station.RegistrationDirectoryUrl = directory.Address.AbsoluteUri;
        shell.Station.RegisterTunerRelays = true;
        discover.DirectoryUrl = directory.Address.AbsoluteUri;
        await ExecuteAsync(discover.ScanDirectoryCommand);
        var item = Assert.Single(discover.Stations!.Cast<DiscoveryTreeItemViewModel>());

        Assert.Equal(station.StationName, item.Group.Name);
        discover.SelectedStation = Assert.Single(item.Children);
        await ExecuteAsync(discover.TuneSelectedCommand);
        await listener.WaitUntilAsync(() => listener.Audio.Audible > 0 && shell.Station.ShowRegistrationStatusCheck);

        var page = await directory.Client.BrowseAsync(null, 1, 10, TestContext.Current.CancellationToken);
        var routes = Assert.Single(page.Stations).Items;

        Assert.Equal(new[] { "caster", "relay" }, routes.Select(route => route.Announcement.Role).Order());
        await ExecuteAsync(discover.ScanDirectoryCommand);
        var refreshed = Assert.Single(discover.Stations!.Cast<DiscoveryTreeItemViewModel>());

        Assert.Equal(2, refreshed.Children.Count);
        await ExecuteAsync(discover.ToggleDiscoveredFavoriteCommand, refreshed);
        shell.Favorites.IncludeLanScan = false;
        await ExecuteAsync(shell.Favorites.RefreshCommand);
        Assert.Single(listener.Favorites.Load());
        await ExecuteAsync(shell.StopCommand);
        await ExecuteAsync(origin.Shell.StopCommand);
        await WaitForEmptyDirectoryAsync(directory);
    }

    [Fact]
    public async Task ApplyingANewDirectoryMovesTheLeaseAndDisablingPublicationWithdrawsIt()
    {
        await using var first = await LoopbackDirectory.StartAsync();
        await using var second = await LoopbackDirectory.StartAsync();
        await using var session = new DesktopSessionFixture();
        var station = session.Shell.Station;

        station.RegistrationDirectoryUrl = first.Address.AbsoluteUri;
        station.RegisterInDirectory = true;
        await ExecuteAsync(session.Shell.Caster.GoLiveCommand);
        await session.WaitUntilAsync(() => station.ShowRegistrationStatusCheck);
        station.RegistrationDirectoryUrl = "http://example.org";
        Assert.False(station.CanApplyRegistrationDirectoryUrl);
        station.RegistrationDirectoryUrl = second.Address.AbsoluteUri;
        Assert.True(station.CanApplyRegistrationDirectoryUrl);
        station.ApplyRegistrationDirectoryUrlCommand.Execute(null);
        await session.WaitUntilAsync(() => station.ShowRegistrationStatusCheck);
        await WaitForEmptyDirectoryAsync(first);

        var page = await second.Client.BrowseAsync(null, 1, 10, TestContext.Current.CancellationToken);

        Assert.Single(page.Stations);
        station.RegisterInDirectory = false;
        await WaitForEmptyDirectoryAsync(second);
        Assert.False(station.ShowRegistrationStatusCheck);
        Assert.True(session.Shell.CanStopSession);
    }

    private static async Task WaitForEmptyDirectoryAsync(LoopbackDirectory directory)
    {
        using var stop = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);

        stop.CancelAfter(TimeSpan.FromSeconds(10));
        while ((await directory.Client.BrowseAsync(null, 1, 10, stop.Token)).TotalCount != 0)
        {
            await Task.Delay(100, stop.Token);
        }
    }
}
