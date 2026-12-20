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
using OpenWave.Protocol;
using OpenWave.Protocol.Identity;
using OpenWave.Protocol.Wire;
using Xunit;

namespace OpenWave.Tests.Protocol;

public sealed class StationIdentityTests
{
    [Fact]
    public void RestoredIdentityMustMatchTheExpectedStation()
    {
        using var origin = StationIdentity.Create();
        using var other = StationIdentity.Create();
        var key = origin.ExportPrivateKey();
        using var restored = StationIdentity.Import(origin.StationId, key);

        Assert.Equal(origin.Fingerprint, restored.Fingerprint);
        Assert.Equal(origin.PublicKey, restored.PublicKey);
        Assert.Throws<CryptographicException>(() => StationIdentity.Import(other.StationId, key));
        Assert.Throws<CryptographicException>(() => StationIdentity.Import([.. key, 0]));
        Assert.Throws<CryptographicException>(() => StationIdentity.Import(key[..^1]));
    }

    [Fact]
    public void UnsupportedCurveIsRejectedForBothSigningAndVerification()
    {
        using var key = ECDsa.Create(ECCurve.NamedCurves.nistP384);
        string encoded = Base64Url.Encode(key.ExportSubjectPublicKeyInfo());

        Assert.Throws<CryptographicException>(() => StationIdentity.Import(key.ExportPkcs8PrivateKey()));
        Assert.Throws<CryptographicException>(() => AudioWire.CreateVerifier(encoded));
        Assert.False(PublicKeyIdentity.TryFingerprint(encoded, out string fingerprint, out var id));
        Assert.Empty(fingerprint);
        Assert.Equal(Guid.Empty, id);
    }

    [Theory]
    [InlineData("A")]
    [InlineData("AA==")]
    [InlineData("A+B/")]
    [InlineData(" ")]
    public void InvalidBase64UrlCannotCreateAVerifier(string text)
    {
        Assert.False(Base64Url.TryDecode(text, out var bytes));
        Assert.Empty(bytes);
        Assert.Throws<FormatException>(() => AudioWire.CreateVerifier(text));
    }

    [Fact]
    public void InvalidPublicKeyDataCannotIdentifyAStation()
    {
        using var identity = StationIdentity.Create();

        Assert.True(Base64Url.TryDecode(identity.PublicKey, out var key));
        Assert.False(PublicKeyIdentity.TryFingerprint(Base64Url.Encode(key[..^1]), out _, out _));
        Assert.False(PublicKeyIdentity.TryFingerprint(Base64Url.Encode([.. key, 0]), out _, out _));
    }

    [Theory]
    [InlineData("host=localhost&port=1&HOST=example.org")]
    [InlineData("host=localhost&port=1&port=2")]
    [InlineData("host=localhost&port=1&pub=other")]
    [InlineData("host=localhost&port=1&extra")]
    [InlineData("host=&port=1")]
    [InlineData("host=localhost&port=invalid")]
    [InlineData("host=localhost&port=65536")]
    [InlineData("host=localhost&port=0")]
    [InlineData("host=local%20host&port=1")]
    [InlineData("host=localhost")]
    [InlineData("port=1")]
    public void InvitationRequiresUnambiguousEndpointAndKey(string query)
    {
        using var origin = StationIdentity.Create();
        string link = $"openwave://join/{origin.StationId:D}?{query}&pub={origin.PublicKey}";

        Assert.False(StationInvite.TryParse(link, out var invite));
        Assert.Null(invite);
    }
}
