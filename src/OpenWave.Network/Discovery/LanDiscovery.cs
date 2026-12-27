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
using System.Runtime.CompilerServices;
using System.Text.Json;
using OpenWave.Network.Directory;

namespace OpenWave.Network.Discovery;

/// <summary>
/// Publishes the current station announcement while LAN discovery is active.
/// </summary>
public delegate Task LanAdvertiser(Func<StationAnnouncement> announcement, CancellationToken ct,
    Func<bool>? active = null);

/// <summary>
/// Best-effort IPv4 LAN multicast. Binds multicast membership and outbound announcements
/// to every active LAN interface, instead of relying on the OS's default route.
/// Multicast still depends on firewall, WiFi isolation and network configuration.
/// </summary>
public static class LanDiscovery
{
    private const int MaximumAnnouncementBytes = 1400;
    // Shared IPv4 local-scope multicast group for LAN station discovery.
    // All participants must use the same group and UDP port (RFC 2365).
#pragma warning disable S1313
    private static readonly IPAddress Group = IPAddress.Parse("239.255.42.10");
#pragma warning restore S1313
    public const int Port = 43121;

    public static Task AdvertiseAsync(StationAnnouncement station, CancellationToken ct)
        => AdvertiseAsync(() => station, ct);

    public static async Task AdvertiseAsync(
        Func<StationAnnouncement> announcement, CancellationToken ct, Func<bool>? active = null)
    {
        using var sender = new UdpClient(AddressFamily.InterNetwork);
        using var timer = new PeriodicTimer(TimeSpan.FromSeconds(2));

        // Restrict multicast station announcements to the local network segment.
        // Prevent routers from forwarding discovery packets to other subnets.
        sender.Client.SetSocketOption(SocketOptionLevel.IP, SocketOptionName.MulticastTimeToLive, 1);

        do
        {
            if (active?.Invoke() != false)
            {
                var data = EncodeAnnouncement(announcement());

                if (data is not null)
                {
                    await SendOnInterfacesAsync(sender, data, ct);
                }
            }
        }
        while (await timer.WaitForNextTickAsync(ct));
    }

    internal static byte[]? EncodeAnnouncement(StationAnnouncement announcement)
    {
        if (!announcement.IsValid())
        {
            throw new ArgumentException("Invalid announcement.", nameof(announcement));
        }

        var data = JsonSerializer.SerializeToUtf8Bytes(announcement, NetworkJsonContext.Default.StationAnnouncement);

        // LAN receivers substitute the sender IP and use the signed descriptor name.
        // Avoid duplicating long names/hosts in the bounded multicast datagram.
        if (data.Length > MaximumAnnouncementBytes && announcement.Descriptor is not null)
        {
            data = JsonSerializer.SerializeToUtf8Bytes(announcement with { Name = "Station", Host = "0.0.0.0" },
                NetworkJsonContext.Default.StationAnnouncement);
        }

        return data.Length <= MaximumAnnouncementBytes ? data : null;
    }

    private static async Task SendOnInterfacesAsync(UdpClient sender, byte[] data, CancellationToken ct)
    {
        var addresses = LocalIpv4Interfaces();

        if (addresses.Length == 0)
        {
            await sender.SendAsync(data, new IPEndPoint(Group, Port), ct);

            return;
        }

        var sent = false;

        foreach (var address in addresses)
        {
            try
            {
                sender.Client.SetSocketOption(SocketOptionLevel.IP,
                    SocketOptionName.MulticastInterface, address.GetAddressBytes());
                await sender.SendAsync(data, new IPEndPoint(Group, Port), ct);
                sent = true;
            }
            catch (SocketException)
            {
                // An interface may be VPN-only or lack multicast support.
            }
        }

        if (!sent)
        {
            throw new SocketException((int)SocketError.NetworkUnreachable);
        }
    }

    public static async IAsyncEnumerable<StationAnnouncement> ListenAsync(
        [EnumeratorCancellation] CancellationToken ct)
    {
        using var udp = new UdpClient(AddressFamily.InterNetwork);

        udp.Client.SetSocketOption(SocketOptionLevel.Socket, SocketOptionName.ReuseAddress, true);
        udp.Client.Bind(new IPEndPoint(IPAddress.Any, Port));
        JoinOnInterfaces(udp);

        while (!ct.IsCancellationRequested)
        {
            var station = DecodeAnnouncement(await udp.ReceiveAsync(ct));

            if (station is not null)
            {
                yield return station;
            }
        }
    }

    internal static StationAnnouncement? DecodeAnnouncement(UdpReceiveResult received)
    {
        if (received.Buffer.Length > MaximumAnnouncementBytes)
        {
            return null;
        }

        try
        {
            var station = JsonSerializer.Deserialize(received.Buffer, NetworkJsonContext.Default.StationAnnouncement);

            return station is not null && station.IsValid()
                ? station with { Host = received.RemoteEndPoint.Address.ToString() }
                : null;
        }
        catch (JsonException)
        {
            return null;
        }
    }

    private static void JoinOnInterfaces(UdpClient udp)
    {
        var addresses = LocalIpv4Interfaces();
        var joined = false;

        foreach (var address in addresses)
        {
            try
            {
                udp.JoinMulticastGroup(Group, address);
                joined = true;
            }
            catch (SocketException)
            {
                // Keep trying other active adapters.
            }
        }

        if (joined)
        {
            return;
        }

        if (addresses.Length == 0)
        {
            udp.JoinMulticastGroup(Group);

            return;
        }

        throw new SocketException((int)SocketError.NetworkUnreachable);
    }

    private static IPAddress[] LocalIpv4Interfaces()
        => [.. NetworkInterface.GetAllNetworkInterfaces()
            .Where(adapter => adapter.OperationalStatus == OperationalStatus.Up &&
                adapter.NetworkInterfaceType != NetworkInterfaceType.Loopback &&
                adapter.SupportsMulticast)
            .SelectMany(adapter => adapter.GetIPProperties().UnicastAddresses)
            .Select(entry => entry.Address)
            .Where(address => address.AddressFamily == AddressFamily.InterNetwork &&
                !IPAddress.IsLoopback(address) &&
                !address.ToString().StartsWith("169.254.", StringComparison.Ordinal))
            .Distinct()];
}
