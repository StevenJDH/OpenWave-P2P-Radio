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

namespace OpenWave.Network.Transport;

/// <summary>
/// STUN Binding client for a socket that is parked between broadcasts. The socket
/// must not have any other receiver while this probe is in progress.
/// </summary>
public static class IdleStunProbe
{
    public static async Task<IPEndPoint?> ProbeAsync(UdpClient socket, string host,
        int port, CancellationToken ct)
    {
        if (port is < 1 or > 65535)
        {
            throw new ArgumentOutOfRangeException(nameof(port));
        }

        var server = await NetworkAddresses.ResolveAsync(host, port, ct);
        var request = StunWire.CreateBindingRequest(out var transaction);

        TimeSpan[] windows =
            [TimeSpan.FromMilliseconds(500), TimeSpan.FromSeconds(1000), TimeSpan.FromMilliseconds(1500)];

        foreach (var window in windows)
        {
            await socket.SendAsync(request, server, ct);

            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);

            timeout.CancelAfter(window);

            try
            {
                while (true)
                {
                    var received = await socket.ReceiveAsync(timeout.Token);

                    if (!received.RemoteEndPoint.Equals(server) ||
                        !StunWire.TryDecodeBindingReply(received.Buffer, transaction, out var reply))
                    {
                        continue;
                    }

                    if (reply.ErrorCode is int code)
                    {
                        throw new InvalidOperationException($"STUN server {server} returned Binding error {code}.");
                    }

                    return reply.MappedEndpoint;
                }
            }
            catch (OperationCanceledException) when (!ct.IsCancellationRequested)
            {
                // No matching response in this window. Retransmit the same transaction.
            }
        }

        return null;
    }
}
