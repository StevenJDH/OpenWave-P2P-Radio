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

namespace OpenWave.Protocol.Wire;

public readonly record struct AudioFrame(Guid StationId, uint Sequence, uint Timestamp,
    bool IsRecast, byte[] Opus, ulong SessionEpoch = 0, bool IsStandby = false);

/// <summary>
/// Signed audio: 39-byte header, 64-byte signature, Opus payload.
/// </summary>
/// <remarks>
/// Recast and standby flags are signed into every audio packet and cannot be changed by relays.
/// </remarks>
public static class AudioWire
{
    public const int MaxDatagram = 1200;
    public const int HeaderSize = 103;
    public const int SamplesPerFrame = 960;
    private const byte WireVersion = 1;
    private const int SignedHeaderSize = 39;

    public static byte[] Encode(StationIdentity identity, uint sequence,
        ReadOnlySpan<byte> payload, bool isRecast, ulong sessionEpoch = 1, bool isStandby = false)
    {
        ArgumentOutOfRangeException.ThrowIfGreaterThan(payload.Length, MaxDatagram - HeaderSize);

        if (payload.IsEmpty)
        {
            throw new ArgumentException("Opus frame must not be empty.", nameof(payload));
        }

        if (sessionEpoch == 0)
        {
            throw new ArgumentOutOfRangeException(nameof(sessionEpoch));
        }

        if (isStandby && !isRecast)
        {
            throw new ArgumentException("Standby requires RECAST.", nameof(isStandby));
        }

        var packet = new byte[HeaderSize + payload.Length];

        packet[0] = (byte)'O';
        packet[1] = (byte)'W';
        packet[2] = WireVersion;
        packet[3] = 1;
        packet[4] = (byte)(isStandby ? 3 : isRecast ? 1 : 0);
        identity.StationId.TryWriteBytes(packet.AsSpan(5, 16));
        BinaryPrimitives.WriteUInt32BigEndian(packet.AsSpan(21, 4), sequence);
        BinaryPrimitives.WriteUInt32BigEndian(packet.AsSpan(25, 4), unchecked(sequence * SamplesPerFrame));
        BinaryPrimitives.WriteUInt16BigEndian(packet.AsSpan(29, 2), (ushort)payload.Length);
        BinaryPrimitives.WriteUInt64BigEndian(packet.AsSpan(31, 8), sessionEpoch);
        payload.CopyTo(packet.AsSpan(HeaderSize));
        OriginPacketSignature.Sign(identity, packet, SignedHeaderSize);

        return packet;
    }

    /// <summary>
    /// Checks unsigned packet framing before the expensive ECDSA operation.
    /// </summary>
    /// <remarks>
    /// Values are NOT trusted until TryDecode verifies the signature.
    /// </remarks>
    public static bool TryReadPrefix(ReadOnlySpan<byte> packet,
        out Guid stationId, out uint sequence, out ulong epoch)
    {
        stationId = default;
        sequence = 0;
        epoch = 0;

        if (packet.Length is <= HeaderSize or > MaxDatagram ||
            packet[0] != 'O' || packet[1] != 'W' || packet[2] != WireVersion || packet[3] != 1 ||
            packet[4] is not (0 or 1 or 3) ||
            BinaryPrimitives.ReadUInt16BigEndian(packet.Slice(29, 2)) != packet.Length - HeaderSize)
        {
            return false;
        }

        epoch = BinaryPrimitives.ReadUInt64BigEndian(packet.Slice(31, 8));

        if (epoch == 0)
        {
            return false;
        }

        stationId = new Guid(packet.Slice(5, 16));
        sequence = BinaryPrimitives.ReadUInt32BigEndian(packet.Slice(21, 4));

        return true;
    }

    public static bool TryDecode(ReadOnlySpan<byte> packet, ECDsa verifier, out AudioFrame frame)
    {
        frame = default;

        if (packet.Length is <= HeaderSize or > MaxDatagram ||
            packet[0] != 'O' || packet[1] != 'W' || packet[2] != WireVersion || packet[3] != 1 ||
            packet[4] is not (0 or 1 or 3) ||
            BinaryPrimitives.ReadUInt16BigEndian(packet.Slice(29, 2)) != packet.Length - HeaderSize ||
            BinaryPrimitives.ReadUInt64BigEndian(packet.Slice(31, 8)) == 0)
        {
            return false;
        }

        if (!OriginPacketSignature.Verify(packet, verifier, SignedHeaderSize))
        {
            return false;
        }

        frame = new AudioFrame(new Guid(packet.Slice(5, 16)),
            BinaryPrimitives.ReadUInt32BigEndian(packet.Slice(21, 4)),
            BinaryPrimitives.ReadUInt32BigEndian(packet.Slice(25, 4)),
            (packet[4] & 1) != 0, packet[HeaderSize..].ToArray(),
            BinaryPrimitives.ReadUInt64BigEndian(packet.Slice(31, 8)), packet[4] == 3);

        return true;
    }

    public static ECDsa CreateVerifier(string publicKey)
    {
        if (!Base64Url.TryDecode(publicKey, out var bytes))
        {
            throw new FormatException("Invalid station public key.");
        }

        var result = ECDsa.Create();

        try
        {
            result.ImportSubjectPublicKeyInfo(bytes, out var read);

            if (read != bytes.Length || result.KeySize != 256)
            {
                throw new CryptographicException("Invalid key.");
            }

            return result;
        }
        catch
        {
            result.Dispose();

            throw;
        }
    }
}
