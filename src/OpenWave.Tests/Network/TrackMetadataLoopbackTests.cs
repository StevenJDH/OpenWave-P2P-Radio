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
using Xunit;

namespace OpenWave.Tests.Network;

public sealed class TrackMetadataLoopbackTests
{
    [Fact(Timeout = 15000)]
    public async Task VerifiedTrackAndChangesCrossARelay()
    {
        using var identity = StationIdentity.Create();
        await using var caster = new RadioNode(identity);

        caster.Start();

        var invite = identity.CreateInvite("127.0.0.1", caster.Port);
        await using var relay = new RadioNode(invite);

        relay.Start();

        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);

        timeout.CancelAfter(TimeSpan.FromSeconds(12));
        await relay.JoinAsync(invite, timeout.Token);

        var relayInvite = invite with { Port = relay.Port };
        await using var listener = new RadioNode(relayInvite);

        listener.Start();
        await listener.JoinAsync(relayInvite, timeout.Token);

        await caster.BroadcastTrackMetadataAsync("First title", "Example Artist", timeout.Token, "First Album");
        await UntilAsync(caster, listener, "First title", timeout.Token);
        Assert.Equal("Example Artist", listener.CurrentTrackMetadata?.Artist);
        Assert.Equal("First Album", listener.CurrentTrackMetadata?.Album);
        await caster.BroadcastTrackMetadataAsync("Next title", null, timeout.Token);
        await UntilAsync(caster, listener, "Next title", timeout.Token);
        Assert.Null(listener.CurrentTrackMetadata?.Artist);
        Assert.Null(listener.CurrentTrackMetadata?.Album);
    }

    [Fact(Timeout = 22000)]
    public async Task LateListenerReceivesPeriodicallyRepeatedTitle()
    {
        using var identity = StationIdentity.Create();
        await using var caster = new RadioNode(identity);

        caster.Start();

        var invite = identity.CreateInvite("127.0.0.1", caster.Port);
        await using var relay = new RadioNode(invite);

        relay.Start();

        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);

        timeout.CancelAfter(TimeSpan.FromSeconds(17));
        await relay.JoinAsync(invite, timeout.Token);

        // The metadata was published before this listener joined the relay.
        await caster.BroadcastTrackMetadataAsync("Already playing", null, timeout.Token);
        await Task.Delay(150, timeout.Token);

        var relayInvite = invite with { Port = relay.Port };
        await using var listener = new RadioNode(relayInvite);

        listener.Start();
        await listener.JoinAsync(relayInvite, timeout.Token);

        while (listener.CurrentTrackMetadata?.Title != "Already playing")
        {
            await caster.BroadcastAsync(new byte[] { 1, 2, 3 }, true, timeout.Token);
            await Task.Delay(100, timeout.Token);
        }

        Assert.Equal("Already playing", listener.CurrentTrackMetadata?.Title);
    }

    private static async Task UntilAsync(RadioNode caster, RadioNode listener,
        string expectedTitle, CancellationToken token)
    {
        while (listener.CurrentTrackMetadata?.Title != expectedTitle)
        {
            await caster.BroadcastAsync(new byte[] { 1, 2, 3 }, true, token);
            await Task.Delay(50, token);
        }
    }
}
