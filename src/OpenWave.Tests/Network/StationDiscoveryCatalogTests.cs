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

using OpenWave.Network.Discovery;
using OpenWave.Protocol.Identity;
using Xunit;

namespace OpenWave.Tests.Network;

public sealed class StationDiscoveryCatalogTests
{
    [Fact]
    public void MultipleInterfacesAndRelaysShareOneStationButRetainRoles()
    {
        using var identity = StationIdentity.Create();
        var invite = identity.CreateInvite("192.168.1.100", 43120);
        var first = new StationAnnouncement(invite.StationId, "Same name", "192.168.1.100",
            43120, invite.PublicKey, false, "caster");
        var second = first with { Host = "172.22.64.1" };
        var relay = first with
        {
            Host = "192.168.1.105",
            Port = 43122,
            Role = "relay"
        };
        var catalog = new StationDiscoveryCatalog();

        Assert.True(catalog.Add(first).Changed);
        Assert.False(catalog.Add(first).Changed);
        catalog.Add(second);
        catalog.Add(relay);

        var group = Assert.Single(catalog.Stations);

        Assert.Equal(3, group.Endpoints.Count);
        Assert.Equal(2, group.Endpoints.Count(endpoint => endpoint.Role == "caster"));
        Assert.Equal("relay", group.OrderedEndpoints(relay)[0].Role);
        Assert.All(group.OrderedEndpoints(null).Take(2), endpoint => Assert.Equal("caster", endpoint.Role));
        Assert.Equal(2, group.OrderedEndpoints(null).Count(endpoint => endpoint.Role == "caster"));
    }

    [Fact]
    public void IdenticalNamesAreNotMergedAndMismatchedKeysAreRejected()
    {
        using var identity = StationIdentity.Create();
        using var other = StationIdentity.Create();
        var first = identity.CreateInvite("192.168.1.100", 43120);
        var second = other.CreateInvite("192.168.1.101", 43120);
        var catalog = new StationDiscoveryCatalog();

        catalog.Add(new StationAnnouncement(first.StationId, "Same name", first.Host, first.Port,
            first.PublicKey, false, "caster"));
        catalog.Add(new StationAnnouncement(second.StationId, "Same name", second.Host, second.Port,
            second.PublicKey, false, "caster"));
        Assert.Throws<ArgumentException>(() => catalog.Add(new StationAnnouncement(first.StationId, "Same name", "192.168.1.102", 43120,
            second.PublicKey, false, "caster")));
        Assert.Equal(2, catalog.Stations.Count);
    }

    [Fact]
    public void OnlyOriginDescriptorCanAuthenticateStationName()
    {
        using var identity = StationIdentity.Create();
        var relay = new StationAnnouncement(identity.StationId, "Fake", "127.0.0.1", 43122,
            identity.PublicKey, false, "relay");
        var catalog = new StationDiscoveryCatalog();
        var group = catalog.Add(relay).Group;

        Assert.Equal("Fake (unverified)", group.Name);
        catalog.Add(relay with { Descriptor = StationDescriptor.Sign(identity, "Real station", 2) });
        Assert.Equal("Real station", group.Name);
        catalog.Add(relay with { Descriptor = StationDescriptor.Sign(identity, "Old name", 1) });
        Assert.Equal("Real station", group.Name);
    }
}
