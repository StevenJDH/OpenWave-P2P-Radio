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
using OpenWave.Protocol.Identity;
using OpenWave.Protocol.Wire;
using Xunit;

namespace OpenWave.Tests.Protocol;

public sealed class DatagramValidationTests
{
    [Fact]
    public void AudioPayloadMustFitExactlyWithinTheDatagramLimit()
    {
        using var origin = StationIdentity.Create();
        using var verifier = AudioWire.CreateVerifier(origin.PublicKey);
        var payload = new byte[AudioWire.MaxDatagram - AudioWire.HeaderSize];
        var packet = AudioWire.Encode(origin, 1, payload, false);

        Assert.Equal(AudioWire.MaxDatagram, packet.Length);
        Assert.True(AudioWire.TryDecode(packet, verifier, out var frame));
        Assert.False(frame.IsProtected);
        Assert.Equal(payload, frame.Opus);
        Assert.Throws<ArgumentOutOfRangeException>(() => AudioWire.Encode(origin, 1, [.. payload, 0], false));
        Assert.Throws<ArgumentException>(() => AudioWire.Encode(origin, 1, [], false));
        Assert.Throws<ArgumentException>(() => AudioWire.Encode(origin, 1, [1], false, isStandby: true));
        Assert.Throws<ArgumentException>(() => AudioWire.Encode(origin, 1, [1], isRecast: false,
            sessionEpoch: 1, isStandby: true, isProtected: true));
        Assert.Throws<ArgumentOutOfRangeException>(() => AudioWire.Encode(origin, 1, [1], false, sessionEpoch: 0));
    }

    [Theory]
    [InlineData(false, false, false, 0)]
    [InlineData(true, false, false, 1)]
    [InlineData(true, true, false, 3)]
    [InlineData(false, false, true, 4)]
    [InlineData(true, false, true, 5)]
    [InlineData(true, true, true, 7)]
    public void AudioFlagsRoundTripWithTheirSignedValues(bool isRecast, bool isStandby, bool isProtected,
        byte expectedFlags)
    {
        using var identity = StationIdentity.Create();
        using var verifier = AudioWire.CreateVerifier(identity.PublicKey);
        var packet = isProtected
            ? AudioWire.Encode(identity, 42, [1], isRecast, 17, isStandby, isProtected: true)
            : AudioWire.Encode(identity, 42, [1], isRecast, 17, isStandby);

        Assert.Equal(104, packet.Length);
        Assert.Equal(expectedFlags, packet[4]);
        Assert.True(AudioWire.TryDecode(packet, verifier, out var frame));
        Assert.Equal(identity.StationId, frame.StationId);
        Assert.Equal(42u, frame.Sequence);
        Assert.Equal(17UL, frame.SessionEpoch);
        Assert.Equal(isRecast, frame.IsRecast);
        Assert.Equal(isStandby, frame.IsStandby);
        Assert.Equal(isProtected, frame.IsProtected);
        Assert.Equal([1], frame.Opus);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void AddingOrRemovingRecordingProtectionInvalidatesTheSignature(bool isProtected)
    {
        using var origin = StationIdentity.Create();
        using var verifier = AudioWire.CreateVerifier(origin.PublicKey);
        var packet = AudioWire.Encode(origin, 1, [1], isRecast: false, sessionEpoch: 1,
            isStandby: false, isProtected: isProtected);

        packet[4] ^= 0x04;

        // Both flag values are valid framing, but only the original value was signed.
        Assert.True(AudioWire.TryReadPrefix(packet, out _, out _, out _));
        Assert.False(AudioWire.TryDecode(packet, verifier, out var frame));
        Assert.Equal(default, frame);
    }

    [Theory]
    [InlineData(3, 0)]    // Unknown frame type.
    [InlineData(4, 2)]    // Standby without RECAST.
    [InlineData(4, 6)]    // Protected standby without RECAST.
    [InlineData(4, 8)]    // Reserved flag.
    [InlineData(4, 0x87)] // Reserved flag combined with protected RECAST standby.
    [InlineData(30, 2)]   // Incorrect payload length.
    [InlineData(38, 0)]   // Zero session epoch.
    public void AudioPrefixAndDecoderRejectInvalidFraming(int offset, byte value)
    {
        using var identity = StationIdentity.Create();
        using var verifier = AudioWire.CreateVerifier(identity.PublicKey);
        var packet = AudioWire.Encode(identity, 1, [1], false);

        packet[offset] = value;
        Assert.False(AudioWire.TryReadPrefix(packet, out var stationId, out _, out _));
        Assert.Equal(Guid.Empty, stationId);
        Assert.False(AudioWire.TryDecode(packet, verifier, out var frame));
        Assert.Equal(default, frame);
    }

    [Fact]
    public void ControlEndpointRequiresExactAddressWidthAndNonzeroPort()
    {
        var frame = new ControlFrame(Guid.NewGuid(), ControlKind.Accept, 1,
            new IPEndPoint(IPAddress.Loopback, 65535), Guid.NewGuid());
        var packet = ControlWire.Encode(frame);

        Assert.True(ControlWire.TryDecode(packet, out var received));
        Assert.Equal(frame, received);
        Assert.False(ControlWire.TryDecode(packet.AsSpan(0, packet.Length - 1), out _));
        Assert.False(ControlWire.TryDecode([.. packet, 0], out _));

        var invalidWidth = (byte[])packet.Clone();

        invalidWidth[37] = 5;
        Assert.False(ControlWire.TryDecode(invalidWidth, out _));

        packet.AsSpan(^2).Clear();
        Assert.False(ControlWire.TryDecode(packet, out _));
    }

    [Theory]
    [InlineData(27)] // Last byte of the epoch.
    [InlineData(31)] // Last byte of the sequence number.
    public void TrackMetadataRequiresANonzeroEpochAndSequence(int offset)
    {
        using var station = StationIdentity.Create();
        var packet = TrackMetadataWire.Encode(station, 1, 1, "Opening");

        packet[offset] = 0;
        Assert.False(TrackMetadataWire.TryReadPrefix(packet, out var stationId, out _, out _));
        Assert.Equal(Guid.Empty, stationId);
    }

    [Fact]
    public void ReplayWindowPreviewDoesNotConsumeTheOldestAdmissibleSequence()
    {
        var window = new SequenceWindow();

        Assert.True(window.Accept(100));
        Assert.True(window.WouldAccept(101));
        Assert.True(window.Accept(101));
        Assert.False(window.WouldAccept(37));
        Assert.False(window.Accept(37));
        Assert.True(window.WouldAccept(38));
        Assert.True(window.Accept(38));
        Assert.False(window.Accept(38));

        window.Reset();
        Assert.True(window.Accept(37));
    }
}
