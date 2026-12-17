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

using Xunit;
using OpenWave.Network.Nodes;
using OpenWave.Protocol.Identity;
using OpenWave.Protocol.Wire;

namespace OpenWave.Tests.Network;

public sealed class LoopbackTests
{
    [Fact(Timeout = 12000)]
    public async Task DirectoryCandidatesCannotPreemptInitialPreferredEndpoint()
    {
        using var identity = StationIdentity.Create();
        await using var preferred = new RadioNode(identity);
        await using var alternative = new RadioNode(identity);

        preferred.Start();
        alternative.Start();

        var invite = identity.CreateInvite("127.0.0.1", preferred.Port);
        await using var listener = new RadioNode(invite);

        listener.Start();

        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(
            TestContext.Current.CancellationToken);

        timeout.CancelAfter(TimeSpan.FromSeconds(10));

        // Model the initial directory refresh completing before JoinAsync starts.
        listener.UpdateDirectoryCandidates([
            (new System.Net.IPEndPoint(System.Net.IPAddress.Loopback, alternative.Port), 3)]);
        // Give the maintenance loop two opportunities to attempt an automatic JOIN.
        await Task.Delay(RadioNodeLimits.MaintenanceInterval * 2 + TimeSpan.FromMilliseconds(250), timeout.Token);
        Assert.False(listener.Status.Connected);
        Assert.Equal(0, alternative.Status.Children);

        await listener.JoinAsync(invite, timeout.Token);
        Assert.True(listener.Status.Connected);
        Assert.Equal(preferred.Port, ParsePort(listener.Status.Parent));
        Assert.Equal(0, alternative.Status.Children);
    }

    [Fact(Timeout = 12000)]
    public async Task SignedAudioCrossesTwoRelaysWithoutReencoding()
    {
        using var identity = StationIdentity.Create();
        await using var caster = new RadioNode(identity);

        caster.Start();

        var invite = identity.CreateInvite("127.0.0.1", caster.Port);
        await using var relay = new RadioNode(invite);

        relay.Start();

        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(
            TestContext.Current.CancellationToken);

        timeout.CancelAfter(TimeSpan.FromSeconds(8));
        await relay.JoinAsync(invite, timeout.Token);
        Assert.True(relay.Status.Connected);

        var relayInvite = invite with { Port = relay.Port };
        await using var listener = new RadioNode(relayInvite);

        listener.Start();
        await listener.JoinAsync(relayInvite, timeout.Token);
        Assert.True(listener.Status.Connected);

        var message = new TaskCompletionSource<AudioFrame>(TaskCreationOptions.RunContinuationsAsynchronously);

        listener.AudioReceived += frame => message.TrySetResult(frame);
        await caster.BroadcastAsync(new byte[] { 22, 33, 44 }, isRecast: true, timeout.Token);

        var audio = await message.Task.WaitAsync(TimeSpan.FromSeconds(3), timeout.Token);

        Assert.Equal([22, 33, 44], audio.Opus);
        Assert.True(audio.IsRecast);
        Assert.Equal(1, caster.Status.Children);
        Assert.Equal(1, caster.Status.OriginatedPackets);
        Assert.Equal(0, caster.Status.AudioPackets); // Receive-only counter.
        Assert.Equal(1, relay.Status.Children);
    }

    [Fact(Timeout = 12000)]
    public async Task ManuallyPreferredRelayIsJoinedBeforeCasterAlternative()
    {
        using var identity = StationIdentity.Create();
        await using var caster = new RadioNode(identity);

        caster.Start();

        var origin = identity.CreateInvite("127.0.0.1", caster.Port);
        await using var relay = new RadioNode(origin);

        relay.Start();

        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(
            TestContext.Current.CancellationToken);

        timeout.CancelAfter(TimeSpan.FromSeconds(10));
        await relay.JoinAsync(origin, timeout.Token);
        Assert.True(relay.Status.Connected);

        await using var listener = new RadioNode(origin);

        listener.Start();
        await listener.JoinAsync(origin with { Port = relay.Port }, timeout.Token, [origin]);
        Assert.True(listener.Status.Connected);
        Assert.Equal(relay.Port, ParsePort(listener.Status.Parent));
    }

    [Fact(Timeout = 12000)]
    public async Task UnreachablePreferredEndpointFallsBackToAnotherDiscoveredAddress()
    {
        using var identity = StationIdentity.Create();
        await using var caster = new RadioNode(identity);

        caster.Start();

        var origin = identity.CreateInvite("127.0.0.1", caster.Port);
        // The bound silent endpoint will never send a JOIN/ACCEPT response.
        using var silent = new System.Net.Sockets.UdpClient(
            new System.Net.IPEndPoint(System.Net.IPAddress.Loopback, 0));
        var silentPort = ((System.Net.IPEndPoint)silent.Client.LocalEndPoint!).Port;
        await using var listener = new RadioNode(origin);

        listener.Start();

        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(
            TestContext.Current.CancellationToken);

        timeout.CancelAfter(TimeSpan.FromSeconds(10));
        await listener.JoinAsync(origin with { Port = silentPort }, timeout.Token, [origin]);
        Assert.True(listener.Status.Connected);
        Assert.Equal(caster.Port, ParsePort(listener.Status.Parent));
    }

    [Fact(Timeout = 30000)]
    public async Task ListenerCanFailOverToKnownAlternativeAfterRelayStops()
    {
        using var identity = StationIdentity.Create();
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(
            TestContext.Current.CancellationToken);

        timeout.CancelAfter(TimeSpan.FromSeconds(25));

        await using var caster = new RadioNode(identity);

        caster.Start();

        var original = identity.CreateInvite("127.0.0.1", caster.Port);
        var relay = new RadioNode(original);
        var listener = new RadioNode(original);
        var relayDisposed = false;

        try
        {
            relay.Start();
            await relay.JoinAsync(original, timeout.Token);
            Assert.True(relay.Status.Connected);
            listener.Start();
            await listener.JoinAsync(original with { Port = relay.Port }, timeout.Token);
            Assert.Equal(relay.Port, ParsePort(listener.Status.Parent));
            await listener.AddCandidateAsync(original.Host, original.Port, timeout.Token);
            await relay.DisposeAsync();
            relayDisposed = true;

            var deadline = DateTimeOffset.UtcNow.AddSeconds(21);

            while (DateTimeOffset.UtcNow < deadline && !timeout.IsCancellationRequested)
            {
                await caster.BroadcastAsync(new byte[] { 42, 43 }, false, timeout.Token);

                if (listener.Status.Connected &&
                    ParsePort(listener.Status.Parent) == caster.Port)
                {
                    Assert.True(listener.Status.Failovers >= 1);

                    return;
                }

                await Task.Delay(200, timeout.Token);
            }

            Assert.Fail("Listener did not connect to the known fallback caster.");
        }
        finally
        {
            await listener.DisposeAsync();

            if (!relayDisposed)
            {
                await relay.DisposeAsync();
            }
        }
    }

    [Fact(Timeout = 16000)]
    public async Task NewlyDiscoveredEndpointConnectsAfterInitialJoinFails()
    {
        using var identity = StationIdentity.Create();
        await using var caster = new RadioNode(identity);

        caster.Start();

        using var silent = new System.Net.Sockets.UdpClient(
            new System.Net.IPEndPoint(System.Net.IPAddress.Loopback, 0));
        var silentPort = ((System.Net.IPEndPoint)silent.Client.LocalEndPoint!).Port;
        var unavailable = identity.CreateInvite("127.0.0.1", silentPort);
        await using var tuner = new RadioNode(unavailable);

        tuner.Start();

        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(
            TestContext.Current.CancellationToken);

        timeout.CancelAfter(TimeSpan.FromSeconds(12));

        await tuner.JoinAsync(unavailable, timeout.Token);
        Assert.False(tuner.Status.Connected);
        await tuner.AddCandidateAsync("127.0.0.1", caster.Port, timeout.Token);

        while (!tuner.Status.Connected && !timeout.IsCancellationRequested)
        {
            await Task.Delay(50, timeout.Token);
        }

        Assert.True(tuner.Status.Connected);
        Assert.Equal(caster.Port, ParsePort(tuner.Status.Parent));
    }

    private static int ParsePort(string? endpoint)
        => int.TryParse(endpoint?.Split(':').LastOrDefault(), out var port) ? port : 0;
}
