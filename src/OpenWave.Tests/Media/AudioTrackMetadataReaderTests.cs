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
using OpenWave.Media.Files;
using OpenWave.Media.Playback;

namespace OpenWave.Tests.Media;

public sealed class AudioTrackMetadataReaderTests
{
    [Fact]
    public void EmbeddedTitleWinsOverM3uButOtherEmbeddedTagsRemain()
    {
        var resolved = AudioTrackMetadataReader.Resolve(new RecastTrack("/music/file.flac", "Custom Title"),
            new EmbeddedAudioTags("Embedded Title", "Tagged Artist", "Tagged Album"));

        Assert.Equal("Embedded Title", resolved.Title);
        Assert.Equal("Tagged Artist", resolved.Artist);
        Assert.Equal("Tagged Album", resolved.Album);
    }

    [Fact]
    public void EmbeddedArtistAndTitleWinOverConventionalM3uLabel()
    {
        var resolved = AudioTrackMetadataReader.Resolve(new RecastTrack("song.mp3", "DJ One - Playlist Title"),
            new EmbeddedAudioTags("Tagged Title", "Tagged Artist", "Tagged Album"));

        Assert.Equal("Tagged Title", resolved.Title);
        Assert.Equal("Tagged Artist", resolved.Artist);
        Assert.Equal("Tagged Album", resolved.Album);
    }

    [Fact]
    public void NoTagsUsesFileNameWithoutExposingDirectoriesOrExtensions()
    {
        string path = Path.Combine("private", "tracks", "Quiet Night.m4a");
        var resolved = AudioTrackMetadataReader.Resolve(new RecastTrack(path), default);

        Assert.Equal("Quiet Night", resolved.Title);
        Assert.Null(resolved.Artist);
        Assert.Null(resolved.Album);
    }

    [Fact]
    public void UnusableLabelsFallBackToEmbeddedTagsAndThenFilename()
    {
        var track = new RecastTrack("fallback.wav", "\r\n");

        Assert.Equal("From Tag", AudioTrackMetadataReader.Resolve(track,
            new EmbeddedAudioTags("From Tag", null, null)).Title);
        Assert.Equal("fallback", AudioTrackMetadataReader.Resolve(track, default).Title);
    }

    [Fact]
    public void AlbumArtistIsUsedOnlyWhenTrackArtistIsMissing()
    {
        var track = new RecastTrack("Example - Recording.flac", "Playlist Artist - Playlist Title");
        var onlyAlbumArtist = AudioTrackMetadataReader.Resolve(track,
            new EmbeddedAudioTags(null, null, "Album", "Album Artist"));

        Assert.Equal("Playlist Title", onlyAlbumArtist.Title);
        Assert.Equal("Album Artist", onlyAlbumArtist.Artist);
        Assert.Equal("Album", onlyAlbumArtist.Album);

        var both = AudioTrackMetadataReader.Resolve(track,
            new EmbeddedAudioTags(null, "Track Artist", "Album", "Album Artist"));

        Assert.Equal("Track Artist", both.Artist);
    }

    [Fact]
    public void M3uLabelsOverrideOnlyMissingEmbeddedFields()
    {
        var track = new RecastTrack("File Artist - File Title.mp3", "Playlist Artist - Playlist Title");
        var titleOnly = AudioTrackMetadataReader.Resolve(track,
            new EmbeddedAudioTags("Tag Title", null, "Album"));

        Assert.Equal("Tag Title", titleOnly.Title);
        Assert.Equal("Playlist Artist", titleOnly.Artist);

        var artistOnly = AudioTrackMetadataReader.Resolve(track,
            new EmbeddedAudioTags(null, "Tag Artist", null));

        Assert.Equal("Playlist Title", artistOnly.Title);
        Assert.Equal("Tag Artist", artistOnly.Artist);
    }

    [Theory]
    [InlineData("Love - Hate.mp3", "Love", "Hate")]
    [InlineData("AC-DC - Thunderstruck.mp3", "AC-DC", "Thunderstruck")]
    [InlineData("One More Time.mp3", null, "One More Time")]
    [InlineData("Part One - Part Two - Finale.mp3", null, "Part One - Part Two - Finale")]
    public void FilenameParsingMatchesSingleDelimiterM3uRules(string filename, string? artist, string title)
    {
        var resolved = AudioTrackMetadataReader.Resolve(new RecastTrack(filename), default);

        Assert.Equal(title, resolved.Title);
        Assert.Equal(artist, resolved.Artist);
    }

    [Fact]
    public void M3uOverridesFilenameEvenWhenFilenameHasAnArtist()
    {
        var resolved = AudioTrackMetadataReader.Resolve(
            new RecastTrack("Filename Artist - Filename Title.mp3", "M3u Artist - M3u Title"), default);

        Assert.Equal("M3u Artist", resolved.Artist);
        Assert.Equal("M3u Title", resolved.Title);
    }

    [Fact]
    public void M3uMultiDashDescriptionIsNotSplitWithoutMatchingKnownArtist()
    {
        var ambiguous = new RecastTrack("song.mp3", "Part One - Part Two - Finale");
        var unresolved = AudioTrackMetadataReader.Resolve(ambiguous, default);

        Assert.Equal("Part One - Part Two - Finale", unresolved.Title);
        Assert.Null(unresolved.Artist);

        var knownArtist = AudioTrackMetadataReader.Resolve(ambiguous,
            new EmbeddedAudioTags(null, "Part One", null));

        Assert.Equal("Part Two - Finale", knownArtist.Title);
        Assert.Equal("Part One", knownArtist.Artist);
    }

    [Fact]
    public void KnownArtistPrefixIsRemovedWithoutTruncatingMultiDashTitle()
    {
        var info = AudioTrackMetadataReader.Resolve(new RecastTrack("filename.mp3"),
            new EmbeddedAudioTags("DAFT PUNK - One More Time - Remix", "Daft Punk", "Discovery"));

        Assert.Equal("One More Time - Remix", info.Title);
        Assert.Equal("Daft Punk", info.Artist);
        Assert.Equal("Discovery", info.Album);

        // Do not strip other artist names or plain hyphens.
        var different = AudioTrackMetadataReader.Resolve(new RecastTrack("filename.mp3"),
            new EmbeddedAudioTags("The Weeknd - Starboy", "Daft Punk", null));

        Assert.Equal("The Weeknd - Starboy", different.Title);
    }

    [Fact]
    public void RedundantAlbumIsHiddenOnlyByPresentationPolicy()
    {
        var info = AudioTrackMetadataReader.Resolve(new RecastTrack("File.mp3"),
            new EmbeddedAudioTags("Discovery", "Daft Punk", " discovery "));

        Assert.Equal("discovery", info.Album); // Original resolved metadata is preserved.
        Assert.False(AudioTrackMetadataReader.ShouldDisplayAlbum(info.Title, info.Artist, info.Album));
        Assert.False(AudioTrackMetadataReader.ShouldDisplayAlbum("Song", "Daft Punk", "daft punk"));
        Assert.True(AudioTrackMetadataReader.ShouldDisplayAlbum("Song", "Daft Punk", "Discovery"));
        Assert.False(AudioTrackMetadataReader.ShouldDisplayAlbum("Song", "Daft Punk", null));
    }

    [Fact]
    public void AlbumArtistTagsAreParsedFromFfmetadata()
    {
        string raw = ";FFMETADATA1\ntitle=Song\nalbum_artist=Album Artist\nartist=Track Artist\n";
        var tags = AudioTrackMetadataReader.ParseFfmetadata(raw);

        Assert.Equal("Track Artist", tags.Artist);
        Assert.Equal("Album Artist", tags.AlbumArtist);
        Assert.Equal("Album Artist", AudioTrackMetadataReader.ParseFfmetadata(
            ";FFMETADATA1\nALBUM_ARTIST=Album Artist\n").AlbumArtist);
    }

    [Fact]
    public void AlbumArtistUsesOnlyStandardFfmpegKey()
    {
        var aliasesOnly = AudioTrackMetadataReader.ParseFfmetadata(
            ";FFMETADATA1\nalbumartist=Alias\nalbum artist=Other Alias\n");

        Assert.Null(aliasesOnly.AlbumArtist);

        var withStandardKey = AudioTrackMetadataReader.ParseFfmetadata(
            ";FFMETADATA1\nalbumartist=Alias\nalbum artist=Other Alias\nalbum_artist=Standard\n");

        Assert.Equal("Standard", withStandardKey.AlbumArtist);
    }

    [Fact]
    public void FfmetadataParserHonorsUtf8KeysAndEscapedValues()
    {
        string raw = ";FFMETADATA1\ntitle=An\\=Evening\\; Live\nartist=Zoë\nalbum=Great\\\\Escape\n[CHAPTER]\ntitle=Not the song\n";
        var tags = AudioTrackMetadataReader.ParseFfmetadata(raw);

        Assert.Equal("An=Evening; Live", tags.Title);
        Assert.Equal("Zoë", tags.Artist);
        Assert.Equal("Great\\Escape", tags.Album);
    }

    [Fact]
    public void FfmetadataEscapedNewlineDoesNotTruncateTheTitle()
    {
        string raw = ";FFMETADATA1\n" + "title=First" + '\\' + '\n' + "Second\n";

        Assert.Equal("First Second", AudioTrackMetadataReader.ParseFfmetadata(raw).Title);
    }

    [Fact]
    public void UnsafeControlCharactersAndLongTagsAreSanitized()
    {
        var resolved = AudioTrackMetadataReader.Resolve(new RecastTrack("song.mp3", "Playlist\nLabel"),
            new EmbeddedAudioTags("Embedded", new string('a', 500), "Album\rName"));

        Assert.Equal("Embedded", resolved.Title);
        Assert.True(resolved.Artist!.Length <= 120);
        Assert.Equal("AlbumName", resolved.Album);
    }
}
