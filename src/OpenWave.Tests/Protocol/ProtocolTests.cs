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

using Xunit;
using OpenWave.Protocol.Identity;
using OpenWave.Protocol.Wire;

namespace OpenWave.Tests.Protocol;

public sealed class ProtocolTests
{
    [Fact]
    public void SignedAudioRoundTrip()
    {
        using var identity = StationIdentity.Create();
        using var verifier = AudioWire.CreateVerifier(identity.PublicKey);
        var data = AudioWire.Encode(identity, 42, [1, 2, 3, 4], isRecast: true, sessionEpoch: 12345);

        Assert.Equal((byte)1, data[2]);
        Assert.True(AudioWire.TryDecode(data, verifier, out var frame));
        Assert.Equal(identity.StationId, frame.StationId);
        Assert.Equal(42u, frame.Sequence);
        Assert.Equal(12345UL, frame.SessionEpoch);
        Assert.Equal([1, 2, 3, 4], frame.Opus);
        Assert.True(frame.IsRecast);
    }

    [Fact]
    public void UnrecognizedAudioWireVersionIsRejected()
    {
        using var identity = StationIdentity.Create();
        using var verifier = AudioWire.CreateVerifier(identity.PublicKey);
        var packet = AudioWire.Encode(identity, 10, [1, 2, 3], false);

        Assert.Equal((byte)1, packet[2]);
        packet[2] = 2;
        Assert.False(AudioWire.TryReadPrefix(packet, out _, out _, out _));
        Assert.False(AudioWire.TryDecode(packet, verifier, out _));
    }

    [Fact]
    public void TamperedAudioRejected()
    {
        using var identity = StationIdentity.Create();
        using var verifier = AudioWire.CreateVerifier(identity.PublicKey);
        var packet = AudioWire.Encode(identity, 2, [1, 2, 3], false);

        packet[^1] ^= 0xFF;
        Assert.False(AudioWire.TryDecode(packet, verifier, out _));
    }

    [Fact]
    public void TamperedEpochRejected()
    {
        using var identity = StationIdentity.Create();
        using var verifier = AudioWire.CreateVerifier(identity.PublicKey);
        var packet = AudioWire.Encode(identity, 7, [1, 2], false, 1000);

        packet[38] ^= 0x01;
        Assert.False(AudioWire.TryDecode(packet, verifier, out _));
    }

    [Fact]
    public void TamperedRecastFlagRejected()
    {
        using var identity = StationIdentity.Create();
        using var verifier = AudioWire.CreateVerifier(identity.PublicKey);
        var packet = AudioWire.Encode(identity, 1, [1, 2, 3], false);

        packet[4] = 1;
        Assert.False(AudioWire.TryDecode(packet, verifier, out _));
    }

    [Fact]
    public void DifferentKeyRejected()
    {
        using var identity = StationIdentity.Create();
        using var other = StationIdentity.Create();
        using var verifier = AudioWire.CreateVerifier(other.PublicKey);
        var packet = AudioWire.Encode(identity, 1, [9], false);

        Assert.False(AudioWire.TryDecode(packet, verifier, out _));
    }

    [Fact]
    public void InviteRoundTrips()
    {
        using var identity = StationIdentity.Create();
        var invite = identity.CreateInvite("192.168.0.5", 43120);

        Assert.True(StationInvite.TryParse(invite.ToUri().ToString(), out var recovered));
        Assert.Equal(invite, recovered);
    }

    [Theory]
    [InlineData("https://example.com")]
    [InlineData("openwave://join/not-a-guid?host=a&port=5")]
    [InlineData("openwave://join/00000000-0000-0000-0000-000000000000?host=x&port=5&pub=garbage")]
    public void InvalidInvitationsAreRejected(string link)
        => Assert.False(StationInvite.TryParse(link, out _));

    [Fact]
    public void ControlRoundTripsWithFallback()
    {
        var id = Guid.NewGuid();
        var nonce = Guid.NewGuid();
        var frame = new ControlFrame(id, ControlKind.Accept, 3,
            new System.Net.IPEndPoint(System.Net.IPAddress.Parse("192.168.1.7"), 5432), nonce);

        Assert.True(ControlWire.TryDecode(ControlWire.Encode(frame), out var decoded));
        Assert.Equal(frame, decoded);
    }

    [Fact]
    public void UnrecognizedControlWireVersionIsRejected()
    {
        var data = ControlWire.Encode(new ControlFrame(Guid.NewGuid(), ControlKind.Join, 255, null, Guid.NewGuid()));

        Assert.Equal((byte)1, data[2]);
        Assert.True(ControlWire.TryDecode(data, out _));
        data[2] = 2;
        Assert.False(ControlWire.TryDecode(data, out _));
    }

    [Fact]
    public void InvalidControlDataIsRejected()
    {
        Assert.False(ControlWire.TryDecode([0, 1, 2], out _));
        Assert.False(ControlWire.TryDecode(new byte[22], out _));
    }

    [Fact]
    public void PrefixCanBeInspectedWithoutTrustingOrVerifyingIt()
    {
        using var identity = StationIdentity.Create();
        var packet = AudioWire.Encode(identity, 5, [1, 2, 3], false, sessionEpoch: 777);

        Assert.True(AudioWire.TryReadPrefix(packet, out var id, out var sequence, out var epoch));
        Assert.Equal(identity.StationId, id);
        Assert.Equal(5u, sequence);
        Assert.Equal(777UL, epoch);
        packet[0] = 0;
        Assert.False(AudioWire.TryReadPrefix(packet, out _, out _, out _));
    }

    [Fact]
    public void ReplayWindowRejectsDuplicatesAndOldFrames()
    {
        var window = new SequenceWindow();

        Assert.True(window.Accept(50));
        Assert.True(window.Accept(52));
        Assert.True(window.WouldAccept(51));
        Assert.True(window.Accept(51));
        Assert.False(window.WouldAccept(51));
        Assert.False(window.Accept(51));
        Assert.False(window.Accept(52));
        Assert.True(window.Accept(200));
        Assert.False(window.Accept(50));
    }

    [Fact]
    public void ReplayWindowHandlesSequenceWraparound()
    {
        var window = new SequenceWindow();

        Assert.True(window.Accept(uint.MaxValue));
        Assert.True(window.Accept(0));
        Assert.True(window.Accept(1));
        Assert.False(window.Accept(uint.MaxValue));
    }
}
