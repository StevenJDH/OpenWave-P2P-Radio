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
using OpenWave.Media.Playback;

namespace OpenWave.Tests.Media;

public sealed class RecastPlaylistTests
{
    [Fact]
    public void FolderLoadsMp3FilesInStableOrder()
    {
        var folder = NewTestFolder();

        try
        {
            CreateFile(folder, "B.mp3");
            CreateFile(folder, "a.MP3");
            CreateFile(folder, "not-a-track.txt");

            var playlist = RecastPlaylist.Load(folder, RecastSourceKind.Folder);

            Assert.Equal(2, playlist.Count);
            Assert.Equal(new[] { "a.MP3", "B.mp3" }, playlist.Tracks.Select(Path.GetFileName));
        }
        finally
        {
            Directory.Delete(folder, recursive: true);
        }
    }

    [Fact]
    public void FolderAcceptsMixedFormatsAndIgnoresUnsupportedFiles()
    {
        var folder = NewTestFolder();

        try
        {
            CreateFile(folder, "B.FLAC");
            CreateFile(folder, "a.m4a");
            CreateFile(folder, "c.wav");
            CreateFile(folder, "d.mp3");
            CreateFile(folder, "ignore.txt");

            var playlist = RecastPlaylist.Load(folder, RecastSourceKind.Folder);

            Assert.Equal(new[] { "a.m4a", "B.FLAC", "c.wav", "d.mp3" },
                playlist.Tracks.Select(Path.GetFileName));
        }
        finally
        {
            Directory.Delete(folder, recursive: true);
        }
    }

    [Fact]
    public void M3uLoadsRelativeTracksAndSkipsMetadata()
    {
        var folder = NewTestFolder();

        try
        {
            var first = CreateFile(folder, "one.mp3");
            var second = CreateFile(folder, "two.mp3");
            var m3u = Path.Combine(folder, "station.m3u8");

            File.WriteAllLines(m3u, ["#EXTM3U", "#EXTINF:10,One", "one.mp3", "", "two.mp3"]);

            var playlist = RecastPlaylist.Load(m3u, RecastSourceKind.M3uPlaylist);

            Assert.Equal(new[] { first, second }, playlist.Tracks);
            Assert.Equal("One", playlist.Entries[0].PlaylistTitle);
            Assert.Null(playlist.Entries[1].PlaylistTitle);
        }
        finally
        {
            Directory.Delete(folder, recursive: true);
        }
    }

    [Fact]
    public void PlaylistAcceptsMixedFormats()
    {
        var folder = NewTestFolder();

        try
        {
            var aac = CreateFile(folder, "first.m4a");
            var wave = CreateFile(folder, "second.wav");
            var flac = CreateFile(folder, "third.flac");
            var m3u = Path.Combine(folder, "station.m3u");

            File.WriteAllLines(m3u, ["first.m4a", "second.wav", "third.flac"]);
            Assert.Equal(new[] { aac, wave, flac },
                RecastPlaylist.Load(m3u, RecastSourceKind.M3uPlaylist).Tracks);
        }
        finally
        {
            Directory.Delete(folder, recursive: true);
        }
    }

    [Fact]
    public void M3uExtendedDescriptionsFollowOccurrencesEvenForTheSameFile()
    {
        var folder = NewTestFolder();

        try
        {
            var file = CreateFile(folder, "repeat.flac");
            var playlistPath = Path.Combine(folder, "station.m3u8");

            File.WriteAllLines(playlistPath,
                ["#EXTM3U", "#EXTINF:60,First - Introduction", "repeat.flac",
                    "#EXTINF:-1,Second - Finale", "repeat.flac", "repeat.flac"]);

            var playlist = RecastPlaylist.Load(playlistPath, RecastSourceKind.M3uPlaylist);

            Assert.Equal(new[] { file, file, file }, playlist.Tracks);
            Assert.Equal("First - Introduction", playlist.Entries[0].PlaylistTitle);
            Assert.Equal("Second - Finale", playlist.Entries[1].PlaylistTitle);
            Assert.Null(playlist.Entries[2].PlaylistTitle);
        }
        finally
        {
            Directory.Delete(folder, recursive: true);
        }
    }

    [Fact]
    public void ShufflingPreservesTracksAndDoesNotMutateTheSource()
    {
        var folder = NewTestFolder();

        try
        {
            for (var index = 0; index < 6; index++)
            {
                CreateFile(folder, $"{index}.mp3");
            }

            var playlist = RecastPlaylist.Load(folder, RecastSourceKind.Folder);
            var original = playlist.CreatePass(shuffle: false).ToArray();
            var shuffled = playlist.CreatePass(shuffle: true, new Random(42));

            Assert.Equal(original.OrderBy(x => x), shuffled.OrderBy(x => x));
            Assert.Equal(original, playlist.CreatePass(shuffle: false));
        }
        finally
        {
            Directory.Delete(folder, recursive: true);
        }
    }

    [Fact]
    public void MissingM3uTrackIsRejectedBeforeOfflinePlaybackStarts()
    {
        var folder = NewTestFolder();

        try
        {
            var m3u = Path.Combine(folder, "missing.m3u");

            File.WriteAllText(m3u, "missing.mp3\n");
            Assert.Throws<FileNotFoundException>(() =>
                RecastPlaylist.Load(m3u, RecastSourceKind.M3uPlaylist));
        }
        finally
        {
            Directory.Delete(folder, recursive: true);
        }
    }

    [Theory]
    [InlineData("track.m4a")]
    [InlineData("track.wav")]
    [InlineData("track.flac")]
    public void SingleAudioFileSupportsNewFormats(string name)
    {
        var folder = NewTestFolder();

        try
        {
            var path = CreateFile(folder, name);

            Assert.Equal(path, Assert.Single(RecastPlaylist.Load(path,
                RecastSourceKind.SingleAudioFile).Tracks));
        }
        finally
        {
            Directory.Delete(folder, recursive: true);
        }
    }

    [Fact]
    public void EmptyFolderCannotStartOfflinePlayback()
    {
        var folder = NewTestFolder();

        try
        {
            Assert.Throws<InvalidDataException>(() =>
                RecastPlaylist.Load(folder, RecastSourceKind.Folder));
        }
        finally
        {
            Directory.Delete(folder, recursive: true);
        }
    }

    private static string NewTestFolder()
    {
        var folder = Path.Combine(Path.GetTempPath(), "OpenWave-tests", Guid.NewGuid().ToString("N"));

        Directory.CreateDirectory(folder);

        return folder;
    }

    private static string CreateFile(string folder, string name)
    {
        var path = Path.Combine(folder, name);

        File.WriteAllBytes(path, [0]);

        return path;
    }
}
