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

using System.Net;

namespace OpenWave.Protocol.Wire;

public enum ControlKind : byte
{
    Join = 1, Accept = 2, Leave = 3, Ping = 4, Busy = 5
}

public readonly record struct ControlFrame(Guid StationId, ControlKind Kind,
    byte Depth, IPEndPoint? Upstream, Guid Nonce = default);

/// <summary>
/// Control frames carry a 128-bit session nonce. It is not an authentication key.
/// </summary>
public static class ControlWire
{
    private const byte WireVersion = 1;
    public static byte[] Encode(ControlFrame message)
    {
        var address = message.Upstream?.Address.GetAddressBytes();

        if (address is not null && address.Length is not (4 or 16))
        {
            throw new ArgumentException("Unsupported IP address.", nameof(message));
        }

        // Control layout: 21-byte prefix, 16-byte session nonce, optional endpoint.
        var bytes = new byte[address is null ? 37 : 40 + address.Length];

        bytes[0] = (byte)'O';
        bytes[1] = (byte)'C';
        bytes[2] = WireVersion;
        bytes[3] = (byte)message.Kind;
        message.StationId.TryWriteBytes(bytes.AsSpan(4, 16));
        bytes[20] = message.Depth;
        message.Nonce.TryWriteBytes(bytes.AsSpan(21, 16));

        if (address is not null)
        {
            bytes[37] = (byte)address.Length;
            address.CopyTo(bytes, 38);
            System.Buffers.Binary.BinaryPrimitives.WriteUInt16BigEndian(
                bytes.AsSpan(38 + address.Length), (ushort)message.Upstream!.Port);
        }

        return bytes;
    }

    public static bool TryDecode(ReadOnlySpan<byte> bytes, out ControlFrame message)
    {
        message = default;

        if (bytes.Length < 37 || bytes[0] != 'O' || bytes[1] != 'C' || bytes[2] != WireVersion ||
            !Enum.IsDefined((ControlKind)bytes[3]))
        {
            return false;
        }

        IPEndPoint? peer = null;

        if (bytes.Length > 37)
        {
            var width = bytes[37];

            if (width is not (4 or 16) || bytes.Length != 40 + width)
            {
                return false;
            }

            var address = new IPAddress(bytes.Slice(38, width));
            var port = System.Buffers.Binary.BinaryPrimitives.ReadUInt16BigEndian(bytes.Slice(38 + width, 2));

            if (port == 0)
            {
                return false;
            }

            peer = new IPEndPoint(address, port);
        }

        message = new ControlFrame(new Guid(bytes.Slice(4, 16)),
            (ControlKind)bytes[3], bytes[20], peer, new Guid(bytes.Slice(21, 16)));

        return true;
    }
}
