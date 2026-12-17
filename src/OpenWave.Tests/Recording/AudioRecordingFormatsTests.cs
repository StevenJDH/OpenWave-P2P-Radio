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
using OpenWave.Recording;
using Xunit;

namespace OpenWave.Tests.Recording;

public sealed class AudioRecordingFormatsTests
{
    [Theory]
    [InlineData(0, ".mp3", "mp3", "libmp3lame")]
    [InlineData(1, ".m4a", "ipod", "aac")]
    [InlineData(2, ".wav", "wav", "pcm_s16le")]
    [InlineData(3, ".flac", "flac", "flac")]
    public void RecordingFormatHasMatchingCodecAndContainer(int index, string extension,
        string muxer, string encoder)
    {
        var format = AudioRecordingFormats.GetRecordingFormat(index);

        Assert.Equal(extension, format.Extension);
        Assert.Equal(muxer, format.Muxer);
        Assert.Contains(encoder, AudioRecorder.CreateRecordingStartInfo($"recording{extension}",
            format).ArgumentList);
        Assert.Same(format, AudioRecordingFormats.GetRecordingFormat($"recording{extension}"));
        Assert.True(AudioInputFormats.IsSupportedInput($"file{extension.ToUpperInvariant()}"));
    }

    [Fact]
    public void UnknownFormatsAreRejectedAndBadSavedIndexesDefaultToMp3()
    {
        Assert.Null(AudioRecordingFormats.GetRecordingFormat("recording.aiff"));
        Assert.False(AudioInputFormats.IsSupportedInput("file.opus"));
        Assert.Equal(0, AudioRecordingFormats.NormalizeRecordingIndex(-1));
        Assert.Equal(0, AudioRecordingFormats.NormalizeRecordingIndex(100));
        Assert.Equal(".mp3", AudioRecordingFormats.GetRecordingFormat(100).Extension);
        Assert.Equal(4, AudioInputFormats.InputPatterns.Count);
        Assert.Equal(4, AudioRecordingFormats.RecordingFormats.DistinctBy(format => format.Extension).Count());
    }

    [Fact]
    public void M4aUsesCrashRecoverableFragmentsAndRemuxesWithoutReencoding()
    {
        var format = AudioRecordingFormats.GetRecordingFormat(1);

        Assert.True(format.RequiresCompatibilityRemux);

        var recording = AudioRecorder.CreateRecordingStartInfo("partial.m4a", format);
        var arguments = recording.ArgumentList.ToArray();

        Assert.Contains("+empty_moov+default_base_moof", arguments);
        Assert.Contains("-frag_duration", arguments);
        Assert.Contains("1000000", arguments);
        Assert.Equal("ipod", arguments[^2]);

        var remux = AudioRecorder.CreateCompatibilityRemuxStartInfo("partial.m4a", "final.m4a");
        var copy = remux.ArgumentList.ToArray();

        Assert.Contains("copy", copy);
        Assert.Contains("+faststart", copy);
        Assert.DoesNotContain("aac", copy);
        Assert.Equal("ipod", copy[^2]);
    }

    [Theory]
    [InlineData(0, "mp3")]
    [InlineData(2, "wav")]
    [InlineData(3, "flac")]
    public void OtherFormatsHaveExplicitMuxersAndNoCompatibilityRemux(int index, string muxer)
    {
        var format = AudioRecordingFormats.GetRecordingFormat(index);

        Assert.False(format.RequiresCompatibilityRemux);

        var arguments = AudioRecorder.CreateRecordingStartInfo($"partial{format.Extension}", format)
            .ArgumentList.ToArray();

        Assert.Equal(muxer, arguments[^2]);
        Assert.DoesNotContain("+empty_moov+default_base_moof", arguments);

        if (index == 2)
        {
            Assert.Contains("auto", arguments);
        }
    }

    [Theory]
    [InlineData(0, 0, "96k")]
    [InlineData(0, 1, "128k")]
    [InlineData(0, 5, "320k")]
    [InlineData(1, 0, "64k")]
    [InlineData(1, 2, "128k")]
    [InlineData(1, 4, "192k")]
    [InlineData(2, 0, "pcm_s16le")]
    [InlineData(2, 1, "pcm_s24le")]
    [InlineData(3, 0, "0")]
    [InlineData(3, 1, "5")]
    [InlineData(3, 2, "8")]
    public void EachQualityOptionProducesItsExpectedEncoderArguments(int formatIndex,
        int qualityIndex, string expected)
    {
        var format = AudioRecordingFormats.GetRecordingFormat(formatIndex);
        var arguments = AudioRecorder.CreateRecordingStartInfo($"recording{format.Extension}",
            format, qualityIndex).ArgumentList;

        Assert.Contains(expected, arguments);
    }

    [Theory]
    [InlineData(0, 1)]
    [InlineData(1, 2)]
    [InlineData(2, 0)]
    [InlineData(3, 1)]
    public void InvalidQualitySelectionsFallBackToPerFormatDefaults(int formatIndex, int expected)
    {
        var format = AudioRecordingFormats.GetRecordingFormat(formatIndex);

        Assert.Equal(expected, AudioRecordingFormats.NormalizeQualityIndex(format, -1));
        Assert.Equal(expected, AudioRecordingFormats.NormalizeQualityIndex(format, 200));
        Assert.Same(format.Qualities[expected], AudioRecordingFormats.GetRecordingQuality(format, -1));
        Assert.All(format.Qualities, quality => Assert.NotEmpty(quality.DisplayName));
    }
}
