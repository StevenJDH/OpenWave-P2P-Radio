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

using System.Net.Sockets;

namespace OpenWave.Network.Transport;

/// <summary>
/// Exclusively owns a local Caster UDP endpoint. During STUN-enabled operation the
/// socket is lent to successive RadioNode sessions and is disposed only on exit.
/// </summary>
public sealed class CasterUdpSocket : IDisposable
{
    private readonly UdpClient _socket;

    private CasterUdpSocket(UdpClient socket) => _socket = socket;

    public UdpClient Socket => _socket;

    public static CasterUdpSocket Bind(int port)
        => new(NetworkAddresses.BindExclusiveUdp(port));

    public static bool IsUnavailable(SocketException error)
        => error.SocketErrorCode is SocketError.AddressAlreadyInUse or SocketError.AccessDenied;

    public void Dispose() => _socket.Dispose();
}
