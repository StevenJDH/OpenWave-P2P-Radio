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

using OpenWave.Media.Files;
using OpenWave.Protocol.Wire;

namespace OpenWave.Recording;

/// <summary>
/// A bounded, per-recording timeline of authenticated Recast announcements.
/// The caller supplies only verified station metadata, at the position of a PCM
/// frame submitted for recording. Positions are observations, not exact boundaries.
/// Access is serialized by AudioRecorder. This collector is not thread-safe.
/// </summary>
public sealed class RecordingTrackTimeline
{
    public const int MaximumEntries = 4_096;
    private const int SamplesPerMillisecond = 48; // Recording input is 48-kHz mono.
    private readonly Guid _stationId;
    private readonly List<RecordingTrack> _tracks = [];
    private ulong _lastEpoch;
    private uint _lastSequence;
    private bool _inStandby;
    public bool HasObservedStandby { get; private set; }

    public RecordingTrackTimeline(Guid stationId) => _stationId = stationId;

    public bool IsTruncated { get; private set; }

    /// <summary>
    /// Observe only verified metadata. Repeated heartbeats do not add entries.
    /// </summary>
    public void Observe(TrackMetadataFrame? metadata, bool isRecast, long submittedSamples)
    {
        // Never allow a cached title to become a microphone segment entry.
        _inStandby = false;

        if (!isRecast || metadata is not { IsStandby: false } track)
        {
            return;
        }

        if (track.StationId != _stationId || track.SessionEpoch == 0 ||
            track.Sequence == 0 || string.IsNullOrWhiteSpace(track.Title))
        {
            return;
        }

        // The metadata sequence is unique per announcement within its signed epoch.
        // Do not collapse equal song names: repeat/shuffle can play a song again.
        if (track.SessionEpoch < _lastEpoch ||
            (track.SessionEpoch == _lastEpoch && track.Sequence <= _lastSequence))
        {
            return;
        }

        _lastEpoch = track.SessionEpoch;
        _lastSequence = track.Sequence;

        if (_tracks.Count == MaximumEntries)
        {
            IsTruncated = true;

            return;
        }

        // Title/artist are already resolved and cleaned by the origin. Apply exactly
        // the album presentation policy used by Tuner NOW PLAYING. Do not retain
        // an album value that the UI hides as a duplicate of title or artist.
        string? album = AudioTrackMetadataReader.ShouldDisplayAlbum(
            track.Title, track.Artist, track.Album) ? track.Album : null;

        _tracks.Add(new RecordingTrack(
            Math.Max(0, submittedSamples) / SamplesPerMillisecond,
            track.Title, track.Artist, album));
    }

    /// <summary>
    /// One marker per signed standby interval, at the compressed PCM offset.
    /// </summary>
    public void ObserveStandby(long submittedSamples)
    {
        HasObservedStandby = true;

        if (_inStandby)
        {
            return;
        }

        _inStandby = true;

        if (_tracks.Count == MaximumEntries)
        {
            IsTruncated = true;

            return;
        }

        _tracks.Add(new RecordingTrack(Math.Max(0, submittedSamples) / SamplesPerMillisecond,
            TrackMetadataWire.StandbyTitle, null, null, IsStandby: true));
    }

    public RecordingTrack[]? Snapshot()
        => _tracks.Count == 0 ? null : _tracks.ToArray();
}
