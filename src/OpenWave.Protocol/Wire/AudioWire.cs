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
    bool IsRecast, byte[] Opus, ulong SessionEpoch = 0, bool IsStandby = false)
{
    /// <summary>
    /// The origin requests a recording restriction. This flag alone does not enforce it.
    /// </summary>
    public bool IsProtected { get; init; }
}

/// <summary>
/// Signed audio: 39-byte header, 64-byte signature, Opus payload.
/// </summary>
/// <remarks>
/// Recast, standby, and recording protection flags are signed into every audio packet and cannot be changed by relays.
/// </remarks>
public static class AudioWire
{
    public const int MaxDatagram = 1200;
    public const int HeaderSize = 103;
    public const int SamplesPerFrame = 960;
    private const byte WireVersion = 0x01;
    private const int SignedHeaderSize = 39;

    private const byte RecastFlag = 0x01;
    private const byte StandbyFlag = 0x02;
    private const byte ProtectedFlag = 0x04;

    private const byte LiveMode = 0x00;
    private const byte RecastMode = RecastFlag;
    private const byte RecastStandbyMode = RecastFlag | StandbyFlag;

    public static byte[] Encode(StationIdentity identity, uint sequence,
        ReadOnlySpan<byte> payload, bool isRecast, ulong sessionEpoch = 1, bool isStandby = false)
        => Encode(identity, sequence, payload, isRecast, sessionEpoch, isStandby, isProtected: false);

    /// <summary>
    /// Encodes a signed audio frame with the specified recording protection flag.
    /// </summary>
    public static byte[] Encode(StationIdentity identity, uint sequence, ReadOnlySpan<byte> payload,
        bool isRecast, ulong sessionEpoch, bool isStandby, bool isProtected)
    {
        ArgumentOutOfRangeException.ThrowIfGreaterThan(payload.Length, MaxDatagram - HeaderSize);

        if (payload.IsEmpty)
        {
            throw new ArgumentException("Opus frame must not be empty.", nameof(payload));
        }

        ArgumentOutOfRangeException.ThrowIfZero(sessionEpoch);

        var flags = EncodeMode(isRecast, isStandby);

        if (isProtected)
        {
            flags |= ProtectedFlag;
        }

        var packet = new byte[HeaderSize + payload.Length];

        packet[0] = (byte)'O';
        packet[1] = (byte)'W';
        packet[2] = WireVersion;
        packet[3] = 1;
        packet[4] = flags;
        identity.StationId.TryWriteBytes(packet.AsSpan(5, 16));
        BinaryPrimitives.WriteUInt32BigEndian(packet.AsSpan(21, 4), sequence);
        BinaryPrimitives.WriteUInt32BigEndian(packet.AsSpan(25, 4), unchecked(sequence * SamplesPerFrame));
        BinaryPrimitives.WriteUInt16BigEndian(packet.AsSpan(29, 2), (ushort)payload.Length);
        BinaryPrimitives.WriteUInt64BigEndian(packet.AsSpan(31, 8), sessionEpoch);
        payload.CopyTo(packet.AsSpan(HeaderSize));
        OriginPacketSignature.Sign(identity, packet, SignedHeaderSize);

        return packet;
    }

    private static byte EncodeMode(bool isRecast, bool isStandby)
        => (isRecast, isStandby) switch
        {
            (false, false) => LiveMode,
            (true, false) => RecastMode,
            (true, true) => RecastStandbyMode,
            _ => throw new ArgumentException("Standby requires RECAST.", nameof(isStandby))
        };

    // Strip only the independent protection bit so unknown bits still fail validation.
    private static byte GetMode(byte flags) => (byte)(flags & ~ProtectedFlag);

    /// <summary>
    /// Checks unsigned packet framing before the expensive ECDSA operation.
    /// </summary>
    /// <remarks>
    /// Values are NOT trusted until TryDecode verifies the signature.
    /// </remarks>
    public static bool TryReadPrefix(ReadOnlySpan<byte> packet,
        out Guid stationId, out uint sequence, out ulong epoch)
    {
        stationId = Guid.Empty;
        sequence = 0;
        epoch = 0;

        if (packet.Length is <= HeaderSize or > MaxDatagram ||
            packet[0] != 'O' || packet[1] != 'W' || packet[2] != WireVersion || packet[3] != 1 ||
            GetMode(packet[4]) is not (LiveMode or RecastMode or RecastStandbyMode) ||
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

        if (!TryReadPrefix(packet, out var stationId, out var sequence, out var epoch) ||
            !OriginPacketSignature.Verify(packet, verifier, SignedHeaderSize))
        {
            return false;
        }

        var flags = packet[4];
        var mode = GetMode(flags);

        frame = new AudioFrame(stationId, sequence,
            BinaryPrimitives.ReadUInt32BigEndian(packet.Slice(25, 4)),
            mode != LiveMode, packet[HeaderSize..].ToArray(), epoch, mode == RecastStandbyMode)
        {
            IsProtected = (flags & ProtectedFlag) != 0
        };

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
