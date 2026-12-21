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
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using OpenWave.Caster.Configuration;
using OpenWave.Caster.Infrastructure.Logging;
using OpenWave.Caster.Services;
using OpenWave.Media.Playback;
using OpenWave.Network.Nodes;
using OpenWave.Protocol.Identity;
using OpenWave.Tests.Discovery;
using OpenWave.Tests.Headless;
using OpenWave.Tests.Network;
using Xunit;
using static OpenWave.Tests.Discovery.DirectoryRegistrationSecurityTests;

namespace OpenWave.Tests.Caster;

public sealed class CasterConnectivityTests
{
    private static CasterStartupOptions Options => new()
    {
        Source = "sample.mp3",
        SourceKind = RecastSourceKind.SingleAudioFile,
        StationName = "Test station",
        Host = "127.0.0.1"
    };

    [Theory]
    [InlineData(true, "8.8.8.8", true)]
    [InlineData(false, "8.8.8.8", false)]
    [InlineData(true, "192.168.1.5", false)]
    public async Task OnlyOptedInPublicMappingsReplaceTheConfiguredInvite(bool consent, string address, bool replace)
    {
        using var identity = StationIdentity.Create();
        await using var node = new RadioNode(identity);
        using var server = new UdpClient(new IPEndPoint(IPAddress.Loopback, 0));
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);

        var options = Options with
        {
            StunPort = ((IPEndPoint)server.Client.LocalEndPoint!).Port,
            AdvertiseStun = consent
        };

        var original = Listing(identity, "caster", node.Port);
        var service = new CasterConnectivity(options, node, original, new CasterLog(NullLoggerFactory.Instance));

        node.Start();
        timeout.CancelAfter(TimeSpan.FromSeconds(6));

        // The mapped address is payload data only. Both UDP sockets are local.
        var probe = service.InitializeStunAsync("127.0.0.1", timeout.Token);
        var request = await server.ReceiveAsync(timeout.Token);
        var reply = StunWireTests.CreateSuccessfulReply(request.Buffer, address);

        await server.SendAsync(reply, request.RemoteEndPoint, timeout.Token);
        await probe;

        var expected = replace ? original with { Host = address, Port = 43120 } : original;

        Assert.Equal(expected, service.CurrentAdvertisement);
        Assert.Equal(node.Port, request.RemoteEndPoint.Port);
    }

    [Fact]
    public async Task LanFailureIsReportedAndTheRetryCanBeCancelled()
    {
        using var identity = StationIdentity.Create();
        await using var node = new RadioNode(identity);
        using var messages = new HeadlessServiceLog("LAN advertisement unavailable");
        using var factory = LoggerFactory.Create(builder => builder.AddProvider(messages));

        var original = Listing(identity, "caster", node.Port);
        var service = new CasterConnectivity(Options, node, original, new CasterLog(factory));

        await messages.RunUntilReadyAsync(token => service.RunLanAsync(
            (_, _, _) => throw new SocketException((int)SocketError.NetworkUnreachable), token),
            () => Task.CompletedTask);

        Assert.Equal(original, service.CurrentAdvertisement);
        Assert.Contains(messages.Messages, text => text.Contains("Retrying", StringComparison.Ordinal));
    }

    [Fact(Timeout = 12000)]
    public async Task LosingTheStunMappingRestoresTheConfiguredEndpoint()
    {
        var ct = TestContext.Current.CancellationToken;
        using var identity = StationIdentity.Create();
        await using var node = new RadioNode(identity);
        using var server = new UdpClient(new IPEndPoint(IPAddress.Loopback, 0));
        using var messages = new HeadlessServiceLog("STUN mapping unavailable");
        using var factory = LoggerFactory.Create(builder => builder.AddProvider(messages));

        var options = Options with
        {
            StunPort = ((IPEndPoint)server.Client.LocalEndPoint!).Port,
            AdvertiseStun = true
        };

        var original = Listing(identity, "caster", node.Port);
        var service = new CasterConnectivity(options, node, original, new CasterLog(factory));

        node.Start();

        var probe = service.InitializeStunAsync(options.Host, ct);
        var request = await server.ReceiveAsync(ct);
        var reply = StunWireTests.CreateSuccessfulReply(request.Buffer, "8.8.8.8", 55222);

        await server.SendAsync(reply, request.RemoteEndPoint, ct);
        await probe;

        Assert.Equal(original with { Host = "8.8.8.8", Port = 55222 }, service.CurrentAdvertisement);

        // Leave the loopback socket open without answering the next probe.
        await service.InitializeStunAsync(options.Host, ct);
        Assert.Equal(original, service.CurrentAdvertisement);
        Assert.Contains(messages.Messages, text => text.StartsWith("STUN mapping unavailable", StringComparison.Ordinal));
    }

    [Fact]
    public async Task DirectoryAtCapacityDoesNotInvalidateTheDirectInvitation()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var directory = await LoopbackDirectory.StartAsync(new() { MaxChallenges = 1 });
        using var origin = StationIdentity.Create();
        using var relay = StationIdentity.Create();
        await using var node = new RadioNode(origin);
        using var messages = new HeadlessServiceLog("Registration unavailable");
        using var factory = LoggerFactory.Create(builder => builder.AddProvider(messages));
        var direct = Listing(origin, "caster", node.Port);
        var connectivity = new CasterConnectivity(Options, node, direct, new CasterLog(factory));

        node.Start();
        await directory.Client.ChallengeAsync(Owner(origin, relay), ct);

        await messages.RunUntilReadyAsync(token => connectivity.RunDirectoryAsync(origin, directory.Address, token), async () =>
        {
            var invite = connectivity.CurrentAdvertisement.ToInvite();
            await using var listener = new RadioNode(invite);

            listener.Start();
            await listener.JoinAsync(invite, ct);
            Assert.True(listener.Status.Connected);
            Assert.Empty((await directory.Client.ListPageAsync(null, null, 10, ct)).Items);
        });
    }

    [Fact]
    public async Task DirectoryRegistrationReflectsCapacityAndIsWithdrawnOnStop()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var directory = await LoopbackDirectory.StartAsync();
        using var identity = StationIdentity.Create();
        await using var node = new RadioNode(identity, maxChildren: 3);
        using var messages = new HeadlessServiceLog("Registered direct endpoint");
        using var factory = LoggerFactory.Create(builder => builder.AddProvider(messages));
        var direct = Listing(identity, "caster", node.Port);
        var service = new CasterConnectivity(Options, node, direct, new CasterLog(factory));

        node.Start();
        await messages.RunUntilReadyAsync(token => service.RunDirectoryAsync(identity, directory.Address, token), async () =>
        {
            var listing = Assert.Single((await directory.Client.ListPageAsync(null, null, 10, ct)).Items);

            Assert.Equal(direct.ToInvite(), listing.Announcement.ToInvite());
            Assert.Equal(3, listing.Announcement.AvailableSlots);
        });

        Assert.Empty((await directory.Client.ListPageAsync(null, null, 10, ct)).Items);
    }
}
