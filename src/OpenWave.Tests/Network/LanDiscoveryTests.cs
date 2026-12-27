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
using System.Text.Json;
using OpenWave.Network.Directory;
using OpenWave.Network.Discovery;
using OpenWave.Protocol.Identity;
using Xunit;

namespace OpenWave.Tests.Network;

public sealed class LanDiscoveryTests
{
    private static readonly IPEndPoint Sender = new(IPAddress.Loopback, 53000);

    [Fact]
    public void SenderAddressReplacesAdvertisedHostButPreservesListeningPortAndIdentity()
    {
        using var origin = StationIdentity.Create();
        var station = Announcement(origin);
        var packet = LanDiscovery.EncodeAnnouncement(station);

        Assert.NotNull(packet);

        var result = LanDiscovery.DecodeAnnouncement(new UdpReceiveResult(packet, Sender));

        Assert.Equal(station with { Host = Sender.Address.ToString() }, result);
    }

    [Fact]
    public void LongNamesAreCompactedWithoutChangingSignedMetadata()
    {
        using var origin = StationIdentity.Create();
        var station = Announcement(origin, new string('音', 80));

        Assert.True(Serialize(station).Length > 1400);

        var packet = LanDiscovery.EncodeAnnouncement(station);

        Assert.NotNull(packet);
        Assert.InRange(packet.Length, 1, 1400);

        var result = LanDiscovery.DecodeAnnouncement(new UdpReceiveResult(packet, Sender));

        Assert.NotNull(result);
        Assert.Equal(station.Descriptor, result.Descriptor);
        Assert.Equal(origin.CreateInvite(Sender.Address.ToString(), station.Port), result.ToInvite());
    }

    [Fact]
    public void SizeLimitAppliesBeforeParsingEvenWhenTheJsonIsValid()
    {
        using var origin = StationIdentity.Create();
        var encoded = Serialize(Announcement(origin));
        var packet = new byte[1400];

        Array.Fill(packet, (byte)' ');
        encoded.CopyTo(packet, 0);

        Assert.NotNull(LanDiscovery.DecodeAnnouncement(new UdpReceiveResult(packet, Sender)));
        Assert.Null(LanDiscovery.DecodeAnnouncement(new UdpReceiveResult([.. packet, (byte)' '], Sender)));
        Assert.Null(LanDiscovery.DecodeAnnouncement(new UdpReceiveResult("{"u8.ToArray(), Sender)));
        Assert.Null(LanDiscovery.DecodeAnnouncement(new UdpReceiveResult("null"u8.ToArray(), Sender)));
    }

    [Fact]
    public void InvalidEndpointOrDescriptorCannotBePublishedOrAccepted()
    {
        using var origin = StationIdentity.Create();
        using var other = StationIdentity.Create();
        var station = Announcement(origin);

        StationAnnouncement[] invalid =
        [
            station with { Port = 0 },
            station with { AvailableSlots = -1 },
            station with { Role = "listener" },
            station with { Descriptor = StationDescriptor.Sign(other, station.Name, 1) },
            station with { Descriptor = station.Descriptor! with { Name = "Changed" } }
        ];

        foreach (var item in invalid)
        {
            Assert.Throws<ArgumentException>(() => LanDiscovery.EncodeAnnouncement(item));
            Assert.Null(LanDiscovery.DecodeAnnouncement(new UdpReceiveResult(Serialize(item), Sender)));
        }
    }

    [Fact]
    public async Task InactiveAdvertiserWaitsForCancellationWithoutRequestingStationData()
    {
        var ct = TestContext.Current.CancellationToken;
        using var stop = CancellationTokenSource.CreateLinkedTokenSource(ct);
        var checkedActivity = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var advertising = LanDiscovery.AdvertiseAsync(
            () => throw new InvalidOperationException("An inactive station must not request an announcement."),
            stop.Token, () =>
            {
                checkedActivity.TrySetResult();

                return false;
            });

        try
        {
            await checkedActivity.Task.WaitAsync(TimeSpan.FromSeconds(5), ct);
            Assert.False(advertising.IsCompleted);
        }
        finally
        {
            await stop.CancelAsync();
        }

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => advertising.WaitAsync(TimeSpan.FromSeconds(5), ct));
    }

    // These integration tests require a multicast-capable IPv4 interface and the discovery port.
    [Fact]
    public async Task CancellingAnIdleListenerInterruptsThePendingReceive()
    {
        var ct = TestContext.Current.CancellationToken;
        using var stop = CancellationTokenSource.CreateLinkedTokenSource(ct);
        var listening = ReceiveStationAsync(Guid.NewGuid(), stop.Token);

        await stop.CancelAsync();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => listening.WaitAsync(TimeSpan.FromSeconds(5), ct));
    }

    [Fact]
    public async Task MulticastRoundTripPreservesSignedIdentityAndListeningPort()
    {
        using var origin = StationIdentity.Create();
        var station = Announcement(origin);
        var ct = TestContext.Current.CancellationToken;
        using var stop = CancellationTokenSource.CreateLinkedTokenSource(ct);
        var listening = ReceiveStationAsync(station.StationId, stop.Token);
        var advertising = LanDiscovery.AdvertiseAsync(station, stop.Token);
        var timeout = Task.Delay(TimeSpan.FromSeconds(10), stop.Token);

        // A failed advertiser cannot deliver a packet. Stop the other task immediately.
        var first = await Task.WhenAny(listening, advertising, timeout);

        await stop.CancelAsync();

        try
        {
            await Task.WhenAll(listening, advertising).WaitAsync(TimeSpan.FromSeconds(5), ct);
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested)
        {
            // The shared token stops the pending receive or the periodic advertiser.
        }
        catch (SocketException error) when (OperatingSystem.IsMacOS() &&
            Environment.GetEnvironmentVariable("GITHUB_ACTIONS") == "true" &&
            first == advertising && listening.IsCanceled && !ct.IsCancellationRequested &&
            error.SocketErrorCode == SocketError.NetworkUnreachable)
        {
            Assert.Skip("The macOS runner could not send IPv4 multicast on any LAN interface.");
        }

        ct.ThrowIfCancellationRequested();
        if (first == timeout)
        {
            Assert.Fail("No matching multicast announcement arrived within 10 seconds.");
        }

        Assert.Same(listening, first);
        var received = await listening;

        Assert.Equal(AddressFamily.InterNetwork, IPAddress.Parse(received.Host).AddressFamily);
        Assert.Equal(station with { Host = received.Host }, received);
        Assert.Equal(origin.CreateInvite(received.Host, station.Port), received.ToInvite());
    }

    private static async Task<StationAnnouncement> ReceiveStationAsync(Guid stationId, CancellationToken ct)
    {
        await foreach (var station in LanDiscovery.ListenAsync(ct))
        {
            if (station.StationId == stationId)
            {
                return station;
            }
        }

        ct.ThrowIfCancellationRequested();

        throw new InvalidOperationException("LAN discovery stopped before receiving the expected station.");
    }

    private static StationAnnouncement Announcement(StationIdentity origin, string name = "Test radio")
        => new(origin.StationId, name, "station.example", 43120, origin.PublicKey, true, "caster")
        {
            AvailableSlots = 3,
            Descriptor = StationDescriptor.Sign(origin, name, 1)
        };

    private static byte[] Serialize(StationAnnouncement station)
        => JsonSerializer.SerializeToUtf8Bytes(station, NetworkJsonContext.Default.StationAnnouncement);
}
