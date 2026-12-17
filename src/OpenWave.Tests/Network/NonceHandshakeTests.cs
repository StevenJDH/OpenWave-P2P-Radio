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
using OpenWave.Network.Nodes;
using OpenWave.Protocol.Identity;
using OpenWave.Protocol.Wire;
using Xunit;

namespace OpenWave.Tests.Network;

public sealed class NonceHandshakeTests
{
    [Fact]
    public async Task AcceptWithWrongNonceCannotConnectTuner()
    {
        using var identity = StationIdentity.Create();
        using var peer = new UdpClient(new IPEndPoint(IPAddress.Loopback, 0));
        var invite = identity.CreateInvite("127.0.0.1", ((IPEndPoint)peer.Client.LocalEndPoint!).Port);
        await using var tuner = new RadioNode(invite);

        tuner.Start();

        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(6));
        var connecting = tuner.JoinAsync(invite, timeout.Token);
        var joinDatagram = await peer.ReceiveAsync(timeout.Token);

        Assert.True(ControlWire.TryDecode(joinDatagram.Buffer, out var join));
        Assert.Equal(ControlKind.Join, join.Kind);
        Assert.NotEqual(Guid.Empty, join.Nonce);

        var forged = new ControlFrame(identity.StationId, ControlKind.Accept, 0, null, Guid.NewGuid());

        await peer.SendAsync(ControlWire.Encode(forged), joinDatagram.RemoteEndPoint, timeout.Token);
        await connecting;
        Assert.False(tuner.Status.Connected);
    }
}
