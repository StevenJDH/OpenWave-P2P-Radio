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

using System.Buffers.Binary;
using System.Security.Cryptography;
using OpenWave.Protocol.Identity;

namespace OpenWave.Network.Transport;

/// <summary>
/// Versioned, station-bound reverse-uplink control messages.
/// </summary>
public enum ReverseUplinkKind : byte
{
    Hello = 1,
    Challenge = 2,
    Proof = 3,
    Ready = 4,
    KeepAlive = 5,
    Close = 6
}

public readonly record struct ReverseUplinkFrame(ReverseUplinkKind Kind, Guid StationId,
    Guid SessionId, Guid Challenge, ulong Counter);

/// <summary>
/// Authenticated broadcaster-to-relay UDP session setup. Proof, KeepAlive and Close
/// require an origin P-256 signature, but Hello, Challenge and Ready are not authenticated.
/// The relay must pin the expected StationId/public key from its configured invitation.
/// This protocol does not encrypt traffic or authenticate the relay to the caster.
/// </summary>
public static class ReverseUplinkWire
{
    public const int HeaderSize = 60;
    public const int SignedSize = HeaderSize + 64;

    public static bool LooksLike(ReadOnlySpan<byte> datagram)
        => datagram.Length >= 2 && datagram[0] == 'O' && datagram[1] == 'U';

    public static byte[] EncodeUnsigned(ReverseUplinkFrame frame)
    {
        if (frame.Kind is not (ReverseUplinkKind.Hello or ReverseUplinkKind.Challenge or ReverseUplinkKind.Ready))
        {
            throw new ArgumentException("This uplink message requires a station signature.", nameof(frame));
        }

        return CreateHeader(frame);
    }

    public static byte[] EncodeSigned(ReverseUplinkFrame frame, StationIdentity identity)
    {
        if (frame.Kind is not (ReverseUplinkKind.Proof or ReverseUplinkKind.KeepAlive or ReverseUplinkKind.Close) ||
            frame.StationId != identity.StationId)
        {
            throw new ArgumentException("Signed uplink control requires the station's identity.", nameof(frame));
        }

        var header = CreateHeader(frame);
        var signature = identity.Sign(header);

        if (signature.Length != 64)
        {
            throw new CryptographicException("Unexpected P-256 signature size.");
        }

        var result = new byte[SignedSize];

        header.CopyTo(result, 0);
        signature.CopyTo(result, HeaderSize);

        return result;
    }

    private static byte[] CreateHeader(ReverseUplinkFrame frame)
    {
        if (frame.StationId == Guid.Empty || frame.SessionId == Guid.Empty ||
            (frame.Kind != ReverseUplinkKind.Hello && frame.Challenge == Guid.Empty) ||
            (frame.Kind == ReverseUplinkKind.Hello && (frame.Challenge != Guid.Empty || frame.Counter != 0)) ||
            (frame.Kind is ReverseUplinkKind.Challenge or ReverseUplinkKind.Proof && frame.Counter != 0) ||
            (frame.Kind is ReverseUplinkKind.KeepAlive or ReverseUplinkKind.Close && frame.Counter == 0))
        {
            throw new ArgumentException("Invalid reverse-uplink frame fields.", nameof(frame));
        }

        var bytes = new byte[HeaderSize];

        bytes[0] = (byte)'O';
        bytes[1] = (byte)'U';
        bytes[2] = 1;
        bytes[3] = (byte)frame.Kind;
        frame.StationId.TryWriteBytes(bytes.AsSpan(4, 16));
        frame.SessionId.TryWriteBytes(bytes.AsSpan(20, 16));
        frame.Challenge.TryWriteBytes(bytes.AsSpan(36, 16));
        BinaryPrimitives.WriteUInt64BigEndian(bytes.AsSpan(52, 8), frame.Counter);

        return bytes;
    }

    public static bool TryDecode(ReadOnlySpan<byte> bytes, out ReverseUplinkFrame frame)
    {
        frame = default;

        if (bytes.Length < HeaderSize || bytes[0] != 'O' || bytes[1] != 'U' || bytes[2] != 1)
        {
            return false;
        }

        var kind = (ReverseUplinkKind)bytes[3];
        var signed = kind is ReverseUplinkKind.Proof or ReverseUplinkKind.KeepAlive or ReverseUplinkKind.Close;

        if (bytes.Length != (signed ? SignedSize : HeaderSize) ||
            kind is < ReverseUplinkKind.Hello or > ReverseUplinkKind.Close)
        {
            return false;
        }

        var station = new Guid(bytes.Slice(4, 16));
        var session = new Guid(bytes.Slice(20, 16));
        var challenge = new Guid(bytes.Slice(36, 16));
        var counter = BinaryPrimitives.ReadUInt64BigEndian(bytes.Slice(52, 8));

        if (station == Guid.Empty || session == Guid.Empty ||
            (kind == ReverseUplinkKind.Hello && (challenge != Guid.Empty || counter != 0)) ||
            (kind != ReverseUplinkKind.Hello && challenge == Guid.Empty) ||
            (kind is ReverseUplinkKind.Challenge or ReverseUplinkKind.Proof && counter != 0) ||
            (kind is ReverseUplinkKind.KeepAlive or ReverseUplinkKind.Close && counter == 0))
        {
            return false;
        }

        frame = new ReverseUplinkFrame(kind, station, session, challenge, counter);

        return true;
    }

    public static bool VerifySignature(ReadOnlySpan<byte> bytes, ECDsa verifier)
    {
        if (!TryDecode(bytes, out var frame) ||
            frame.Kind is not (ReverseUplinkKind.Proof or ReverseUplinkKind.KeepAlive or ReverseUplinkKind.Close))
        {
            return false;
        }

        return verifier.VerifyData(bytes[..HeaderSize], bytes[HeaderSize..],
            HashAlgorithmName.SHA256, DSASignatureFormat.IeeeP1363FixedFieldConcatenation);
    }
}
