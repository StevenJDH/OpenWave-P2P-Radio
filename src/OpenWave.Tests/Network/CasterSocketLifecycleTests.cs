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

using OpenWave.Network.Nodes;
using OpenWave.Network.Transport;
using OpenWave.Protocol.Identity;
using Xunit;

namespace OpenWave.Tests.Network;

public sealed class CasterSocketLifecycleTests
{
    [Fact(Timeout = 10000)]
    public async Task BorrowedSocketSurvivesConsecutiveCasterSessions()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        using var owner = CasterUdpSocket.Bind(0);
        var port = ((System.Net.IPEndPoint)owner.Socket.Client.LocalEndPoint!).Port;
        using var identity = StationIdentity.Create();

        for (var session = 0; session < 2; session++)
        {
            cancellationToken.ThrowIfCancellationRequested();

            await using var node = new RadioNode(identity, port: port,
                borrowedSocket: owner.Socket);

            node.Start();
            Assert.Equal(port, node.Port);
        }

        Assert.Equal(port, ((System.Net.IPEndPoint)owner.Socket.Client.LocalEndPoint!).Port);

        var error = Assert.Throws<System.Net.Sockets.SocketException>(() => CasterUdpSocket.Bind(port));

        Assert.True(CasterUdpSocket.IsUnavailable(error));
    }
}
