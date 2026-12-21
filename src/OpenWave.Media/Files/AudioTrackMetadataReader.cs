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


// Ignore Spelling: Ffmetadata

using System.ComponentModel;
using System.Diagnostics;
using System.Text;
using OpenWave.Media.FFmpeg;
using OpenWave.Media.Playback;
using OpenWave.Protocol.Wire;

namespace OpenWave.Media.Files;

/// <summary>
/// Format-neutral, bounded track information from a local audio file.
/// </summary>
public sealed record AudioTrackInfo(string Title, string? Artist, string? Album);

/// <summary>
/// Untrusted embedded fields extracted from FFmpeg's ffmetadata output.
/// </summary>
public readonly record struct EmbeddedAudioTags(string? Title, string? Artist, string? Album,
    string? AlbumArtist = null);

/// <summary>
/// Reads MP3, M4A, WAV and FLAC tags with the same cross-platform FFmpeg executable
/// already needed to decode these formats. Never changes the source file.
/// </summary>
public static class AudioTrackMetadataReader
{
    private const int MaximumOutputCharacters = 16_384;
    private static readonly TimeSpan ProbeTimeout = TimeSpan.FromSeconds(4);

    public static async Task<AudioTrackInfo> ReadAsync(RecastTrack track, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(track);

        var tags = await ReadEmbeddedTagsAsync(track.Path, ct);

        return Resolve(track, tags);
    }

    /// <summary>
    /// Resolve each field independently: embedded tags, then M3U EXTINF, then filename.
    /// A single "Artist - Title" separator is treated consistently in M3U and filenames.
    /// </summary>
    public static AudioTrackInfo Resolve(RecastTrack track, EmbeddedAudioTags embedded)
    {
        ArgumentNullException.ThrowIfNull(track);

        var (playlistArtist, playlistTitle) = SplitArtistTitle(track.PlaylistTitle);
        var (filenameArtist, filenameTitle) = SplitArtistTitle(Path.GetFileNameWithoutExtension(track.Path));

        string title = Clean(embedded.Title, TrackMetadataWire.MaxTitleBytes) ??
            Clean(playlistTitle, TrackMetadataWire.MaxTitleBytes) ??
            Clean(filenameTitle, TrackMetadataWire.MaxTitleBytes) ??
            "Untitled track";
        string? artist = Clean(embedded.Artist, TrackMetadataWire.MaxArtistBytes) ??
            Clean(embedded.AlbumArtist, TrackMetadataWire.MaxArtistBytes) ??
            Clean(playlistArtist, TrackMetadataWire.MaxArtistBytes) ??
            Clean(filenameArtist, TrackMetadataWire.MaxArtistBytes);

        // A known artist prefix is redundant, even if the remaining title has dashes.
        // Do not guess at multiple separators unless the artist is already known.
        if (artist is not null)
        {
            string prefix = $"{artist} - ";

            if (title.StartsWith(prefix, StringComparison.OrdinalIgnoreCase) &&
                Clean(title[prefix.Length..], TrackMetadataWire.MaxTitleBytes) is { } remainder)
            {
                title = remainder;
            }
        }

        return new AudioTrackInfo(title, artist, Clean(embedded.Album, TrackMetadataWire.MaxAlbumBytes));
    }

    /// <summary>
    /// Album suppression affects presentation only, never signed source metadata.
    /// </summary>
    public static bool ShouldDisplayAlbum(string title, string? artist, string? album)
        => !string.IsNullOrWhiteSpace(album) &&
           !string.Equals(album.Trim(), title.Trim(), StringComparison.OrdinalIgnoreCase) &&
           !string.Equals(album.Trim(), artist?.Trim(), StringComparison.OrdinalIgnoreCase);

    private static (string? Artist, string? Title) SplitArtistTitle(string? description)
    {
        description = description?.Trim();

        if (string.IsNullOrEmpty(description))
        {
            return (null, null);
        }

        var separator = description.IndexOf(" - ", StringComparison.Ordinal);

        if (separator <= 0 || separator + 3 >= description.Length ||
            description.IndexOf(" - ", separator + 3, StringComparison.Ordinal) >= 0)
        {
            return (null, description);
        }

        string artist = description[..separator].Trim();
        string title = description[(separator + 3)..].Trim();

        return artist.Length == 0 || title.Length == 0
            ? (null, description) : (artist, title);
    }

    private static string? Clean(string? input, int limit)
    {
        string result = TrackMetadataWire.SanitizeText(input, limit);

        return result.Length == 0 ? null : result;
    }

    private static async Task<EmbeddedAudioTags> ReadEmbeddedTagsAsync(string path, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();

        try
        {
            var start = new ProcessStartInfo(FfmpegRuntime.ExecutablePath)
            {
                UseShellExecute = false,
                RedirectStandardOutput = true,
                StandardOutputEncoding = Encoding.UTF8,
                CreateNoWindow = true
            };

            foreach (var argument in new[]
            {
                "-hide_banner", "-loglevel", "quiet", "-nostdin", "-i", Path.GetFullPath(path),
                "-map_metadata", "0", "-f", "ffmetadata", "pipe:1"
            })
            {
                start.ArgumentList.Add(argument);
            }

            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);

            timeout.CancelAfter(ProbeTimeout);

            using var process = Process.Start(start);

            if (process is null)
            {
                return default;
            }

            try
            {
                var buffer = new char[MaximumOutputCharacters];
                var size = 0;

                while (size < buffer.Length)
                {
                    var received = await process.StandardOutput.ReadAsync(buffer.AsMemory(size), timeout.Token);

                    if (received == 0)
                    {
                        break;
                    }

                    size += received;
                }

                // Reject excessively large metadata rather than allocating unbounded memory.
                if (size == buffer.Length)
                {
                    return default;
                }

                await process.WaitForExitAsync(timeout.Token);

                return process.ExitCode == 0 ? ParseFfmetadata(new string(buffer, 0, size)) : default;
            }
            finally
            {
                if (!process.HasExited)
                {
                    try
                    {
                        process.Kill(entireProcessTree: true);
                    }
                    catch (InvalidOperationException)
                    {
                        // The metadata reader process may have exited before it could be stopped.
                    }
                }
            }
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested)
        {
            return default;
        }
        catch (Exception error) when (error is Win32Exception or IOException or
            InvalidOperationException or UnauthorizedAccessException or NotSupportedException)
        {
            // Missing/unsupported tags are informational and must not stop audio playback.
            return default;
        }
    }

    /// <summary>
    /// Parse only the global metadata block, never chapter or stream tags.
    /// </summary>
    public static EmbeddedAudioTags ParseFfmetadata(string output)
    {
        string? title = null;
        string? artist = null;
        string? albumArtist = null;
        string? album = null;

        foreach (var line in ReadLogicalLines(output))
        {
            if (line.StartsWith('['))
            {
                break;
            }

            var separator = FindTagSeparator(line);

            if (separator < 0)
            {
                continue;
            }

            string key = line[..separator];
            string value = Unescape(line[(separator + 1)..]).Trim();

            if (value.Length == 0)
            {
                continue;
            }

            if (key.Equals("title", StringComparison.OrdinalIgnoreCase))
            {
                title ??= value;
            }
            else if (key.Equals("artist", StringComparison.OrdinalIgnoreCase))
            {
                artist ??= value;
            }
            else if (key.Equals("album", StringComparison.OrdinalIgnoreCase))
            {
                album ??= value;
            }
            else if (key.Equals("album_artist", StringComparison.OrdinalIgnoreCase))
            {
                albumArtist ??= value;
            }
        }

        return new EmbeddedAudioTags(title, artist, album, albumArtist);
    }

    // FFmpeg escapes embedded newlines as a trailing backslash plus a physical newline.
    private static IEnumerable<string> ReadLogicalLines(string output)
    {
        var pending = new StringBuilder();

        foreach (var raw in output.Split('\n'))
        {
            string line = raw.TrimEnd('\r');
            var trailingSlashes = 0;

            for (var index = line.Length - 1; index >= 0 && line[index] == '\\'; index--)
            {
                trailingSlashes++;
            }

            if (trailingSlashes % 2 != 0)
            {
                pending.Append(line.AsSpan(0, line.Length - 1));
                pending.Append(' ');
                continue;
            }

            pending.Append(line);

            yield return pending.ToString();
            pending.Clear();
        }
    }

    private static int FindTagSeparator(string line)
    {
        if (line.Length == 0 || line[0] is ';' or '#')
        {
            return -1;
        }

        var escaped = false;

        for (var index = 0; index < line.Length; index++)
        {
            if (!escaped && line[index] == '=')
            {
                return index;
            }

            if (!escaped && line[index] == '\\')
            {
                escaped = true;
            }
            else
            {
                escaped = false;
            }
        }

        return -1;
    }

    private static string Unescape(string value)
    {
        var result = new StringBuilder(value.Length);
        var index = 0;

        while (index < value.Length)
        {
            if (value[index] == '\\' && index + 1 < value.Length)
            {
                index++;
            }

            result.Append(value[index]);
            index++;
        }

        return result.ToString();
    }
}
