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

namespace OpenWave.Media.Playback;

/// <summary>
/// Supported local audio sources for a signed, non-live radio rebroadcast.
/// </summary>
public enum RecastSourceKind
{
    SingleAudioFile, Folder, M3uPlaylist
}

/// <summary>
/// A local file occurrence and its optional explicit M3U display title.
/// </summary>
public sealed record RecastTrack(string Path, string? PlaylistTitle = null);

/// <summary>
/// Resolves local source entries. A folder retains its path for live reconciliation.
/// Single files and M3U occurrences retain their original order and identity.
/// </summary>
public sealed class RecastPlaylist
{
    internal const int MaximumTracks = 10_000;
    private readonly string[] _tracks;
    private readonly RecastTrack[] _entries;

    private RecastPlaylist(RecastTrack[] entries, string? folderPath)
    {
        FolderPath = folderPath;
        _entries = entries;
        _tracks = entries.Select(entry => entry.Path).ToArray();
    }

    internal string? FolderPath { get; }
    public int Count => _entries.Length;
    public IReadOnlyList<string> Tracks => Array.AsReadOnly(_tracks);
    public IReadOnlyList<RecastTrack> Entries => Array.AsReadOnly(_entries);

    public static RecastPlaylist Load(string? source, RecastSourceKind kind)
        => LoadCore(source, kind, broadcasting: false);

    public static RecastPlaylist LoadForBroadcast(string? source, RecastSourceKind kind)
        => LoadCore(source, kind, broadcasting: true);

    private static RecastPlaylist LoadCore(string? source, RecastSourceKind kind, bool broadcasting)
    {
        if (string.IsNullOrWhiteSpace(source))
        {
            throw new ArgumentException("Select a file, folder, or playlist first.", nameof(source));
        }

        string path = Path.GetFullPath(source);
        var tracks = kind switch
        {
            RecastSourceKind.SingleAudioFile => new[] { new RecastTrack(path) },
            RecastSourceKind.Folder => FromFolder(path),
            RecastSourceKind.M3uPlaylist => FromM3u(path),
            _ => throw new ArgumentOutOfRangeException(nameof(kind))
        };

        if (tracks.Length == 0 && !(broadcasting && kind == RecastSourceKind.Folder))
        {
            throw new InvalidDataException("No supported audio files were found in the selected source.");
        }

        if (tracks.Length > MaximumTracks)
        {
            throw new InvalidDataException($"A playlist cannot exceed {MaximumTracks} tracks.");
        }

        foreach (var track in tracks)
        {
            ValidateTrack(track.Path, requireExists: kind != RecastSourceKind.Folder &&
                !(broadcasting && kind == RecastSourceKind.M3uPlaylist));
        }

        return new RecastPlaylist(tracks, kind == RecastSourceKind.Folder ? Path.TrimEndingDirectorySeparator(path) : null);
    }

    public IReadOnlyList<string> CreatePass(bool shuffle, Random? random = null)
    {
        var tracks = (string[])_tracks.Clone();

        if (!shuffle)
        {
            return tracks;
        }

        random ??= Random.Shared;

        for (var i = tracks.Length - 1; i > 0; i--)
        {
            var other = random.Next(i + 1);

            (tracks[i], tracks[other]) = (tracks[other], tracks[i]);
        }

        return tracks;
    }

    private static RecastTrack[] FromFolder(string path)
    {
        if (!Directory.Exists(path))
        {
            throw new DirectoryNotFoundException($"Audio folder not found: {path}");
        }

        return FolderTrack.Scan(path).Select(file => file.Track).ToArray();
    }

    private static RecastTrack[] FromM3u(string path)
    {
        if (!File.Exists(path))
        {
            throw new FileNotFoundException("Playlist not found.", path);
        }

        if (!IsPlaylist(path))
        {
            throw new InvalidDataException("Choose an .m3u or .m3u8 playlist.");
        }

        string parent = Path.GetDirectoryName(path)!;

        return ReadM3uEntries(path, parent).Take(MaximumTracks + 1).ToArray();
    }

    private static IEnumerable<RecastTrack> ReadM3uEntries(string path, string parent)
    {
        string? explicitTitle = null;

        foreach (var raw in File.ReadLines(path))
        {
            string line = raw.Trim().Trim('\uFEFF');

            if (line.Length == 0)
            {
                continue;
            }

            if (line.StartsWith("#EXTINF:", StringComparison.OrdinalIgnoreCase))
            {
                var comma = line.IndexOf(',');

                explicitTitle = comma < 0 ? null : line[(comma + 1)..].Trim();

                if (explicitTitle?.Length > 512)
                {
                    explicitTitle = explicitTitle[..512];
                }

                continue;
            }

            if (line.StartsWith('#'))
            {
                continue;
            }

            yield return new RecastTrack(ResolveEntry(parent, line), explicitTitle);
            explicitTitle = null; // Never carry an annotation into the following file.
        }
    }

    private static string ResolveEntry(string parent, string entry)
    {
        if (Uri.TryCreate(entry, UriKind.Absolute, out var uri) &&
            (uri.Scheme is "http" or "https"))
        {
            throw new NotSupportedException("Remote stream entries are not supported. Use local audio files.");
        }

        return Path.GetFullPath(Path.IsPathFullyQualified(entry)
            ? entry : Path.Combine(parent, entry));
    }

    private static bool IsPlaylist(string file)
        => string.Equals(Path.GetExtension(file), ".m3u", StringComparison.OrdinalIgnoreCase) ||
           string.Equals(Path.GetExtension(file), ".m3u8", StringComparison.OrdinalIgnoreCase);

    private static void ValidateTrack(string path, bool requireExists)
    {
        if (!AudioInputFormats.IsSupportedInput(path))
        {
            throw new InvalidDataException($"Unsupported audio file: {path}");
        }

        if (requireExists && !File.Exists(path))
        {
            throw new FileNotFoundException("Playlist audio file is missing.", path);
        }
    }
}
