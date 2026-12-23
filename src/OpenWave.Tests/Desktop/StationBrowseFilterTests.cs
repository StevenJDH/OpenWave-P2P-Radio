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

using OpenWave.Desktop.Discovery;
using OpenWave.Network.Discovery;
using OpenWave.Protocol.Identity;
using Xunit;

namespace OpenWave.Tests.Desktop;

public sealed class StationBrowseFilterTests
{
    [Fact]
    public void SearchMatchesNameIdentityAndAnyEndpointWithoutLosingRelayRoutes()
    {
        using var identity = StationIdentity.Create();
        var catalog = new StationDiscoveryCatalog();
        using var other = StationIdentity.Create();

        Add(catalog, identity, "Jazz After Dark", "radio.example.net");
        Add(catalog, identity, "Jazz After Dark", "relay.example.net", role: "relay");
        Add(catalog, other, "Classical Radio", "other.example.net");

        Assert.Same(Assert.Single(StationBrowseFilter.GetPage(catalog.Stations,
            "  jAZZ  ", 1, 10).Stations), catalog.Stations[0]);
        Assert.Same(catalog.Stations[0], Assert.Single(StationBrowseFilter.GetPage(catalog.Stations,
            identity.StationId.ToString("D")[..8], 1, 10).Stations));
        Assert.Same(catalog.Stations[0], Assert.Single(StationBrowseFilter.GetPage(catalog.Stations,
            identity.StationId.ToString("D")[..13].ToUpperInvariant(), 1, 10).Stations));

        var byRelay = Assert.Single(StationBrowseFilter.GetPage(catalog.Stations,
            "RELAY.EXAMPLE.NET:43122", 1, 10).Stations);

        Assert.Equal(2, byRelay.Endpoints.Count);
        Assert.Equal("relay", byRelay.OrderedEndpoints(byRelay.Endpoints[1])[0].Role);
    }

    [Fact]
    public void PaginationSortsByNameAndCountsStationsRatherThanEndpoints()
    {
        var catalog = new StationDiscoveryCatalog();

        for (var index = 29; index >= 0; index--)
        {
            using var identity = StationIdentity.Create();

            Add(catalog, identity, $"Station {index:D2}", $"host{index}.example.net");
            Add(catalog, identity, $"Station {index:D2}", $"relay{index}.example.net", role: "relay");
        }

        var first = StationBrowseFilter.GetPage(catalog.Stations, null, 1, 25);
        var second = StationBrowseFilter.GetPage(catalog.Stations, string.Empty, 2, 25);

        Assert.Equal(30, first.TotalCount);
        Assert.Equal(2, first.PageCount);
        Assert.Equal(25, first.Stations.Count);
        Assert.Equal(1, first.FirstItem);
        Assert.Equal(25, first.LastItem);
        Assert.Equal("Station 00", first.Stations[0].Name);
        Assert.Equal("Station 24", first.Stations[^1].Name);
        Assert.Equal(5, second.Stations.Count);
        Assert.Equal(26, second.FirstItem);
        Assert.Equal(30, second.LastItem);
        Assert.Equal("Station 25", second.Stations[0].Name);
        Assert.All(first.Stations, station => Assert.Equal(2, station.Endpoints.Count));
    }

    [Fact]
    public void PageNumbersClampAndEmptySearchHasNoPhantomResults()
    {
        using var identity = StationIdentity.Create();
        var catalog = new StationDiscoveryCatalog();

        Add(catalog, identity, "Example", "example.net");

        Assert.Equal(1, StationBrowseFilter.GetPage(catalog.Stations, null, 0, 10).PageNumber);
        Assert.Equal(1, StationBrowseFilter.GetPage(catalog.Stations, null, 100, 50).PageNumber);

        var empty = StationBrowseFilter.GetPage(catalog.Stations, "not found", 99, 10);

        Assert.Empty(empty.Stations);
        Assert.Equal(0, empty.TotalCount);
        Assert.Equal(0, empty.FirstItem);
        Assert.Equal(0, empty.LastItem);
        Assert.Equal(1, empty.PageCount);
        Assert.Equal(1, empty.PageNumber);
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            StationBrowseFilter.GetPage(catalog.Stations, null, 1, 5));
    }

    [Fact]
    public void SameNamesAreOrderedDeterministicallyByStationIdentity()
    {
        using var identity = StationIdentity.Create();
        var catalog = new StationDiscoveryCatalog();
        using var other = StationIdentity.Create();
        var ids = new[] { identity.StationId, other.StationId }.OrderBy(id => id).ToArray();

        Add(catalog, identity, "Same name", "host1.example.net");
        Add(catalog, other, "Same name", "host2.example.net");

        var page = StationBrowseFilter.GetPage(catalog.Stations, "same", 1, 10);

        Assert.Equal(ids[0], page.Stations[0].StationId);
        Assert.Equal(ids[1], page.Stations[1].StationId);
    }

    private static void Add(StationDiscoveryCatalog catalog, StationIdentity identity, string name,
        string host, string role = "caster")
        => catalog.Add(new StationAnnouncement(identity.StationId, name, host, role == "relay" ? 43122 : 43120,
            identity.PublicKey, false, role) { Descriptor = StationDescriptor.Sign(identity, name, 1) });
}
