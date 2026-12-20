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

using System.Security.Cryptography;
using OpenWave.Protocol.Identity;
using OpenWave.Protocol.Wire;
using Xunit;

namespace OpenWave.Tests.Protocol;

public sealed class OriginPacketSignatureTests
{
    [Fact]
    public void BothWireFormatsRetainTheirOriginalSignatureLayout()
    {
        using var origin = StationIdentity.Create();
        using var verifier = AudioWire.CreateVerifier(origin.PublicKey);
        var audio = AudioWire.Encode(origin, 14, [1, 2, 3, 4], isRecast: true, sessionEpoch: 123);
        var metadata = TrackMetadataWire.Encode(origin, 123, 8, "Track", "Artist");

        // Verify independently of OriginPacketSignature, using the existing wire offsets.
        Assert.True(VerifyWireSignature(verifier, audio, signedPrefixSize: 39, headerSize: 103));
        Assert.True(VerifyWireSignature(verifier, metadata, signedPrefixSize: 38, headerSize: 102));
        Assert.True(AudioWire.TryDecode(audio, verifier, out var decodedAudio));
        Assert.True(TrackMetadataWire.TryDecode(metadata, verifier, out var decodedMetadata));
        Assert.Equal(123UL, decodedAudio.SessionEpoch);
        Assert.Equal(123UL, decodedMetadata.SessionEpoch);
    }

    [Fact]
    public void CopyingAnAudioSignatureCannotAuthenticateMetadataOrViceVersa()
    {
        using var origin = StationIdentity.Create();
        using var verifier = AudioWire.CreateVerifier(origin.PublicKey);
        var audio = AudioWire.Encode(origin, 14, [1, 2, 3, 4], isRecast: true, sessionEpoch: 123);
        var metadata = TrackMetadataWire.Encode(origin, 123, 8, "Track", "Artist");

        audio.AsSpan(39, 64).CopyTo(metadata.AsSpan(38, 64));
        Assert.False(TrackMetadataWire.TryDecode(metadata, verifier, out _));

        metadata = TrackMetadataWire.Encode(origin, 123, 8, "Track", "Artist");
        metadata.AsSpan(38, 64).CopyTo(audio.AsSpan(39, 64));
        Assert.False(AudioWire.TryDecode(audio, verifier, out _));
    }

    [Fact]
    public void EditingSignedMetadataAndAudioStillFailsVerification()
    {
        using var origin = StationIdentity.Create();
        using var verifier = AudioWire.CreateVerifier(origin.PublicKey);
        var audio = AudioWire.Encode(origin, 14, [1, 2, 3, 4], isRecast: true, sessionEpoch: 123);
        var metadata = TrackMetadataWire.Encode(origin, 123, 8, "Track", "Artist");

        audio[^1] ^= 1;
        metadata[^1] ^= 1;
        Assert.False(AudioWire.TryDecode(audio, verifier, out _));
        Assert.False(TrackMetadataWire.TryDecode(metadata, verifier, out _));
    }

    [Theory]
    [InlineData(0xff, false)] // Invalid UTF-8.
    [InlineData(0x0a, false)] // Control character.
    [InlineData(0x20, false)] // Leading space.
    [InlineData(0x58, true)]  // Nonstandard standby title.
    public void AValidSignatureDoesNotOverrideMetadataTextRules(byte firstByte, bool standby)
    {
        using var origin = StationIdentity.Create();
        using var verifier = AudioWire.CreateVerifier(origin.PublicKey);
        var packet = TrackMetadataWire.Encode(origin, 1, 1, "Opening", isStandby: standby);
        const int prefix = 38;

        // Sign the test payload as sent so that the decoder reaches text validation.
        packet[TrackMetadataWire.HeaderSize] = firstByte;

        var signature = origin.Sign([.. packet.AsSpan(0, prefix), .. packet.AsSpan(TrackMetadataWire.HeaderSize)]);

        signature.CopyTo(packet, prefix);

        Assert.True(VerifyWireSignature(verifier, packet, prefix, TrackMetadataWire.HeaderSize));
        Assert.False(TrackMetadataWire.TryDecode(packet, verifier, out var metadata));
        Assert.Equal(default, metadata);
    }

    private static bool VerifyWireSignature(ECDsa verifier, byte[] packet,
        int signedPrefixSize, int headerSize)
    {
        var body = new byte[packet.Length - 64];

        packet.AsSpan(0, signedPrefixSize).CopyTo(body);
        packet.AsSpan(headerSize).CopyTo(body.AsSpan(signedPrefixSize));

        return verifier.VerifyData(body, packet.AsSpan(signedPrefixSize, 64),
            HashAlgorithmName.SHA256, DSASignatureFormat.IeeeP1363FixedFieldConcatenation);
    }
}
