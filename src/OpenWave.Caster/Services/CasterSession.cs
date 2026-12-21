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

using OpenWave.Caster.Configuration;
using OpenWave.Caster.Infrastructure.Logging;
using OpenWave.Media;
using OpenWave.Media.FFmpeg;
using OpenWave.Media.Files;
using OpenWave.Media.Playback;
using OpenWave.Network.Discovery;
using OpenWave.Network.Nodes;
using OpenWave.Persistence;
using OpenWave.Protocol.Wire;

namespace OpenWave.Caster.Services;

/// <summary>
/// Owns one headless origin session, its background tasks and signing identity.
/// </summary>
internal sealed class CasterSession(CasterStartupOptions options, CasterLog log)
{
    internal LanAdvertiser AdvertiseAsync { get; init; } = LanDiscovery.AdvertiseAsync;

    internal async Task RunAsync(CancellationToken ct)
    {
        var playlist = RecastPlaylist.LoadForBroadcast(options.Source, options.SourceKind);

        await AudioFileReader.EnsureAvailableAsync(ct);

        if (FfmpegRuntime.UsesSystemFfmpeg)
        {
            log.AudioWarning("Using system FFmpeg because the openwave-ffmpeg build was not found. Format support and audio quality may vary by version.");
        }

        using var identity = StationIdentityStore.ForCaster(options.IdentityPath).LoadOrCreate();
        using var encoder = new OpusFrameEncoder();
        await using var node = new RadioNode(identity, options.Port, options.MaxChildren, options.PerPeerBytesPerSecond);

        node.Diagnostic += log.Diagnostic;
        node.Start();

        var station = new StationAnnouncement(identity.StationId, options.StationName, options.Host,
            options.AdvertisedPort ?? node.Port, identity.PublicKey, true, "caster")
        {
            Descriptor = node.PublishStationDescriptor(options.StationName)
        };

        var connectivity = new CasterConnectivity(options, node, station, log);

        if (options.StunHost is not null)
        {
            await connectivity.InitializeStunAsync(options.StunHost, ct);
        }

        log.StationDetails(station.Name, station.StationId);
        log.NetworkLimits(node.Port, options.MaxChildren, options.PerPeerBytesPerSecond);
        log.Invite(connectivity.CurrentAdvertisement.ToInvite().ToUri());
        log.PlaylistDetails(playlist.Count, options.Shuffle, options.Repeat);
        log.Ready();

        using var lifetime = CancellationTokenSource.CreateLinkedTokenSource(ct);
        var token = lifetime.Token;
        var tasks = new List<Task>
        {
            StreamAsync(node, encoder, playlist, token),
            connectivity.RunLanAsync(AdvertiseAsync, token),
            MonitorAsync(node, token)
        };

        if (options.DirectoryUrl is not null)
        {
            tasks.Add(connectivity.RunDirectoryAsync(identity, options.DirectoryUrl, token));
            tasks.Add(connectivity.RunReferralDiscoveryAsync(options.DirectoryUrl, token));
        }

        if (options.UplinkHost is not null)
        {
            tasks.Add(node.RunReverseUplinkAsync(options.UplinkHost, options.UplinkPort, token));
        }

        if (options.StunHost is not null)
        {
            tasks.Add(connectivity.RunStunAsync(options.StunHost, token));
        }

        try
        {
            // A failed worker must not leave the process claiming to broadcast. Recoverable
            // directory/STUN/LAN failures are handled in their own loops.
            var completed = await Task.WhenAny(tasks);

            await completed;
        }
        finally
        {
            await lifetime.CancelAsync();

            try
            {
                await Task.WhenAll(tasks);
            }
            catch (OperationCanceledException) when (lifetime.IsCancellationRequested)
            {
                // Expected cancellation during Caster shutdown.
            }

            log.Shutdown();
        }
    }

    private Task StreamAsync(RadioNode node, OpusFrameEncoder encoder, RecastPlaylist playlist, CancellationToken ct)
        => RecastPlayback.RunAsync(playlist, () => options.Shuffle, () => options.Repeat,
            new RecastPlaybackCallbacks(async (_, info, position, total, token) =>
            {
                await node.BroadcastTrackMetadataAsync(info.Title, info.Artist, token, info.Album);
                log.TrackStarted(position, total, info.Title, info.Artist);
            }, (samples, token) => node.BroadcastAsync(encoder.Encode(samples), true, token),
            StandbyStarted: async (reason, token) =>
            {
                await node.BroadcastTrackMetadataAsync(TrackMetadataWire.StandbyTitle, null, token, isStandby: true);
                log.StandbyStarted(reason);
            },
            StandbyFrameReady: (samples, token) => node.BroadcastAsync(encoder.Encode(samples), true, token, isStandby: true),
            Diagnostic: message => log.Track(message)), ct);

    private async Task MonitorAsync(RadioNode node, CancellationToken ct)
    {
        using var timer = new PeriodicTimer(TimeSpan.FromSeconds(10));

        while (await timer.WaitForNextTickAsync(ct))
        {
            log.Counters(node.Status, options.UplinkHost is not null, node.ReverseUplinkConnected);
        }
    }
}
