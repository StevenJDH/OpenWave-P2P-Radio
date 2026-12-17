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
using OpenWave.Protocol.Identity;
using OpenWave.Protocol.Wire;
using Xunit;

namespace OpenWave.Tests.Network;

public sealed class ControlSessionTests
{
    [Fact]
    public async Task LocalCasterAndTunerCanConnectAndKeepSessionAlive()
    {
        using var identity = StationIdentity.Create();
        await using var caster = new RadioNode(identity, port: 0);

        caster.Start();

        var invite = identity.CreateInvite("127.0.0.1", caster.Port);
        await using var tuner = new RadioNode(invite, port: 0);

        tuner.Start();

        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(8));

        await tuner.JoinAsync(invite, timeout.Token);
        Assert.True(tuner.Status.Connected);
        await Task.Delay(TimeSpan.FromSeconds(3), timeout.Token);
        Assert.True(tuner.Status.Connected);
    }

    [Fact]
    public async Task WrongNonceCannotRemoveExistingChild()
    {
        using var identity = StationIdentity.Create();
        await using var caster = new RadioNode(identity, port: 0);

        caster.Start();

        using var sender = new System.Net.Sockets.UdpClient(
            new System.Net.IPEndPoint(System.Net.IPAddress.Loopback, 0));
        var endpoint = new System.Net.IPEndPoint(System.Net.IPAddress.Loopback, caster.Port);
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(5));
        var nonce = Guid.NewGuid();
        var join = new ControlFrame(identity.StationId, ControlKind.Join, byte.MaxValue, null, nonce);

        await sender.SendAsync(ControlWire.Encode(join), endpoint, timeout.Token);

        var reply = await sender.ReceiveAsync(timeout.Token);

        Assert.True(ControlWire.TryDecode(reply.Buffer, out var accepted));
        Assert.Equal(ControlKind.Accept, accepted.Kind);
        Assert.Equal(1, caster.Status.Children);

        var forged = new ControlFrame(identity.StationId, ControlKind.Leave, byte.MaxValue,
            null, Guid.NewGuid());

        await sender.SendAsync(ControlWire.Encode(forged), endpoint, timeout.Token);
        await Task.Delay(150, timeout.Token);
        Assert.Equal(1, caster.Status.Children);

        var leave = forged with { Nonce = nonce };

        await sender.SendAsync(ControlWire.Encode(leave), endpoint, timeout.Token);
        await Task.Delay(150, timeout.Token);
        Assert.Equal(0, caster.Status.Children);
    }
}
