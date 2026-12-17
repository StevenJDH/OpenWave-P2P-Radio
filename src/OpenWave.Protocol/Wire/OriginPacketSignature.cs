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

namespace OpenWave.Protocol.Wire;

/// <summary>
/// Shared origin-signature framing for audio and track metadata. Each wire format
/// retains its own header validation and replay rules.
/// </summary>
internal static class OriginPacketSignature
{
    internal const int SignatureSize = 64;

    // Packet layout: signed prefix | signature | signed payload.
    internal static void Sign(StationIdentity identity, Span<byte> packet, int signedPrefixSize)
    {
        ValidateLayout(packet.Length, signedPrefixSize);

        var signature = identity.Sign(CreateSignedBody(packet, signedPrefixSize));

        if (signature.Length != SignatureSize)
        {
            throw new CryptographicException("Unexpected P-256 signature size.");
        }

        signature.CopyTo(packet.Slice(signedPrefixSize, SignatureSize));
    }

    internal static bool Verify(ReadOnlySpan<byte> packet, ECDsa verifier, int signedPrefixSize)
        => signedPrefixSize >= 0 && packet.Length >= signedPrefixSize + SignatureSize &&
            verifier.VerifyData(CreateSignedBody(packet, signedPrefixSize),
                packet.Slice(signedPrefixSize, SignatureSize), HashAlgorithmName.SHA256,
                DSASignatureFormat.IeeeP1363FixedFieldConcatenation);

    private static void ValidateLayout(int packetLength, int signedPrefixSize)
    {
        if (signedPrefixSize < 0 || packetLength < signedPrefixSize + SignatureSize)
        {
            throw new ArgumentOutOfRangeException(nameof(signedPrefixSize));
        }
    }

    private static byte[] CreateSignedBody(ReadOnlySpan<byte> packet, int signedPrefixSize)
    {
        var result = new byte[packet.Length - SignatureSize];

        packet[..signedPrefixSize].CopyTo(result);
        packet[(signedPrefixSize + SignatureSize)..].CopyTo(result.AsSpan(signedPrefixSize));

        return result;
    }
}
