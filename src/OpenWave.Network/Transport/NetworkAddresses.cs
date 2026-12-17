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
using System.Net.NetworkInformation;
using System.Net.Sockets;
using OpenWave.Network.Nodes;

namespace OpenWave.Network.Transport;

public static class NetworkAddresses
{
    internal static UdpClient BindExclusiveUdp(int port)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(port);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(port, RadioNodeLimits.MaximumPort);

        var socket = new UdpClient(AddressFamily.InterNetwork);

        try
        {
            // Exclusivity is important even when another process sets SO_REUSEADDR.
            socket.Client.ExclusiveAddressUse = true;
            socket.Client.Bind(new IPEndPoint(IPAddress.Any, port));

            return socket;
        }
        catch
        {
            socket.Dispose();

            throw;
        }
    }

    internal static bool IsLocalAddress(IPAddress address)
    {
        if (IPAddress.IsLoopback(address))
        {
            return true;
        }

        try
        {
            return NetworkInterface.GetAllNetworkInterfaces().Any(adapter =>
                adapter.GetIPProperties().UnicastAddresses.Any(item => item.Address.Equals(address)));
        }
        catch (NetworkInformationException)
        {
            return false;
        }
    }

    public static string PreferredLanAddress()
    {
        var addresses = Dns.GetHostAddresses(Dns.GetHostName());

        return addresses.FirstOrDefault(address => address.AddressFamily == AddressFamily.InterNetwork &&
            !IPAddress.IsLoopback(address) && !address.ToString().StartsWith("169.254.", StringComparison.Ordinal))
            ?.ToString() ?? "127.0.0.1";
    }

    public static async Task<IPEndPoint> ResolveAsync(string host, int port, CancellationToken cancellationToken)
    {
        var addresses = await Dns.GetHostAddressesAsync(host, cancellationToken);
        var address = addresses.FirstOrDefault(item => item.AddressFamily == AddressFamily.InterNetwork);

        return address is null
            ? throw new InvalidOperationException("OpenWave currently requires an IPv4 endpoint.")
            : new IPEndPoint(address, port);
    }
}
