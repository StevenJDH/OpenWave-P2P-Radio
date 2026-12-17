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

namespace OpenWave.Recording;

/// <summary>
/// One named encoding quality, with FFmpeg arguments specific to its format.
/// </summary>
public sealed record AudioRecordingQuality(string DisplayName, IReadOnlyList<string> EncodingArguments);

/// <summary>
/// Codec, muxer, and quality options for a format-independent FFmpeg pipeline.
/// </summary>
public interface IAudioRecordingFormat
{
    string Extension { get; }
    string DisplayName { get; }
    string Muxer { get; }
    IReadOnlyList<string> EncodingArguments { get; }
    IReadOnlyList<AudioRecordingQuality> Qualities { get; }
    int DefaultQualityIndex { get; }
    bool RequiresCompatibilityRemux { get; }
}

internal sealed record AudioRecordingFormat(string Extension, string DisplayName, string Muxer,
    IReadOnlyList<string> EncodingArguments, IReadOnlyList<AudioRecordingQuality> Qualities,
    int DefaultQualityIndex, bool RequiresCompatibilityRemux = false) : IAudioRecordingFormat;

/// <summary>
/// One registry for recording encoders and per-format quality choices.
/// </summary>
public static class AudioRecordingFormats
{
    public static IReadOnlyList<IAudioRecordingFormat> RecordingFormats { get; } =
        Array.AsReadOnly<IAudioRecordingFormat>(
        [
            new AudioRecordingFormat(".mp3", "MP3", "mp3", ["-c:a", "libmp3lame"],
            [
                new AudioRecordingQuality("96 kbps · smaller", ["-b:a", "96k"]),
                new AudioRecordingQuality("128 kbps · standard", ["-b:a", "128k"]),
                new AudioRecordingQuality("160 kbps", ["-b:a", "160k"]),
                new AudioRecordingQuality("192 kbps · high", ["-b:a", "192k"]),
                new AudioRecordingQuality("256 kbps", ["-b:a", "256k"]),
                new AudioRecordingQuality("320 kbps · maximum", ["-b:a", "320k"])
            ], DefaultQualityIndex: 1),
            new AudioRecordingFormat(".m4a", "M4A / AAC", "ipod",
                ["-c:a", "aac", "-movflags", "+empty_moov+default_base_moof",
                    "-frag_duration", "1000000"],
            [
                new AudioRecordingQuality("64 kbps · smaller", ["-b:a", "64k"]),
                new AudioRecordingQuality("96 kbps", ["-b:a", "96k"]),
                new AudioRecordingQuality("128 kbps · standard", ["-b:a", "128k"]),
                new AudioRecordingQuality("160 kbps", ["-b:a", "160k"]),
                new AudioRecordingQuality("192 kbps · high", ["-b:a", "192k"])
            ], DefaultQualityIndex: 2, RequiresCompatibilityRemux: true),
            new AudioRecordingFormat(".wav", "WAV / PCM", "wav", ["-rf64", "auto"],
            [
                new AudioRecordingQuality("16-bit PCM · original precision", ["-c:a", "pcm_s16le"]),
                new AudioRecordingQuality("24-bit PCM · larger file", ["-c:a", "pcm_s24le"])
            ], DefaultQualityIndex: 0),
            new AudioRecordingFormat(".flac", "FLAC", "flac", ["-c:a", "flac"],
            [
                new AudioRecordingQuality("Level 0 · fastest", ["-compression_level", "0"]),
                new AudioRecordingQuality("Level 5 · balanced", ["-compression_level", "5"]),
                new AudioRecordingQuality("Level 8 · smallest", ["-compression_level", "8"])
            ], DefaultQualityIndex: 1)
        ]);

    public static int NormalizeRecordingIndex(int index)
        => index >= 0 && index < RecordingFormats.Count ? index : 0;

    public static IAudioRecordingFormat GetRecordingFormat(int index)
        => RecordingFormats[NormalizeRecordingIndex(index)];

    public static IAudioRecordingFormat? GetRecordingFormat(string path)
        => RecordingFormats.FirstOrDefault(format => string.Equals(format.Extension,
            Path.GetExtension(path), StringComparison.OrdinalIgnoreCase));

    public static int NormalizeQualityIndex(IAudioRecordingFormat format, int index)
        => index >= 0 && index < format.Qualities.Count ? index : format.DefaultQualityIndex;

    public static AudioRecordingQuality GetRecordingQuality(IAudioRecordingFormat format, int index)
        => format.Qualities[NormalizeQualityIndex(format, index)];
}
