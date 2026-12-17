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

namespace OpenWave.Protocol.Identity;

/// <summary>
/// Canonical P-256 SPKI identities. Only the packet ID truncates the SHA-256 digest.
/// </summary>
public static class PublicKeyIdentity
{
    public static bool TryFingerprint(string? publicKey, out string fingerprint, out Guid stationId)
    {
        fingerprint = string.Empty;
        stationId = Guid.Empty;

        if (publicKey is not { Length: > 0 and <= 256 } || !Base64Url.TryDecode(publicKey, out var bytes) ||
            !string.Equals(Base64Url.Encode(bytes), publicKey, StringComparison.Ordinal))
        {
            return false;
        }

        try
        {
            using var key = ECDsa.Create();

            key.ImportSubjectPublicKeyInfo(bytes, out var read);

            if (read != bytes.Length || key.KeySize != 256 ||
                key.ExportParameters(false).Curve.Oid.Value != ECCurve.NamedCurves.nistP256.Oid.Value ||
                !key.ExportSubjectPublicKeyInfo().AsSpan().SequenceEqual(bytes))
            {
                return false;
            }

            var digest = SHA256.HashData(bytes);

            fingerprint = Convert.ToHexStringLower(digest);
            stationId = new Guid(digest.AsSpan(0, 16), bigEndian: true);

            return stationId != Guid.Empty;
        }
        catch (CryptographicException)
        {
            return false;
        }
    }

    public static bool Matches(Guid stationId, string? publicKey)
        => TryFingerprint(publicKey, out _, out var derived) && stationId == derived;
}
