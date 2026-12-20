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

using System.Globalization;
using System.Net;
using System.Net.Sockets;
using OpenWave.Desktop.Services;
using OpenWave.Network.Nodes;
using OpenWave.Network.Transport;
using OpenWave.Protocol.Identity;
using OpenWave.Tests.Network;
using Xunit;
using static OpenWave.Tests.Desktop.DesktopSessionFixture;

namespace OpenWave.Tests.Desktop;

public sealed class DesktopConnectivityTests
{
    [Fact]
    public async Task IdleAndLiveMappingUseTheSameSocketAndReleaseItOnClose()
    {
        using var server = new UdpClient(new IPEndPoint(IPAddress.Loopback, 0));
        var network = StunSettings(server, advertise: true);
        await using var session = new DesktopSessionFixture(network: network);
        var shell = session.Shell;

        session.Open();
        await AnswerProbeAsync(server, network.CasterPort, "8.8.8.8", 51000);
        await session.WaitUntilAsync(() => StationInvite.TryParse(shell.Station.Invitation, out var invite)
            && invite!.Port == 51000);

        var starting = ExecuteAsync(shell.Caster.GoLiveCommand);

        await AnswerProbeAsync(server, network.CasterPort, "8.8.8.8", 51001);
        await starting;
        Assert.Equal("Mapping advertised", shell.StunIndicatorDetailText);
        Assert.True(StationInvite.TryParse(shell.Station.Invitation, out var live));
        Assert.Equal("8.8.8.8", live!.Host);
        Assert.Equal(51001, live.Port);

        await ExecuteAsync(shell.StopCommand);
        await AnswerProbeAsync(server, network.CasterPort, "8.8.8.8", 51002);
        await session.WaitUntilAsync(() => StationInvite.TryParse(shell.Station.Invitation, out var invite)
            && invite!.Port == 51002);
        await session.CloseAsync();
        using var reclaimed = CasterUdpSocket.Bind(network.CasterPort);

        Assert.Equal(network.CasterPort, ((IPEndPoint)reclaimed.Socket.Client.LocalEndPoint!).Port);
    }

    [Theory]
    [InlineData(true, "192.168.10.2", "Mapping not public")]
    [InlineData(false, "8.8.8.8", "Mapping discovered")]
    public async Task AnIneligibleMappingLeavesTheConfiguredInvitationIntact(bool advertise, string address, string detail)
    {
        using var server = new UdpClient(new IPEndPoint(IPAddress.Loopback, 0));
        var network = StunSettings(server, advertise);
        await using var session = new DesktopSessionFixture(network: network);
        var shell = session.Shell;
        var starting = ExecuteAsync(shell.Caster.GoLiveCommand);

        await AnswerProbeAsync(server, network.CasterPort, address, 51000);
        await starting;
        Assert.True(shell.ShowStunIndicator);
        Assert.Equal(detail, shell.StunIndicatorDetailText);
        Assert.True(StationInvite.TryParse(shell.Station.Invitation, out var invite));
        Assert.Equal("127.0.0.1", invite!.Host);
        Assert.Equal(network.CasterPort, invite.Port);
    }

    [Fact]
    public async Task AListenerSharesItsOwnMappedPortAfterReceivingVerifiedAudio()
    {
        using var server = new UdpClient(new IPEndPoint(IPAddress.Loopback, 0));
        await using var origin = new DesktopSessionFixture();
        await using var listener = new DesktopSessionFixture(network: StunSettings(server, advertise: true));
        var tuner = listener.Shell.Tuner;

        await ExecuteAsync(origin.Shell.Caster.GoLiveCommand);
        tuner.Invitation = origin.Shell.Station.Invitation;
        var joining = ExecuteAsync(tuner.JoinCommand);

        Assert.False(tuner.Relay.CanCopy);
        await AnswerProbeAsync(server, null, "8.8.8.8", 51003);
        await joining;
        await listener.WaitUntilAsync(() => tuner.Relay.CanCopy);
        await ExecuteAsync(tuner.Relay.CopyInvitationCommand);
        Assert.True(StationInvite.TryParse(listener.Clipboard, out var relay));
        Assert.Equal("8.8.8.8", relay!.Host);
        Assert.Equal(51003, relay.Port);
        Assert.True(StationInvite.TryParse(tuner.Invitation, out var direct));
        Assert.Equal(direct!.StationId, relay.StationId);
        Assert.Equal("127.0.0.1", direct.Host);
    }

    [Fact]
    public async Task InvalidOptionalPortsReportErrorsWithoutPreventingDirectBroadcasts()
    {
        var network = new DesktopSessionNetwork
        {
            CasterPort = GetAvailablePort(),
            StunHost = "127.0.0.1",
            StunPort = "0",
            ReverseUplinkHost = "127.0.0.1",
            ReverseUplinkPort = "65536"
        };
        await using var session = new DesktopSessionFixture(network: network);
        var shell = session.Shell;

        await ExecuteAsync(shell.Caster.GoLiveCommand);
        await session.WaitUntilAsync(() => session.Audio.Returned > 0);
        Assert.Equal("Mapping unavailable", shell.StunIndicatorDetailText);
        Assert.Equal("Configuration error", shell.ReverseUplinkIndicatorDetailText);
        Assert.True(shell.ShowCasterConnectivityIndicators);
        Assert.Contains("LIVE", shell.PlayingMode);
        await ExecuteAsync(shell.StopCommand);
        Assert.False(shell.ShowCasterConnectivityIndicators);
    }

    [Fact]
    public async Task ReverseUplinkConnectsAnAcceptingRelayAndPreservesTheDirectInvitation()
    {
        using var reserved = new UdpClient(new IPEndPoint(IPAddress.Any, 0));
        var port = ((IPEndPoint)reserved.Client.LocalEndPoint!).Port;
        var network = new DesktopSessionNetwork
        {
            CasterPort = GetAvailablePort(),
            ReverseUplinkHost = "127.0.0.1",
            ReverseUplinkPort = port.ToString(CultureInfo.InvariantCulture)
        };
        await using var session = new DesktopSessionFixture(network: network);
        var shell = session.Shell;

        Assert.True(StationInvite.TryParse(shell.Station.Invitation, out var invite));
        reserved.Close();
        await using var relay = new RadioNode(invite!, port: port, acceptReverseUplink: true);

        relay.Start();
        await ExecuteAsync(shell.Caster.GoLiveCommand);
        await session.WaitUntilAsync(() => relay.Status.AudioPackets > 0 &&
            shell.ReverseUplinkIndicatorDetailText == "Relay connected");
        Assert.True(shell.ShowReverseUplinkIndicator);
        Assert.True(StationInvite.TryParse(shell.Station.Invitation, out var direct));
        Assert.Equal(invite, direct);
        await ExecuteAsync(shell.StopCommand);
        Assert.False(shell.ShowReverseUplinkIndicator);
    }

    private static DesktopSessionNetwork StunSettings(UdpClient server, bool advertise) => new()
    {
        CasterPort = GetAvailablePort(),
        StunHost = "127.0.0.1",
        StunPort = ((IPEndPoint)server.Client.LocalEndPoint!).Port.ToString(CultureInfo.InvariantCulture),
        AdvertiseStun = advertise
    };

    private static async Task AnswerProbeAsync(UdpClient server, int? expectedPort, string address, int port)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);

        timeout.CancelAfter(TimeSpan.FromSeconds(8));
        var request = await server.ReceiveAsync(timeout.Token);

        if (expectedPort.HasValue)
        {
            Assert.Equal(expectedPort.Value, request.RemoteEndPoint.Port);
        }

        // The mapped address is payload data only. Both UDP sockets are local.
        var response = StunWireTests.CreateSuccessfulReply(request.Buffer, address, port);

        await server.SendAsync(response, request.RemoteEndPoint, timeout.Token);
    }
}
