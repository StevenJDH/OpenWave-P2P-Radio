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
using System.Net;
using System.Security.Cryptography;

namespace OpenWave.Network.Transport;

/// <summary>
/// Parsed, unauthenticated STUN Binding reply (RFC 5389 / RFC 8489).
/// </summary>
public readonly record struct StunBindingReply(IPEndPoint? MappedEndpoint, int? ErrorCode);

/// <summary>
/// Minimal RFC 5389 / RFC 8489 IPv4 STUN Binding client wire format.
/// Verifies transaction IDs, response framing, and FINGERPRINT when present.
/// No STUN credentials, ICE connectivity checks, TURN allocation or IPv6 mapping support.
/// FINGERPRINT is a CRC, not authentication of the responding server.
/// </summary>
public static class StunWire
{
    private const uint MagicCookie = 0x2112A442;
    private const uint FingerprintXor = 0x5354554e;
    private const ushort BindingSuccess = 0x0101;
    private const ushort BindingError = 0x0111;
    private const ushort XorMappedAddress = 0x0020;
    private const ushort ErrorCodeAttribute = 0x0009;
    private const ushort FingerprintAttribute = 0x8028;

    public static byte[] CreateBindingRequest(out byte[] transactionId)
    {
        transactionId = RandomNumberGenerator.GetBytes(12);

        var message = new byte[20];

        BinaryPrimitives.WriteUInt16BigEndian(message.AsSpan(0, 2), 0x0001);
        BinaryPrimitives.WriteUInt32BigEndian(message.AsSpan(4, 4), MagicCookie);
        transactionId.AsSpan().CopyTo(message.AsSpan(8, 12));

        return message;
    }

    /// <summary>
    /// Maintains the existing success-only API for callers and tests.
    /// </summary>
    public static bool TryDecodeBindingResponse(ReadOnlySpan<byte> message,
        ReadOnlySpan<byte> transactionId, out IPEndPoint? mapped)
    {
        mapped = null;

        if (!TryDecodeBindingReply(message, transactionId, out var reply) ||
            reply.ErrorCode is not null || reply.MappedEndpoint is null)
        {
            return false;
        }

        mapped = reply.MappedEndpoint;

        return true;
    }

    /// <summary>
    /// Returns false for unrelated or malformed replies. A valid Binding error response is
    /// returned with ErrorCode populated. The caller must not treat it as a timeout.
    /// </summary>
    public static bool TryDecodeBindingReply(ReadOnlySpan<byte> message,
        ReadOnlySpan<byte> transactionId, out StunBindingReply reply)
    {
        reply = default;

        if (transactionId.Length != 12 || message.Length is < 20 or > 1500)
        {
            return false;
        }

        var messageType = BinaryPrimitives.ReadUInt16BigEndian(message[..2]);

        if (messageType is not (BindingSuccess or BindingError) ||
            BinaryPrimitives.ReadUInt32BigEndian(message.Slice(4, 4)) != MagicCookie ||
            !message.Slice(8, 12).SequenceEqual(transactionId))
        {
            return false;
        }

        var bodyLength = BinaryPrimitives.ReadUInt16BigEndian(message.Slice(2, 2));

        if ((bodyLength & 3) != 0 || bodyLength + 20 != message.Length)
        {
            return false;
        }

        IPEndPoint? mapped = null;
        int? errorCode = null;
        var seenXorAddress = false;

        // Reuse one four-byte buffer for mapped IPv4 addresses. Stackalloc inside
        // the attribute loop can grow the stack on malformed or long responses.
        Span<byte> address = stackalloc byte[4];

        for (var offset = 20; offset < message.Length;)
        {
            if (message.Length - offset < 4)
            {
                return false;
            }

            var type = BinaryPrimitives.ReadUInt16BigEndian(message.Slice(offset, 2));
            var length = BinaryPrimitives.ReadUInt16BigEndian(message.Slice(offset + 2, 2));
            var paddedEnd = offset + 4 + ((length + 3) & ~3);

            if (paddedEnd > message.Length)
            {
                return false;
            }

            var value = message.Slice(offset + 4, length);

            if (type == FingerprintAttribute)
            {
                // FINGERPRINT must be exactly four bytes and the final attribute.
                if (length != 4 || paddedEnd != message.Length ||
                    BinaryPrimitives.ReadUInt32BigEndian(value) !=
                    (ComputeCrc32(message[..offset]) ^ FingerprintXor))
                {
                    return false;
                }
            }
            else if (type == XorMappedAddress && messageType == BindingSuccess)
            {
                if (seenXorAddress)
                {
                    return false;
                }

                seenXorAddress = true;

                // IPv6 (20-byte) mappings are not supported by this IPv4 socket.
                if (length == 8 && value[0] == 0 && value[1] == 1)
                {
                    var port = BinaryPrimitives.ReadUInt16BigEndian(value.Slice(2, 2)) ^
                        (ushort)(MagicCookie >> 16);

                    if (port == 0)
                    {
                        return false;
                    }

                    for (var i = 0; i < 4; i++)
                    {
                        address[i] = (byte)(value[4 + i] ^ message[4 + i]);
                    }

                    mapped = new IPEndPoint(new IPAddress(address), port);
                }
                else if (length != 20 || value[1] != 2 || value[0] != 0)
                {
                    return false;
                }
            }
            else if (type == ErrorCodeAttribute && messageType == BindingError)
            {
                if (errorCode is not null || length < 4)
                {
                    return false;
                }

                var errorClass = value[2] & 0x07;
                var errorNumber = value[3];

                if (errorClass is < 3 or > 6 || errorNumber > 99)
                {
                    return false;
                }

                errorCode = errorClass * 100 + errorNumber;
            }

            offset = paddedEnd;
        }

        if (messageType == BindingSuccess)
        {
            if (mapped is null)
            {
                return false;
            }
        }
        else if (errorCode is null)
        {
            return false;
        }

        reply = new StunBindingReply(mapped, errorCode);

        return true;
    }

    // IEEE/ITU V.42 CRC-32, matching RFC 5389 section 15.5 / RFC 8489 section 14.7.
    private static uint ComputeCrc32(ReadOnlySpan<byte> message)
    {
        uint crc = 0xffffffff;

        foreach (var item in message)
        {
            crc ^= item;

            for (var bit = 0; bit < 8; bit++)
            {
                crc = (crc & 1) != 0 ? (crc >> 1) ^ 0xedb88320u : crc >> 1;
            }
        }

        return ~crc;
    }
}
