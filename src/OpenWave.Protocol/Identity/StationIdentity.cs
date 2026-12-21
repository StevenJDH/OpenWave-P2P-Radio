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


// Ignore Spelling: pkcs

using System.Security.Cryptography;

namespace OpenWave.Protocol.Identity;

/// <summary>
/// Broadcaster signing identity. The private key must never be included in an invitation.
/// </summary>
public sealed class StationIdentity : IDisposable
{
    private readonly ECDsa _signer;
    private readonly Lock _signingGate = new();

    public Guid StationId { get; }
    public string PublicKey { get; }

    private StationIdentity(ECDsa signer)
    {
        _signer = signer;
        PublicKey = Base64Url.Encode(signer.ExportSubjectPublicKeyInfo());

        if (!PublicKeyIdentity.TryFingerprint(PublicKey, out var fingerprint, out var id))
        {
            throw new CryptographicException("Invalid P-256 signing identity.");
        }

        StationId = id;
        Fingerprint = fingerprint;
    }

    public string Fingerprint { get; }

    public static StationIdentity Create()
    {
        var signer = ECDsa.Create(ECCurve.NamedCurves.nistP256);

        try
        {
            return new StationIdentity(signer);
        }
        catch
        {
            signer.Dispose();

            throw;
        }
    }

    /// <summary>
    /// Restores the same station ID and public key from locally stored PKCS#8 key material.
    /// </summary>
    public static StationIdentity Import(Guid stationId, ReadOnlySpan<byte> pkcs8)
    {
        var identity = Import(pkcs8);

        if (identity.StationId == stationId)
        {
            return identity;
        }

        identity.Dispose();

        throw new CryptographicException("Station ID does not match the signing key.");
    }

    /// <summary>
    /// Restores the signing key and derives its station ID and fingerprint.
    /// </summary>
    public static StationIdentity Import(ReadOnlySpan<byte> pkcs8)
    {
        var signer = ECDsa.Create();

        try
        {
            signer.ImportPkcs8PrivateKey(pkcs8, out var read);

            if (read != pkcs8.Length || signer.KeySize != 256 ||
                signer.ExportParameters(false).Curve.Oid.Value != ECCurve.NamedCurves.nistP256.Oid.Value)
            {
                throw new CryptographicException("Station identity is not a P-256 private key.");
            }

            return new StationIdentity(signer);
        }
        catch
        {
            signer.Dispose();

            throw;
        }
    }

    /// <summary>
    /// Sensitive private key bytes. Persist to a user-only file and never transmit or log.
    /// </summary>
    public byte[] ExportPrivateKey()
    {
        lock (_signingGate)
        {
            return _signer.ExportPkcs8PrivateKey();
        }
    }

    public byte[] Sign(ReadOnlySpan<byte> message)
    {
        // Directory publication and signed UDP audio/metadata share the Caster key.
        lock (_signingGate)
        {
            return _signer.SignData(message, HashAlgorithmName.SHA256,
                DSASignatureFormat.IeeeP1363FixedFieldConcatenation);
        }
    }

    public StationInvite CreateInvite(string host, int port)
        => new(StationId, host, port, PublicKey);

    public void Dispose() => _signer.Dispose();
}
