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
using OpenWave.Network.Discovery;
using OpenWave.Protocol;
using OpenWave.Protocol.Identity;
using OpenWave.Protocol.Wire;

namespace OpenWave.Network.Directory;

/// <summary>
/// Stable lease owner: station key, independent publisher key and session endpoint ID.
/// </summary>
public sealed record DirectoryRegistrationOwner(Guid StationId, string StationPublicKey,
    string PublisherPublicKey, Guid EndpointId, string Role)
{
    public bool TryGetKey(out string key, out string stationFingerprint, out string publisherFingerprint)
    {
        key = stationFingerprint = publisherFingerprint = string.Empty;

        if (EndpointId == Guid.Empty || Role is not ("caster" or "relay") ||
            !PublicKeyIdentity.TryFingerprint(StationPublicKey, out stationFingerprint, out var derived) ||
            derived != StationId ||
            !PublicKeyIdentity.TryFingerprint(PublisherPublicKey, out publisherFingerprint, out _) ||
            (Role == "caster") != (PublisherPublicKey == StationPublicKey))
        {
            return false;
        }

        key = $"{stationFingerprint}|{publisherFingerprint}|{EndpointId:N}";

        return true;
    }

    public bool Matches(StationAnnouncement announcement)
        => StationId == announcement.StationId && StationPublicKey == announcement.PublicKey &&
            Role == announcement.Role;
}

/// <summary>
/// Server-issued, single-use 256-bit nonce scoped to one owner and server instance.
/// </summary>
public sealed record DirectoryChallenge(Guid DirectoryInstance, string Nonce)
{
    public bool IsValid() => DirectoryInstance != Guid.Empty &&
        Nonce is { Length: 43 } && Base64Url.TryDecode(Nonce, out var bytes) && bytes.Length == 32 && Base64Url.Encode(bytes) == Nonce;
}

public sealed record SignedStationRegistration(DirectoryRegistrationOwner Owner,
    StationAnnouncement Announcement, DirectoryChallenge Challenge, bool Withdraw, string Signature);

public sealed record DirectoryRegistrationReply(DirectoryChallenge? NextChallenge);
public sealed record DirectoryListing(DirectoryRegistrationOwner Owner, StationAnnouncement Announcement);
public sealed record DirectoryPage(DirectoryListing[] Items, string? NextCursor);

/// <summary>
/// Domain-separated signature over the operation, challenge and complete listing.
/// </summary>
public static class DirectoryRegistrationSignatures
{
    public static SignedStationRegistration Sign(StationAnnouncement announcement,
        DirectoryRegistrationOwner owner, StationIdentity publisher, DirectoryChallenge challenge, bool withdraw = false)
    {
        var unsigned = new SignedStationRegistration(owner, announcement, challenge, withdraw, string.Empty);

        if (publisher.PublicKey != owner.PublisherPublicKey || !IsWellFormed(unsigned))
        {
            throw new ArgumentException("Announcement does not match its publisher identity.", nameof(announcement));
        }

        return unsigned with { Signature = Base64Url.Encode(publisher.Sign(SigningBytes(unsigned))) };
    }

    public static bool Verify(SignedStationRegistration? registration)
    {
        if (registration is null || !IsWellFormed(registration) ||
            registration.Signature is not { Length: 86 } || !Base64Url.TryDecode(registration.Signature, out var signature) || signature.Length != 64 ||
            Base64Url.Encode(signature) != registration.Signature)
        {
            return false;
        }

        try
        {
            using var verifier = AudioWire.CreateVerifier(registration.Owner.PublisherPublicKey);

            return verifier.VerifyData(SigningBytes(registration), signature,
                HashAlgorithmName.SHA256, DSASignatureFormat.IeeeP1363FixedFieldConcatenation);
        }
        catch (CryptographicException)
        {
            return false;
        }
    }

    private static bool IsWellFormed(SignedStationRegistration registration)
        => registration.Owner is { } owner && registration.Announcement is { } announcement &&
            registration.Challenge is { } challenge && challenge.IsValid() &&
            owner.TryGetKey(out _, out _, out _) && owner.Matches(announcement) && announcement.IsValid() &&
            (owner.Role != "caster" || announcement.Descriptor is { } descriptor && descriptor.Name == announcement.Name);

    private static byte[] SigningBytes(SignedStationRegistration registration)
    {
        var owner = registration.Owner;
        var announcement = registration.Announcement;
        using var stream = new MemoryStream();
        using var writer = new BinaryWriter(stream, Encoding.UTF8, leaveOpen: true);

        writer.Write("OpenWave.P2P.Radio.DirectoryRegistration.v1");
        writer.Write(registration.Challenge.DirectoryInstance.ToByteArray());
        writer.Write(registration.Challenge.Nonce);
        writer.Write(registration.Withdraw);
        writer.Write(owner.StationId.ToByteArray());
        writer.Write(owner.StationPublicKey);
        writer.Write(owner.PublisherPublicKey);
        writer.Write(owner.EndpointId.ToByteArray());
        writer.Write(owner.Role);
        writer.Write(announcement.StationId.ToByteArray());
        writer.Write(announcement.PublicKey);
        writer.Write(announcement.Name);
        writer.Write(announcement.Host);
        writer.Write(announcement.Port);
        writer.Write(announcement.IsRecast);
        writer.Write(announcement.Role);
        writer.Write(announcement.AvailableSlots ?? -1);
        writer.Write(announcement.Descriptor is not null);

        if (announcement.Descriptor is { } descriptor)
        {
            descriptor.WriteFields(writer);
            writer.Write(descriptor.Signature);
        }

        writer.Flush();

        return stream.ToArray();
    }
}
