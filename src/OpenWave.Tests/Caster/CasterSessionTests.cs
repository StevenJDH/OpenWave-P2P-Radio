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
using OpenWave.Caster.Configuration;
using OpenWave.Caster.Infrastructure.Logging;
using OpenWave.Caster.Services;
using OpenWave.Media.Playback;
using OpenWave.Network.Discovery;
using OpenWave.Network.Nodes;
using OpenWave.Persistence;
using OpenWave.Protocol.Wire;
using OpenWave.Tests.Discovery;
using OpenWave.Tests.Headless;
using OpenWave.Tests.Media;
using OpenWave.Tests.Network;
using Xunit;

namespace OpenWave.Tests.Caster;

public sealed class CasterSessionTests : IDisposable
{
    private readonly DirectoryInfo _root = Directory.CreateTempSubdirectory("openwave caster ");

    [Fact(Timeout = 30000)]
    public async Task DirectoryListenerReceivesStandbyThenAudioAndTheLeaseIsWithdrawnOnStop()
    {
        var ct = TestContext.Current.CancellationToken;
        string track = await FfmpegTestRuntime.CreateTrackAsync(_root.FullName);
        string folder = _root.CreateSubdirectory("incoming").FullName;
        await using var directory = await LoopbackDirectory.StartAsync();
        using var messages = new HeadlessServiceLog("Registered direct endpoint");
        using var factory = LoggerFactory.Create(builder => builder.AddProvider(messages));

        var options = Options(folder) with
        {
            SourceKind = RecastSourceKind.Folder,
            DirectoryUrl = directory.Address,
            Repeat = true
        };

        var session = new CasterSession(options, new CasterLog(factory)) { AdvertiseAsync = KeepLocalAsync };

        await messages.RunUntilReadyAsync(session.RunAsync, async () =>
        {
            var listing = Assert.Single((await directory.Client.ListPageAsync(null, null, 10, ct)).Items);
            var station = listing.Announcement;
            var invite = station.ToInvite();

            Assert.True(station.IsValid());
            Assert.True(station.IsRecast);
            Assert.Equal(options.StationName, station.Descriptor?.Name);

            await using var listener = new RadioNode(invite);
            var standby = new TaskCompletionSource<AudioFrame>(TaskCreationOptions.RunContinuationsAsynchronously);
            var playing = new TaskCompletionSource<AudioFrame>(TaskCreationOptions.RunContinuationsAsynchronously);

            listener.AudioReceived += frame => (frame.IsStandby ? standby : playing).TrySetResult(frame);
            listener.Start();
            await listener.JoinAsync(invite, ct);

            var waiting = await standby.Task.WaitAsync(TimeSpan.FromSeconds(8), ct);

            Assert.True(waiting.IsRecast);

            File.Move(track, Path.Combine(folder, Path.GetFileName(track)));
            var audio = await playing.Task.WaitAsync(TimeSpan.FromSeconds(10), ct);

            Assert.True(audio.IsRecast);
            Assert.NotEmpty(audio.Opus);
            Assert.Equal(invite.StationId, audio.StationId);
            Assert.Equal(waiting.SessionEpoch, audio.SessionEpoch);
        });

        Assert.Contains("Shutting down", messages.Messages);
        Assert.Empty((await directory.Client.ListPageAsync(null, null, 10, ct)).Items);
    }

    [Fact(Timeout = 25000)]
    public async Task ReverseUplinkDeliversRecastAudioUsingTheStoredStationIdentity()
    {
        var ct = TestContext.Current.CancellationToken;
        string track = await FfmpegTestRuntime.CreateTrackAsync(_root.FullName);
        var options = Options(track);
        using var identity = StationIdentityStore.ForCaster(options.IdentityPath).LoadOrCreate();
        await using var relay = new RadioNode(identity.CreateInvite(options.Host, 43120), port: 0, acceptReverseUplink: true);
        var received = new TaskCompletionSource<AudioFrame>(TaskCreationOptions.RunContinuationsAsynchronously);
        using var messages = new HeadlessServiceLog("Ready");
        using var factory = LoggerFactory.Create(builder => builder.AddProvider(messages));

        relay.AudioReceived += frame => received.TrySetResult(frame);
        relay.Start();

        options = options with { UplinkHost = options.Host, UplinkPort = relay.Port, Repeat = true };

        var session = new CasterSession(options, new CasterLog(factory)) { AdvertiseAsync = KeepLocalAsync };

        await messages.RunUntilReadyAsync(session.RunAsync, async () =>
        {
            var frame = await received.Task.WaitAsync(TimeSpan.FromSeconds(10), ct);

            Assert.True(frame.IsRecast);
            Assert.Equal(identity.StationId, frame.StationId);
            Assert.True(relay.Status.Connected);
        });
    }

    [Fact(Timeout = 20000)]
    public async Task SingleTrackCompletesWithTheConfiguredInviteWhenStunFails()
    {
        var ct = TestContext.Current.CancellationToken;
        string track = await FfmpegTestRuntime.CreateTrackAsync(_root.FullName);
        using var stun = new UdpClient(new IPEndPoint(IPAddress.Loopback, 0));

        var options = Options(track) with
        {
            AdvertisedPort = 65000,
            StunHost = "127.0.0.1",
            StunPort = ((IPEndPoint)stun.Client.LocalEndPoint!).Port,
            AdvertiseStun = true
        };

        using var messages = new HeadlessServiceLog("Ready");
        using var factory = LoggerFactory.Create(builder => builder.AddProvider(messages));
        StationAnnouncement? local = null;

        var session = new CasterSession(options, new CasterLog(factory))
        {
            AdvertiseAsync = (announcement, token, active) =>
            {
                local = announcement();

                return KeepLocalAsync(announcement, token, active);
            }
        };

        var broadcast = session.RunAsync(ct);
        var probe = await stun.ReceiveAsync(ct);

        await stun.SendAsync(StunWireTests.CreateErrorReply(probe.Buffer), probe.RemoteEndPoint, ct);
        await broadcast;

        Assert.Contains(messages.Messages, text => text.StartsWith("STUN probe unavailable", StringComparison.Ordinal));
        Assert.NotNull(local);
        Assert.Equal(probe.RemoteEndPoint.Port, local.Port);

        var invite = local.ToInvite() with { Port = options.AdvertisedPort.Value };

        Assert.Contains($"Station invite: {invite.ToUri()}", messages.Messages);
        Assert.Contains(messages.Messages, text => text.StartsWith("Track 1/1", StringComparison.Ordinal));
        Assert.Contains("Shutting down", messages.Messages);
    }

    private CasterStartupOptions Options(string source) => new()
    {
        Source = source,
        SourceKind = RecastSourceKind.SingleAudioFile,
        Host = "127.0.0.1",
        IdentityPath = Path.Combine(_root.FullName, "identity.txt"),
        StationName = "Test radio",
        MaxChildren = 3,
        PerPeerBytesPerSecond = 65536
    };

    // Do not multicast the test station on the host network.
    private static Task KeepLocalAsync(Func<StationAnnouncement> announcement, CancellationToken ct, Func<bool>? active)
        => Task.Delay(Timeout.Infinite, ct);

    public void Dispose() => _root.Delete(recursive: true);
}
