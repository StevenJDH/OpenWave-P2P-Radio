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

using OpenWave.Media;
using OpenWave.Media.Playback;
using OpenWave.Network.Nodes;
using OpenWave.Protocol.Identity;
using OpenWave.Protocol.Wire;
using Xunit;

namespace OpenWave.Tests.Media;

public sealed class RecastPlaybackTests
{
    [Fact]
    public void DisablingShuffleRestoresOnlyUnplayedTracks()
    {
        int[] order = [4, 2, 3, 0, 1];
        RecastPlayback.ReorderPendingTracks(order, 2, shuffle: false);
        Assert.Equal([4, 2, 0, 1, 3], order);
        RecastPlayback.ReorderPendingTracks(order, 2, shuffle: true);
        Assert.Equal(4, order[0]);
        Assert.Equal(2, order[1]);
        Assert.Equal([0, 1, 3], order[2..].Order().ToArray());
    }

    [Fact(Timeout = 12000)]
    public async Task DeviceIndependentEncoderProducesSignedRecastThroughRelay()
    {
        using var identity = StationIdentity.Create();
        using var encoder = new OpusFrameEncoder();
        await using var caster = new RadioNode(identity);

        caster.Start();

        var invite = identity.CreateInvite("127.0.0.1", caster.Port);
        await using var relay = new RadioNode(invite);

        relay.Start();

        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);

        timeout.CancelAfter(TimeSpan.FromSeconds(8));
        await relay.JoinAsync(invite, timeout.Token);
        Assert.True(relay.Status.Connected);

        var relayInvite = invite with { Port = relay.Port };
        await using var listener = new RadioNode(relayInvite);

        listener.Start();
        await listener.JoinAsync(relayInvite, timeout.Token);
        Assert.True(listener.Status.Connected);

        var received = new TaskCompletionSource<AudioFrame>(TaskCreationOptions.RunContinuationsAsynchronously);

        listener.AudioReceived += frame => received.TrySetResult(frame);

        var opus = encoder.Encode(new short[OpusFrameEncoder.FrameSamples]);

        Assert.NotEmpty(opus);
        await caster.BroadcastAsync(opus, isRecast: true, timeout.Token);

        var frame = await received.Task.WaitAsync(TimeSpan.FromSeconds(3), timeout.Token);

        Assert.True(frame.IsRecast);
        Assert.Equal(opus, frame.Opus);
    }
}
