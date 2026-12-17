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
using OpenWave.Desktop.Services;
using OpenWave.Network.Directory;
using OpenWave.Network.Discovery;
using OpenWave.Network.Nodes;
using OpenWave.Network.Transport;
using OpenWave.Protocol.Identity;
using OpenWave.Tests.Network;
using Xunit;

namespace OpenWave.Tests.Desktop;

public sealed class TunerRelayTests
{
    [Fact(Timeout = 15000)]
    public async Task TunerAutomaticallyForwardsVerifiedAudioAndSupportsLeafListeners()
    {
        using var identity = StationIdentity.Create();
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);

        timeout.CancelAfter(TimeSpan.FromSeconds(12));

        var ct = timeout.Token;
        await using var caster = new RadioNode(identity);

        caster.Start();

        var origin = identity.CreateInvite("127.0.0.1", caster.Port);
        await using var tuner = new RadioNode(origin, maxChildren: 3);

        tuner.Start();

        var relay = new TunerRelayService(tuner, origin, "Test station", new(3, null),
            () => false);

        await tuner.JoinAsync(origin, ct);
        Assert.True(tuner.Status.Connected);
        Assert.False(relay.Ready);
        await SendUntilAsync(caster, () => relay.Ready, ct);
        Assert.NotNull(relay.RegistrationAnnouncement);

        var relayInvite = origin with { Port = tuner.Port };
        await using var child = new RadioNode(relayInvite, maxChildren: 0);

        child.Start();
        await child.JoinAsync(relayInvite, ct);
        Assert.True(child.Status.Connected);
        await SendUntilAsync(caster, () => child.HasRecentVerifiedAudio, ct);
        Assert.Equal(1, tuner.Status.Children);
        Assert.True(tuner.Status.Connected);

        // The shared network library still supports leaf listeners with no downstream capacity.
        var leafInvite = origin with { Port = child.Port };
        await using var blocked = new RadioNode(leafInvite);

        blocked.Start();
        await blocked.JoinAsync(leafInvite, ct);
        Assert.False(blocked.Status.Connected);
        Assert.Equal(0, child.Status.Children);

        var before = child.Status.AudioPackets;

        await SendUntilAsync(caster, () => child.Status.AudioPackets > before, ct);
        Assert.True(child.Status.Connected);
    }

    [Fact(Timeout = 12000)]
    public async Task DeeperTunerRegistersIndependentlyAndReceivesOriginDescriptor()
    {
        using var identity = StationIdentity.Create();
        var ct = TestContext.Current.CancellationToken;
        await using var caster = new RadioNode(identity);

        caster.Start();

        var origin = identity.CreateInvite("127.0.0.1", caster.Port);
        await using var parent = new RadioNode(origin);

        parent.Start();
        await parent.JoinAsync(origin, ct);
        Assert.True(parent.Status.Connected);

        var parentInvite = origin with { Port = parent.Port };
        await using var tuner = new RadioNode(parentInvite);

        tuner.Start();
        await tuner.JoinAsync(parentInvite, ct);
        Assert.True(tuner.Status.Connected);

        var descriptor = caster.PublishStationDescriptor("Test station");

        await SendUntilAsync(caster, () => tuner.CurrentStationDescriptor is not null, ct);
        Assert.Equal(descriptor, tuner.CurrentStationDescriptor);

        using var publisherIdentity = StationIdentity.Create();
        using var handler = new DirectoryTestHandler();
        using var http = new HttpClient(handler);
        using var publisher = new DirectoryPublisher(new DirectoryClient(http, new Uri("http://localhost")), publisherIdentity);
        var listing = new StationAnnouncement(identity.StationId, "Test station", "127.0.0.1",
            tuner.Port, identity.PublicKey, false, "relay") { Descriptor = tuner.CurrentStationDescriptor };

        Assert.True(await RelayAdvertisementService.TryAnnounceAsync(publisher, listing, () => tuner.HasRecentVerifiedAudio, ct));
        Assert.Equal(publisherIdentity.PublicKey, Assert.Single(handler.Directory.ListPage().Items).Owner.PublisherPublicKey);
        Assert.True(tuner.Status.Connected);
    }

    [Fact(Timeout = 8000)]
    public async Task AdvertisedOwnEndpointIsNotSelectedAsAnUpstream()
    {
        using var identity = StationIdentity.Create();
        await using var caster = new RadioNode(identity);

        caster.Start();

        var origin = identity.CreateInvite("127.0.0.1", caster.Port);
        await using var tuner = new RadioNode(origin);

        tuner.Start();
        // Simulate a published external endpoint. It must not be a failover candidate,
        // even if DNS resolves it to an address on a different port.
        await tuner.ExcludeOwnAdvertisedEndpointAsync(origin.Host, origin.Port, TestContext.Current.CancellationToken);
        await tuner.JoinAsync(origin, TestContext.Current.CancellationToken);
        Assert.False(tuner.Status.Connected);
        Assert.Equal(0, caster.Status.Children);
    }

    [Fact]
    public async Task PreferredRelayPortCannotBeBoundByAnotherNode()
    {
        using var identity = StationIdentity.Create();
        var invite = identity.CreateInvite("127.0.0.1", 43120);
        await using var tuner = new RadioNode(invite);
        var ex = Assert.Throws<SocketException>(() => new RadioNode(invite, tuner.Port));

        Assert.True(CasterUdpSocket.IsUnavailable(ex));

        await using var fallback = new RadioNode(invite);

        Assert.NotEqual(tuner.Port, fallback.Port);
    }

    [Theory]
    [InlineData(43122, "radio.example.org:9000", "radio.example.org", 9000)]
    [InlineData(43122, "radio.example.org", "radio.example.org", 43122)]
    [InlineData(43122, "192.168.1.40:9000", "192.168.1.40", 9000)]
    [InlineData(53000, "radio.example.org:9000", "192.168.1.25", 53000)]
    [InlineData(53000, "radio.example.org", "192.168.1.25", 53000)]
    [InlineData(53000, null, "192.168.1.25", 53000)]
    [InlineData(43122, "https://invalid.example", "192.168.1.25", 43122)]
    [InlineData(43122, null, "192.168.1.25", 43122)]
    public void RelayEndpointUsesActualPortAndDoesNotReuseInvalidForwarding(int boundPort, string? host,
        string expectedHost, int expectedPort)
    {
        var options = new TunerRelayOptions(3, host);
        var selected = TunerRelayService.SelectFallback(options, boundPort, "192.168.1.25");

        Assert.Equal(expectedHost, selected.Host);
        Assert.Equal(expectedPort, selected.Port);
        Assert.Equal("192.168.1.25", selected.LanHost);
    }

    private static async Task SendUntilAsync(RadioNode caster, Func<bool> received, CancellationToken ct)
    {
        while (!received())
        {
            await caster.BroadcastAsync(new byte[] { 22, 33, 44 }, false, ct);
            await Task.Delay(25, ct);
        }
    }
}
