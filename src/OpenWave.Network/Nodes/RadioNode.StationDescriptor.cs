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
using System.Text.Json;
using OpenWave.Network.Directory;
using OpenWave.Network.Discovery;
using OpenWave.Network.Peers;

namespace OpenWave.Network.Nodes;

public sealed partial class RadioNode
{
    private static ReadOnlySpan<byte> DescriptorMagic => "OSD1"u8;
    private readonly string _stationPublicKey;
    private readonly VerificationBudget _descriptorBudget = new(perSecond: RadioNodeLimits.DescriptorVerificationsPerSecond,
        capacity: RadioNodeLimits.DescriptorVerificationCapacity);
    private StationDescriptor? _descriptor;
    private byte[]? _descriptorPacket;
    private int _descriptorHeartbeatTicks;
    private long _lastDescriptorForward;

    /// <summary>
    /// Origin metadata for the current verified audio epoch.
    /// </summary>
    public StationDescriptor? CurrentStationDescriptor
    {
        get
        {
            lock (_stateLock)
            {
                return _descriptor is { } descriptor && (IsCaster || descriptor.Revision == _highestReceivedEpoch)
                    ? descriptor : null;
            }
        }
    }

    /// <summary>
    /// One signed descriptor is reused by all downstream peers, at any depth.
    /// </summary>
    public StationDescriptor PublishStationDescriptor(string name)
    {
        if (_identity is null)
        {
            throw new InvalidOperationException("Only the origin signs station metadata.");
        }

        var descriptor = StationDescriptor.Sign(_identity, name, _originEpoch);
        var payload = JsonSerializer.SerializeToUtf8Bytes(descriptor, NetworkJsonContext.Default.StationDescriptor);
        var packet = new byte[DescriptorMagic.Length + payload.Length];

        DescriptorMagic.CopyTo(packet);
        payload.CopyTo(packet, DescriptorMagic.Length);

        if (packet.Length > 1200)
        {
            throw new ArgumentException("Station descriptor exceeds packet bounds.", nameof(name));
        }

        lock (_stateLock)
        {
            _descriptor = descriptor;
            _descriptorPacket = packet;
        }

        Forward(packet);

        return descriptor;
    }

    private void RefreshStationDescriptor()
    {
        if (++_descriptorHeartbeatTicks % 4 != 0)
        {
            return;
        }

        byte[]? packet;

        lock (_stateLock)
        {
            packet = _descriptorPacket;
        }

        if (packet is not null)
        {
            Forward(packet);
        }
    }

    private bool TryHandleStationDescriptor(UdpReceiveResult message)
    {
        if (!message.Buffer.AsSpan().StartsWith(DescriptorMagic))
        {
            return false;
        }

        if (IsCaster || message.Buffer.Length is < 5 or > 1200)
        {
            return true;
        }

        byte[]? previous;

        lock (_stateLock)
        {
            if (_parent?.Equals(message.RemoteEndPoint) != true)
            {
                return true;
            }

            previous = _descriptor is { } cached && cached.Revision >= _highestReceivedEpoch ? _descriptorPacket : null;
        }

        if (previous is not null && message.Buffer.AsSpan().SequenceEqual(previous))
        {
            ForwardDescriptor(message.Buffer);

            return true;
        }

        if (!_descriptorBudget.TryConsume())
        {
            return true;
        }

        try
        {
            var descriptor = JsonSerializer.Deserialize(message.Buffer.AsSpan(DescriptorMagic.Length),
                NetworkJsonContext.Default.StationDescriptor);

            if (descriptor is not null && descriptor.Verify(_stationId, _stationPublicKey) &&
                CacheDescriptor(descriptor, message))
            {
                ForwardDescriptor(message.Buffer);
            }
        }
        catch (JsonException)
        {
            // Untrusted network payload.
        }

        return true;
    }

    private bool CacheDescriptor(StationDescriptor descriptor, UdpReceiveResult message)
    {
        lock (_stateLock)
        {
            if (_parent?.Equals(message.RemoteEndPoint) != true || descriptor.Revision < _highestReceivedEpoch ||
                (_descriptor is { } previous && descriptor.Revision <= previous.Revision))
            {
                return false;
            }

            _descriptor = descriptor;
            _descriptorPacket = message.Buffer;

            return true;
        }
    }

    private void ForwardDescriptor(byte[] packet)
    {
        // Bound repeated authenticated metadata so it cannot starve the audio queues.
        var now = System.Diagnostics.Stopwatch.GetTimestamp();

        if (_lastDescriptorForward != 0 &&
            System.Diagnostics.Stopwatch.GetElapsedTime(_lastDescriptorForward, now) < TimeSpan.FromSeconds(1))
        {
            return;
        }

        _lastDescriptorForward = now;
        Forward(packet);
    }
}
