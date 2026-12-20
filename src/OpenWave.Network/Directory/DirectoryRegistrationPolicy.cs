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
using System.Net.Sockets;

namespace OpenWave.Network.Directory;

/// <summary>
/// Determines whether a directory should receive a listener-facing endpoint.
/// A directory listing is not proof of UDP reachability.
/// </summary>
public static class DirectoryRegistrationPolicy
{
    /// <summary>
    /// Local directories can announce LAN addresses. Public directories must not
    /// receive private/unroutable endpoints by accident. STUN-advertised public
    /// addresses remain eligible for both kinds of directory.
    /// </summary>
    public static bool CanPublish(string advertisedHost, Uri directory)
        => IsLocalDirectory(directory) || IsPublicHost(advertisedHost);

    /// <summary>
    /// Also recognizes a private HTTPS hostname whose DNS records all resolve to
    /// private addresses (for example, a LAN-only Caddy reverse proxy).
    /// A localhost URL is not proof that the directory is not exposed elsewhere.
    /// </summary>
    public static Task<bool> CanPublishAsync(string advertisedHost, Uri directory, CancellationToken ct)
        => CanPublishAsync(advertisedHost, directory, Dns.GetHostAddressesAsync, ct);

    internal static async Task<bool> CanPublishAsync(string advertisedHost, Uri directory,
        Func<string, CancellationToken, Task<IPAddress[]>> resolve, CancellationToken ct)
    {
        if (CanPublish(advertisedHost, directory))
        {
            return true;
        }

        if (IPAddress.TryParse(directory.Host, out _))
        {
            return false;
        }

        try
        {
            var addresses = await resolve(directory.Host, ct);

            return addresses.Length > 0 && addresses.All(IsLocalAddress);
        }
        catch (SocketException)
        {
            return false;
        } // Unknown directory locality: fail closed.
    }

    public static bool IsLocalDirectory(Uri directory)
    {
        ArgumentNullException.ThrowIfNull(directory);

        if (IPAddress.TryParse(directory.Host, out var ip))
        {
            return IsLocalAddress(ip);
        }

        return IsLocalName(directory.Host);
    }

    public static bool IsPublicHost(string? host)
    {
        if (string.IsNullOrWhiteSpace(host))
        {
            return false;
        }

        string name = host.Trim().TrimEnd('.');

        if (IPAddress.TryParse(name, out var ip))
        {
            return IsPublicAddress(ip);
        }

        // Manually supplied DNS names are an operator's assertion, not a probe.
        return name.Contains('.', StringComparison.Ordinal) && !IsLocalName(name) &&
            !HasSuffix(name, ".test") && !HasSuffix(name, ".invalid") &&
            !HasSuffix(name, ".example");
    }

    /// <summary>
    /// Conservatively rejects private, special-use, and documentation IP ranges.
    /// </summary>
    public static bool IsPublicAddress(IPAddress address)
    {
        ArgumentNullException.ThrowIfNull(address);

        if (address.IsIPv4MappedToIPv6)
        {
            address = address.MapToIPv4();
        }

        if (address.AddressFamily == AddressFamily.InterNetwork)
        {
            return IsPublicIpv4(address.GetAddressBytes());
        }

        return address.AddressFamily == AddressFamily.InterNetworkV6 && IsPublicIpv6(address);
    }

    private static bool IsLocalName(string hostname)
    {
        string name = hostname.Trim().TrimEnd('.');

        return name.Equals("localhost", StringComparison.OrdinalIgnoreCase) ||
            HasSuffix(name, ".localhost") || HasSuffix(name, ".local") ||
            HasSuffix(name, ".lan") || HasSuffix(name, ".internal") ||
            HasSuffix(name, ".home.arpa");
    }

    private static bool HasSuffix(string name, string suffix)
        => name.EndsWith(suffix, StringComparison.OrdinalIgnoreCase);

    private static bool IsLocalAddress(IPAddress address)
    {
        if (address.IsIPv4MappedToIPv6)
        {
            address = address.MapToIPv4();
        }

        if (address.AddressFamily == AddressFamily.InterNetwork)
        {
            return IsLocalIpv4(address.GetAddressBytes());
        }

        if (address.AddressFamily != AddressFamily.InterNetworkV6)
        {
            return false;
        }

        var bytes = address.GetAddressBytes();

        return IPAddress.IsLoopback(address) || address.IsIPv6LinkLocal ||
            address.IsIPv6SiteLocal || (bytes[0] & 0xfe) == 0xfc;
    }

    private static bool IsLocalIpv4(byte[] bytes)
        => bytes[0] switch
        {
            10 or 127 => true,
            100 => bytes[1] is >= 64 and <= 127, // Carrier-grade NAT / shared space.
            169 => bytes[1] == 254,
            172 => bytes[1] is >= 16 and <= 31,
            192 => bytes[1] == 168,
            _ => false
        };

    private static bool IsPublicIpv4(byte[] bytes)
    {
        if (bytes[0] is 0 or >= 224 || IsLocalIpv4(bytes))
        {
            return false;
        }

        return bytes[0] switch
        {
            192 => IsPublic192(bytes),
            198 => bytes[1] is not (18 or 19) && !(bytes[1] == 51 && bytes[2] == 100),
            203 => bytes[1] != 0 || bytes[2] != 113,
            _ => true
        };
    }

    private static bool IsPublic192(byte[] bytes)
        => !(bytes[1] == 0 && bytes[2] is 0 or 2) &&
            !(bytes[1] == 88 && bytes[2] == 99);

    private static bool IsPublicIpv6(IPAddress address)
    {
        if (IPAddress.IsLoopback(address) || address.Equals(IPAddress.IPv6Any) ||
            address.IsIPv6Multicast || address.IsIPv6LinkLocal || address.IsIPv6SiteLocal)
        {
            return false;
        }

        var bytes = address.GetAddressBytes();

        // Unique local fc00::/7 and documentation 2001:db8::/32.
        return (bytes[0] & 0xfe) != 0xfc &&
            !(bytes[0] == 0x20 && bytes[1] == 0x01 && bytes[2] == 0x0d && bytes[3] == 0xb8);
    }
}
