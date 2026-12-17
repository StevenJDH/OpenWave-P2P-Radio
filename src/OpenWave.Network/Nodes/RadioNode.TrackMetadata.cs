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
using OpenWave.Network.Peers;
using OpenWave.Protocol.Wire;

namespace OpenWave.Network.Nodes;

public sealed partial class RadioNode
{
    // Keep malformed metadata bursts from consuming the audio verification budget.
    private readonly VerificationBudget _metadataVerificationBudget = new(perSecond: RadioNodeLimits.MetadataVerificationsPerSecond,
        capacity: RadioNodeLimits.MetadataVerificationCapacity);
    private uint _metadataSequence;
    private byte[]? _latestTrackPacket;
    private TrackMetadataFrame? _latestTrackMetadata;
    private int _metadataHeartbeatTicks;

    /// <summary>
    /// Latest verified title, only when it matches the current audio session.
    /// </summary>
    public TrackMetadataFrame? CurrentTrackMetadata
    {
        get
        {
            lock (_stateLock)
            {
                return _latestTrackMetadata is { } track && track.SessionEpoch == _highestReceivedEpoch
                    ? track : null;
            }
        }
    }

    /// <summary>
    /// Publish the current Recast title using the same identity and epoch as audio.
    /// </summary>
    public Task BroadcastTrackMetadataAsync(string title, string? artist, CancellationToken ct,
        string? album = null, bool isStandby = false)
    {
        ct.ThrowIfCancellationRequested();

        if (_identity is null)
        {
            throw new InvalidOperationException("Only the broadcaster may sign track metadata.");
        }

        byte[] packet;

        lock (_sequenceLock)
        {
            packet = TrackMetadataWire.Encode(_identity, _originEpoch, ++_metadataSequence, title, artist, album, isStandby);
        }

        lock (_stateLock)
        {
            _latestTrackPacket = packet;
        }

        Forward(packet);

        return Task.CompletedTask;
    }

    // Called every two seconds by the existing maintenance loop, only at the origin.
    // Repeating the identical signed datagram allows late joiners to receive a title
    // without requiring a request or exposing metadata to the discovery directory.
    private void RefreshTrackMetadata()
    {
        if (++_metadataHeartbeatTicks % 4 != 0)
        {
            return;
        }

        byte[]? packet;

        lock (_stateLock)
        {
            packet = _latestTrackPacket;
        }

        if (packet is not null)
        {
            Forward(packet);
        }
    }

    private void OnAudioEpochAdvanced(ulong epoch)
    {
        lock (_stateLock)
        {
            _highestReceivedEpoch = epoch;

            if (_latestTrackMetadata is { } track && track.SessionEpoch != epoch)
            {
                _latestTrackMetadata = null;
                _latestTrackPacket = null;
            }
        }
    }

    private void HandleTrackMetadata(UdpReceiveResult message)
    {
        if (_identity is not null)
        {
            return;
        }

        IPEndPoint? parent;
        byte[]? cached;
        TrackMetadataFrame? previous;

        lock (_stateLock)
        {
            parent = _parent;
            cached = _latestTrackPacket;
            previous = _latestTrackMetadata;
        }

        var packet = message.Buffer;

        if (parent is null || !parent.Equals(message.RemoteEndPoint) ||
            !TrackMetadataWire.TryReadPrefix(packet, out var stationId, out var epoch, out var sequence) ||
            stationId != _stationId || epoch < _highestReceivedEpoch)
        {
            return;
        }

        // The origin periodically repeats the identical signed packet. Cached bytes
        // were already authenticated. Relays must still forward repetitions so that
        // descendants joining between track changes receive the current title.
        if (cached is not null && packet.AsSpan().SequenceEqual(cached))
        {
            Forward(packet);

            return;
        }

        if (previous is { } last &&
            (epoch < last.SessionEpoch || epoch == last.SessionEpoch && sequence <= last.Sequence))
        {
            return;
        }

        if (!_metadataVerificationBudget.TryConsume() ||
            !TrackMetadataWire.TryDecode(packet, _verifier, out var metadata))
        {
            Interlocked.Increment(ref _rejectedPackets);

            return;
        }

        lock (_stateLock)
        {
            _latestTrackPacket = packet;
            _latestTrackMetadata = metadata;
        }

        Forward(packet);
    }
}
