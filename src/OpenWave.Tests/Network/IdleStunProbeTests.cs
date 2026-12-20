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
using OpenWave.Network.Transport;
using Xunit;

namespace OpenWave.Tests.Network;

public sealed class IdleStunProbeTests
{
    [Fact(Timeout = 8000)]
    public async Task IdleProbeMatchesTransactionAndKeepsCasterSocketBound()
    {
        using var owner = CasterUdpSocket.Bind(0);
        var ownerPort = ((IPEndPoint)owner.Socket.Client.LocalEndPoint!).Port;
        using var server = new UdpClient(new IPEndPoint(IPAddress.Loopback, 0));
        var serverPort = ((IPEndPoint)server.Client.LocalEndPoint!).Port;
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(
            TestContext.Current.CancellationToken);

        timeout.CancelAfter(TimeSpan.FromSeconds(6));

        var probe = IdleStunProbe.ProbeAsync(owner.Socket, "127.0.0.1", serverPort, timeout.Token);

        var request = await server.ReceiveAsync(timeout.Token);
        var response = StunWireTests.CreateSuccessfulReply(request.Buffer, port: 54321);
        var wrongTransaction = (byte[])response.Clone();

        wrongTransaction[8] ^= 0xFF;
        await server.SendAsync(wrongTransaction, request.RemoteEndPoint, timeout.Token);
        await server.SendAsync(response, request.RemoteEndPoint, timeout.Token);

        var mapped = await probe;

        Assert.Equal(IPAddress.Parse("203.0.113.10"), mapped!.Address);
        Assert.Equal(54321, mapped.Port);
        Assert.Equal(ownerPort, ((IPEndPoint)owner.Socket.Client.LocalEndPoint!).Port);
    }
}
