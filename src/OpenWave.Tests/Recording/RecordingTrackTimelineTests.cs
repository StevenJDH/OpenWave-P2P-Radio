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

using System.Text.Json;
using OpenWave.Protocol.Wire;
using OpenWave.Recording;
using Xunit;

namespace OpenWave.Tests.Recording;

public sealed class RecordingTrackTimelineTests
{
    [Fact]
    public void RepeatedAnnouncementsAreIgnoredButGenuineReplaysOfTheSongAreRecorded()
    {
        var station = Guid.NewGuid();
        var timeline = new RecordingTrackTimeline(station);
        var first = new TrackMetadataFrame(station, 100, 1, "One More Time", "Daft Punk", "Discovery");

        timeline.Observe(first, true, 0);
        timeline.Observe(first, true, 48_000 * 8L); // Same signed announcement, retransmitted.
        timeline.Observe(first with { Sequence = 2 }, true, 48_000 * 180L);

        var tracks = Assert.IsType<RecordingTrack[]>(timeline.Snapshot());

        Assert.Equal(2, tracks.Length);
        Assert.Equal(0, tracks[0].OffsetMilliseconds);
        Assert.Equal(180_000, tracks[1].OffsetMilliseconds);
        Assert.Equal("One More Time", tracks[1].Title);
        Assert.Equal("Daft Punk", tracks[1].Artist);
        Assert.Equal("Discovery", tracks[1].Album);
    }

    [Fact]
    public void LateStartRecordsFirstObservationAtItsOwnRecordingOffset()
    {
        var station = Guid.NewGuid();
        var timeline = new RecordingTrackTimeline(station);

        timeline.Observe(new TrackMetadataFrame(station, 9, 23, "Already playing", null), true, 960);
        Assert.Equal(20, Assert.Single(timeline.Snapshot()!).OffsetMilliseconds);
    }

    [Fact]
    public void OlderEpochsAndSequencesAndWrongStationsCannotProduceEntries()
    {
        var station = Guid.NewGuid();
        var timeline = new RecordingTrackTimeline(station);

        timeline.Observe(new TrackMetadataFrame(station, 7, 3, "A", null), true, 0);
        timeline.Observe(new TrackMetadataFrame(station, 7, 2, "Old", null), true, 960);
        timeline.Observe(new TrackMetadataFrame(station, 6, 9, "Old epoch", null), true, 960);
        timeline.Observe(new TrackMetadataFrame(Guid.NewGuid(), 8, 1, "Wrong station", null), true, 960);
        timeline.Observe(new TrackMetadataFrame(station, 8, 1, "New epoch", null), true, 1_920);
        Assert.Equal(new[] { "A", "New epoch" }, timeline.Snapshot()!.Select(x => x.Title));
        Assert.False(timeline.IsTruncated);
    }

    [Fact]
    public void AlbumDuplicatesFollowNowPlayingPolicy()
    {
        var station = Guid.NewGuid();
        var timeline = new RecordingTrackTimeline(station);

        timeline.Observe(new TrackMetadataFrame(station, 1, 1, "Song", "Artist", " song "), true, 0);
        timeline.Observe(new TrackMetadataFrame(station, 1, 2, "Another", "Artist", "ARTIST"), true, 960);
        timeline.Observe(new TrackMetadataFrame(station, 1, 3, "Third", "Artist", "Album"), true, 1_920);

        var tracks = timeline.Snapshot()!;

        Assert.Null(tracks[0].Album);
        Assert.Null(tracks[1].Album);
        Assert.Equal("Album", tracks[2].Album);
    }

    [Fact]
    public void CollectionIsBoundedAndReportsTruncation()
    {
        var station = Guid.NewGuid();
        var timeline = new RecordingTrackTimeline(station);

        for (uint seq = 1; seq <= RecordingTrackTimeline.MaximumEntries + 1; seq++)
        {
            timeline.Observe(new TrackMetadataFrame(station, 1, seq, "Track", null), true, seq * 960L);
        }

        Assert.Equal(RecordingTrackTimeline.MaximumEntries, timeline.Snapshot()!.Length);
        Assert.True(timeline.IsTruncated);
    }

    [Fact]
    public void RecastThenLiveThenRecastKeepsOnlyDistinctVerifiedTrackAnnouncements()
    {
        var station = Guid.NewGuid();
        var timeline = new RecordingTrackTimeline(station);
        var first = new TrackMetadataFrame(station, 10, 4, "First song", "Artist", "Album");
        var next = new TrackMetadataFrame(station, 11, 1, "Second song", "Artist", "Album");

        timeline.Observe(first, true, 0);
        timeline.Observe(first, true, 48_000 * 3L); // Same origin heartbeat.
        // LIVE may retain an already-verified cached Recast announcement, but never log it.
        timeline.Observe(first, false, 48_000 * 6L);
        timeline.Observe(null, false, 48_000 * 9L);
        // New Caster session: the signed metadata sequence restarts at 1.
        timeline.Observe(next, true, 48_000 * 12L);
        timeline.Observe(next, true, 48_000 * 15L);

        var history = timeline.Snapshot()!;

        Assert.Equal(2, history.Length);
        Assert.Equal(new[] { "First song", "Second song" }, history.Select(x => x.Title));
        Assert.Equal(new long[] { 0, 12_000 }, history.Select(x => x.OffsetMilliseconds));
        Assert.False(timeline.IsTruncated);
    }

    [Fact]
    public void WasRecastStaysTrueAcrossRecastToLiveAndLiveToRecastTransitions()
    {
        var info = new RecordingInfo(Guid.NewGuid(), "Station", DateTimeOffset.UtcNow,
            RecordingSource.Listener, WasRecast: false);

        Assert.False(info.WithObservedRecast(false).WasRecast); // Microphone only.

        var afterRecast = info.WithObservedRecast(true);

        Assert.True(afterRecast.WasRecast);

        var backToLive = afterRecast.WithObservedRecast(false);

        Assert.True(backToLive.WasRecast);
        Assert.True(backToLive.WithObservedRecast(true).WasRecast);

        using var document = JsonDocument.Parse(JsonSerializer.SerializeToUtf8Bytes(backToLive,
            RecordingJsonContext.Default.RecordingInfo));

        Assert.True(document.RootElement.GetProperty("WasRecast").GetBoolean());
        Assert.False(document.RootElement.TryGetProperty("Tracks", out _));
    }

    [Fact]
    public void ExistingSidecarsOmitTimelineWhenNothingWasAnnounced()
    {
        var info = new RecordingInfo(Guid.NewGuid(), "Station", DateTimeOffset.UtcNow,
            RecordingSource.Listener, WasRecast: false);
        var bytes = JsonSerializer.SerializeToUtf8Bytes(info,
            RecordingJsonContext.Default.RecordingInfo);
        using var document = JsonDocument.Parse(bytes);

        Assert.False(document.RootElement.TryGetProperty("Tracks", out _));
        Assert.False(document.RootElement.TryGetProperty("TrackTimelineTruncated", out _));
    }

    [Fact]
    public void ARecordingSidecarCanSerializeCleanedTrackObservations()
    {
        var station = Guid.NewGuid();
        var timeline = new RecordingTrackTimeline(station);

        timeline.Observe(new TrackMetadataFrame(station, 9, 5,
            "Song", "Artist", "Artist"), true, 96_000);

        var info = new RecordingInfo(station, "Station", DateTimeOffset.UtcNow,
            RecordingSource.Listener, WasRecast: true) { Tracks = timeline.Snapshot() };
        var bytes = JsonSerializer.SerializeToUtf8Bytes(info,
            RecordingJsonContext.Default.RecordingInfo);
        using var document = JsonDocument.Parse(bytes);
        var item = document.RootElement.GetProperty("Tracks")[0];

        Assert.Equal(2_000, item.GetProperty("OffsetMilliseconds").GetInt64());
        Assert.Equal("Song", item.GetProperty("Title").GetString());
        Assert.Equal("Artist", item.GetProperty("Artist").GetString());
        Assert.False(item.TryGetProperty("Album", out _));
    }

    [Fact]
    public void TruncatedTimelineFlagIsPersistedWhenEntryLimitIsReached()
    {
        var station = Guid.NewGuid();
        var timeline = new RecordingTrackTimeline(station);

        for (uint seq = 1; seq <= RecordingTrackTimeline.MaximumEntries + 1; seq++)
        {
            timeline.Observe(new TrackMetadataFrame(station, 1, seq, "Song", null), true, seq * 960L);
        }

        var info = new RecordingInfo(station, "Station", DateTimeOffset.UtcNow,
            RecordingSource.Listener, WasRecast: true)
        {
            Tracks = timeline.Snapshot(),
            TrackTimelineTruncated = timeline.IsTruncated
        };
        using var doc = JsonDocument.Parse(JsonSerializer.SerializeToUtf8Bytes(info,
            RecordingJsonContext.Default.RecordingInfo));

        Assert.True(doc.RootElement.GetProperty("TrackTimelineTruncated").GetBoolean());
    }
}
