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
using System.Net.Sockets;
using System.Text.Json;
using OpenWave.Network.Directory;
using OpenWave.Network.Discovery;
using OpenWave.Protocol.Identity;
using Xunit;

namespace OpenWave.Tests.Network;

public sealed class LanDiscoveryTests
{
    private static readonly IPEndPoint Sender = new(IPAddress.Loopback, 53000);

    [Fact]
    public void SenderAddressReplacesAdvertisedHostButPreservesListeningPortAndIdentity()
    {
        using var origin = StationIdentity.Create();
        var station = Announcement(origin);
        var packet = LanDiscovery.EncodeAnnouncement(station);

        Assert.NotNull(packet);

        var result = LanDiscovery.DecodeAnnouncement(new UdpReceiveResult(packet, Sender));

        Assert.Equal(station with { Host = Sender.Address.ToString() }, result);
    }

    [Fact]
    public void LongNamesAreCompactedWithoutChangingSignedMetadata()
    {
        using var origin = StationIdentity.Create();
        var station = Announcement(origin, new string('音', 80));

        Assert.True(Serialize(station).Length > 1400);

        var packet = LanDiscovery.EncodeAnnouncement(station);

        Assert.NotNull(packet);
        Assert.InRange(packet.Length, 1, 1400);

        var result = LanDiscovery.DecodeAnnouncement(new UdpReceiveResult(packet, Sender));

        Assert.NotNull(result);
        Assert.Equal(station.Descriptor, result.Descriptor);
        Assert.Equal(origin.CreateInvite(Sender.Address.ToString(), station.Port), result.ToInvite());
    }

    [Fact]
    public void SizeLimitAppliesBeforeParsingEvenWhenTheJsonIsValid()
    {
        using var origin = StationIdentity.Create();
        var encoded = Serialize(Announcement(origin));
        var packet = new byte[1400];

        Array.Fill(packet, (byte)' ');
        encoded.CopyTo(packet, 0);

        Assert.NotNull(LanDiscovery.DecodeAnnouncement(new UdpReceiveResult(packet, Sender)));
        Assert.Null(LanDiscovery.DecodeAnnouncement(new UdpReceiveResult([.. packet, (byte)' '], Sender)));
        Assert.Null(LanDiscovery.DecodeAnnouncement(new UdpReceiveResult("{"u8.ToArray(), Sender)));
        Assert.Null(LanDiscovery.DecodeAnnouncement(new UdpReceiveResult("null"u8.ToArray(), Sender)));
    }

    [Fact]
    public void InvalidEndpointOrDescriptorCannotBePublishedOrAccepted()
    {
        using var origin = StationIdentity.Create();
        using var other = StationIdentity.Create();
        var station = Announcement(origin);

        StationAnnouncement[] invalid =
        [
            station with { Port = 0 },
            station with { AvailableSlots = -1 },
            station with { Role = "listener" },
            station with { Descriptor = StationDescriptor.Sign(other, station.Name, 1) },
            station with { Descriptor = station.Descriptor! with { Name = "Changed" } }
        ];

        foreach (var item in invalid)
        {
            Assert.Throws<ArgumentException>(() => LanDiscovery.EncodeAnnouncement(item));
            Assert.Null(LanDiscovery.DecodeAnnouncement(new UdpReceiveResult(Serialize(item), Sender)));
        }
    }

    private static StationAnnouncement Announcement(StationIdentity origin, string name = "Test radio")
        => new(origin.StationId, name, "station.example", 43120, origin.PublicKey, true, "caster")
        {
            AvailableSlots = 3,
            Descriptor = StationDescriptor.Sign(origin, name, 1)
        };

    private static byte[] Serialize(StationAnnouncement station)
        => JsonSerializer.SerializeToUtf8Bytes(station, NetworkJsonContext.Default.StationAnnouncement);
}
