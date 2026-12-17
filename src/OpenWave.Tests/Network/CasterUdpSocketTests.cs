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
using OpenWave.Desktop.Infrastructure;
using OpenWave.Network.Transport;
using Xunit;

namespace OpenWave.Tests.Network;

public sealed class CasterUdpSocketTests
{
    [Fact]
    public void ExclusiveSocketPreventsSecondCasterUntilReleased()
    {
        using var owner = CasterUdpSocket.Bind(0);
        var port = ((System.Net.IPEndPoint)owner.Socket.Client.LocalEndPoint!).Port;
        var error = Assert.Throws<SocketException>(() => CasterUdpSocket.Bind(port));

        Assert.True(CasterUdpSocket.IsUnavailable(error));
        owner.Dispose();

        using var recovered = CasterUdpSocket.Bind(port);

        Assert.Equal(port, ((System.Net.IPEndPoint)recovered.Socket.Client.LocalEndPoint!).Port);
    }

    [Theory]
    [InlineData(false, false, false, true)]
    [InlineData(true, false, false, false)]
    [InlineData(false, true, false, false)]
    [InlineData(false, true, true, true)]
    [InlineData(true, true, true, false)]
    public void CasterMenuRespectsBothPortAndSessionRestrictions(
        bool portUnavailable, bool sessionLocked, bool casterSession, bool expected)
        => Assert.Equal(expected, CasterNavigationPolicy.CanOpen(
            portUnavailable, sessionLocked, casterSession));
}
