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
using System.Text;
using OpenWave.Protocol;
using OpenWave.Protocol.Identity;
using OpenWave.Protocol.Wire;

namespace OpenWave.Network.Discovery;

/// <summary>
/// Reusable origin-signed station metadata but never an endpoint authorization.
/// </summary>
public sealed record StationDescriptor(Guid StationId, string PublicKey, string Name,
    ulong Revision, string Signature)
{
    public static StationDescriptor Sign(StationIdentity identity, string name, ulong revision)
    {
        if (name is not { Length: > 0 and <= 80 } || revision == 0)
        {
            throw new ArgumentException("Invalid station metadata.", nameof(name));
        }

        var descriptor = new StationDescriptor(identity.StationId, identity.PublicKey, name, revision, string.Empty);

        return descriptor with { Signature = Base64Url.Encode(identity.Sign(descriptor.SigningBytes())) };
    }

    public bool Verify(Guid stationId, string publicKey)
    {
        if (StationId != stationId || PublicKey != publicKey || Revision == 0 ||
            Name is not { Length: > 0 and <= 80 } || !PublicKeyIdentity.Matches(StationId, PublicKey) ||
            Signature is not { Length: 86 } || !Base64Url.TryDecode(Signature, out var signature) || signature.Length != 64 ||
            Base64Url.Encode(signature) != Signature)
        {
            return false;
        }

        try
        {
            using var key = AudioWire.CreateVerifier(PublicKey);

            return key.VerifyData(SigningBytes(), signature, HashAlgorithmName.SHA256,
                DSASignatureFormat.IeeeP1363FixedFieldConcatenation);
        }
        catch (CryptographicException)
        {
            return false;
        }
    }

    internal void WriteFields(BinaryWriter writer)
    {
        writer.Write(StationId.ToByteArray());
        writer.Write(PublicKey);
        writer.Write(Name);
        writer.Write(Revision);
    }

    private byte[] SigningBytes()
    {
        using var stream = new MemoryStream();
        using var writer = new BinaryWriter(stream, Encoding.UTF8, leaveOpen: true);

        writer.Write("OpenWave.P2P.Radio.StationDescriptor.v1");
        WriteFields(writer);
        writer.Flush();

        return stream.ToArray();
    }
}
