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

using System.Text;
using Xunit;
using OpenWave.Protocol.Identity;
using OpenWave.Protocol.Wire;

namespace OpenWave.Tests.Protocol;

public sealed class TrackMetadataWireTests
{
    [Fact]
    public void SignedTrackRoundTripsWithArtistAndSession()
    {
        using var origin = StationIdentity.Create();
        using var verifier = AudioWire.CreateVerifier(origin.PublicKey);
        var packet = TrackMetadataWire.Encode(origin, 1234, 17, "Blue Horizon", "Example Artist", "Album One");

        Assert.True(TrackMetadataWire.TryReadPrefix(packet, out var station, out var epoch, out var sequence));
        Assert.Equal(origin.StationId, station);
        Assert.Equal(1234UL, epoch);
        Assert.Equal(17u, sequence);
        Assert.True(TrackMetadataWire.TryDecode(packet, verifier, out var decoded));
        Assert.Equal("Blue Horizon", decoded.Title);
        Assert.Equal("Example Artist", decoded.Artist);
        Assert.Equal("Album One", decoded.Album);
    }

    [Theory]
    [InlineData(2)]
    [InlineData(20)]
    [InlineData(28)]
    [InlineData(32)]
    [InlineData(36)] // Signed album length.
    [InlineData(101)]
    [InlineData(102)]
    public void ModificationsInvalidateTheSignatureOrFraming(int offset)
    {
        using var origin = StationIdentity.Create();
        using var verifier = AudioWire.CreateVerifier(origin.PublicKey);
        var packet = TrackMetadataWire.Encode(origin, 1234, 1, "Track", null);

        packet[offset] ^= 0x01;
        Assert.False(TrackMetadataWire.TryDecode(packet, verifier, out _));
    }

    [Fact]
    public void AnotherStationCannotForgeTheTitle()
    {
        using var origin = StationIdentity.Create();
        using var other = StationIdentity.Create();
        using var verifier = AudioWire.CreateVerifier(other.PublicKey);

        Assert.False(TrackMetadataWire.TryDecode(
            TrackMetadataWire.Encode(origin, 1234, 1, "Track"), verifier, out _));
    }

    [Fact]
    public void LongUnicodeMetadataIsBoundedWithoutBreakingUtf8()
    {
        using var origin = StationIdentity.Create();
        using var verifier = AudioWire.CreateVerifier(origin.PublicKey);
        var packet = TrackMetadataWire.Encode(origin, 1234, 1,
            string.Concat(Enumerable.Repeat("🎵", 100)),
            string.Concat(Enumerable.Repeat("é", 120)), string.Concat(Enumerable.Repeat("✨", 120)));

        Assert.InRange(packet.Length, TrackMetadataWire.HeaderSize + 1, TrackMetadataWire.MaxDatagram);
        Assert.True(TrackMetadataWire.TryDecode(packet, verifier, out var decoded));
        Assert.True(Encoding.UTF8.GetByteCount(decoded.Title) <= TrackMetadataWire.MaxTitleBytes);
        Assert.True(Encoding.UTF8.GetByteCount(decoded.Artist!) <= TrackMetadataWire.MaxArtistBytes);
        Assert.True(Encoding.UTF8.GetByteCount(decoded.Album!) <= TrackMetadataWire.MaxAlbumBytes);
        Assert.DoesNotContain('\n', decoded.Title);
    }

    [Fact]
    public void ControlsAreRemovedAndMissingTitleIsRejected()
    {
        using var origin = StationIdentity.Create();
        using var verifier = AudioWire.CreateVerifier(origin.PublicKey);
        var packet = TrackMetadataWire.Encode(origin, 1234, 1, " Safe\n Title ", " Artist\rName ", " Album\nName ");

        Assert.True(TrackMetadataWire.TryDecode(packet, verifier, out var decoded));
        Assert.Equal("Safe Title", decoded.Title);
        Assert.Equal("ArtistName", decoded.Artist);
        Assert.Equal("AlbumName", decoded.Album);
        Assert.Throws<ArgumentException>(() => TrackMetadataWire.Encode(origin, 1234, 1, "\n"));
        Assert.Throws<ArgumentOutOfRangeException>(() => TrackMetadataWire.Encode(origin, 0, 1, "Track"));
        Assert.Throws<ArgumentOutOfRangeException>(() => TrackMetadataWire.Encode(origin, 1, 0, "Track"));
    }

    [Fact]
    public void UnsignedAlbumAlterationOrInvalidAlbumLengthIsRejected()
    {
        using var origin = StationIdentity.Create();
        using var verifier = AudioWire.CreateVerifier(origin.PublicKey);
        var packet = TrackMetadataWire.Encode(origin, 1234, 1, "Track", "Artist", "Album");

        packet[^1] ^= 0x40;
        Assert.False(TrackMetadataWire.TryDecode(packet, verifier, out _));
        packet = TrackMetadataWire.Encode(origin, 1234, 1, "Track", "Artist", "Album");
        packet[37] = 0xff;
        Assert.False(TrackMetadataWire.TryReadPrefix(packet, out _, out _, out _));
    }

    [Fact]
    public void InvalidLengthAndTruncatedPacketsAreRejected()
    {
        using var origin = StationIdentity.Create();
        using var verifier = AudioWire.CreateVerifier(origin.PublicKey);
        var packet = TrackMetadataWire.Encode(origin, 1234, 1, "Track");

        Assert.False(TrackMetadataWire.TryDecode(packet.AsSpan(0, packet.Length - 1), verifier, out _));
        packet[33] = 0xff;
        Assert.False(TrackMetadataWire.TryReadPrefix(packet, out _, out _, out _));
    }
}
