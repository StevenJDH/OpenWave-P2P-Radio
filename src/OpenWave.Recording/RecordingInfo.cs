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


// Ignore Spelling: Json

using System.Text.Json.Serialization;

namespace OpenWave.Recording;

public enum RecordingSource
{
    Caster, Listener
}

/// <summary>
/// A verified track announcement first observed during recording. Its offset is
/// measured in submitted 48-kHz PCM, so it is approximate, not a song boundary.
/// </summary>
public sealed record RecordingTrack(long OffsetMilliseconds, string Title,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? Artist,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? Album,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] bool IsStandby = false);

public sealed record RecordingInfo(Guid StationId, string StationName,
    DateTimeOffset RecordedAt, RecordingSource Source, bool WasRecast)
{
    // Ordinary LIVE and unlabelled recordings retain their existing JSON shape.
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public IReadOnlyList<RecordingTrack>? Tracks { get; init; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public bool TrackTimelineTruncated { get; init; }

    /// <summary>
    /// Remember whether *any* verified audio in the recording was Recast.
    /// </summary>
    public RecordingInfo WithObservedRecast(bool isRecast)
        => isRecast && !WasRecast ? this with { WasRecast = true } : this;
}

[JsonSerializable(typeof(RecordingInfo))]
public partial class RecordingJsonContext : JsonSerializerContext;
