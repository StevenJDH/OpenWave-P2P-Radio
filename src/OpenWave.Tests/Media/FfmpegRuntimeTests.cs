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

using OpenWave.Media.FFmpeg;
using OpenWave.Recording;
using Xunit;

namespace OpenWave.Tests.Media;

public sealed class FfmpegRuntimeTests : IDisposable
{
    private readonly DirectoryInfo _applicationDirectory = Directory.CreateTempSubdirectory("openwave ffmpeg ");

    [Theory]
    [InlineData(nameof(FfmpegPlatform.Windows))]
    [InlineData(nameof(FfmpegPlatform.Linux))]
    [InlineData(nameof(FfmpegPlatform.MacOS))]
    public void MissingBundleUsesDevelopmentHostExecutable(string platformName)
    {
        Assert.Equal("ffmpeg", FfmpegRuntime.ResolveExecutablePath(_applicationDirectory.FullName, Enum.Parse<FfmpegPlatform>(platformName)));
    }

    [Theory]
    [InlineData(nameof(FfmpegPlatform.Windows), "openwave-ffmpeg.exe")]
    [InlineData(nameof(FfmpegPlatform.Linux), "openwave-ffmpeg")]
    [InlineData(nameof(FfmpegPlatform.MacOS), "openwave-ffmpeg")]
    public void BundleUsesApplicationRelativeExecutable(string platformName, string executableName)
    {
        var bundle = Directory.CreateDirectory(Path.Combine(_applicationDirectory.FullName, "FFmpeg"));
        var executable = Path.Combine(bundle.FullName, executableName);

        File.WriteAllText(executable, "test fixture, not an executable");

        Assert.Equal(executable, FfmpegRuntime.ResolveExecutablePath(_applicationDirectory.FullName, Enum.Parse<FfmpegPlatform>(platformName)));
    }

    [Theory]
    [InlineData(nameof(FfmpegPlatform.Windows), "openwave-ffmpeg.exe")]
    [InlineData(nameof(FfmpegPlatform.Linux), "openwave-ffmpeg")]
    [InlineData(nameof(FfmpegPlatform.MacOS), "openwave-ffmpeg")]
    public void IncompleteBundleDoesNotFallBackToAnotherExecutable(string platformName, string executableName)
    {
        var bundle = Directory.CreateDirectory(Path.Combine(_applicationDirectory.FullName, "FFmpeg"));
        var executable = Path.Combine(bundle.FullName, executableName);

        // An ordinary FFmpeg executable is not the application-local runtime.
        var ordinaryExecutableName = platformName == nameof(FfmpegPlatform.Windows) ? "ffmpeg.exe" : "ffmpeg";

        File.WriteAllText(Path.Combine(bundle.FullName, ordinaryExecutableName), "test fixture, not an executable");
        Assert.False(File.Exists(executable));
        Assert.Equal(executable, FfmpegRuntime.ResolveExecutablePath(_applicationDirectory.FullName, Enum.Parse<FfmpegPlatform>(platformName)));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void MacAppBundleUsesHelperWithoutPathFallback(bool helperExists)
    {
        var contents = Path.Combine(_applicationDirectory.FullName, "OpenWave P2P Radio.app", "Contents");
        var appDirectory = Directory.CreateDirectory(Path.Combine(contents, "MacOS"));
        var helper = Path.Combine(contents, "Helpers", "openwave-ffmpeg");

        if (helperExists)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(helper)!);
            File.WriteAllText(helper, "test fixture, not an executable");
        }

        Assert.Equal(helper, FfmpegRuntime.ResolveExecutablePath(appDirectory.FullName, FfmpegPlatform.MacOS));
    }

    [Theory]
    [InlineData(nameof(FfmpegPlatform.Windows), "openwave-ffmpeg.exe")]
    [InlineData(nameof(FfmpegPlatform.Linux), "openwave-ffmpeg")]
    public void NonMacPlatformsIgnoreMacBundleLayout(string platformName, string executableName)
    {
        var directory = Directory.CreateDirectory(Path.Combine(_applicationDirectory.FullName, "Example.app", "Contents", "MacOS"));
        var bundle = Directory.CreateDirectory(Path.Combine(directory.FullName, "FFmpeg"));

        Assert.Equal(Path.Combine(bundle.FullName, executableName),
            FfmpegRuntime.ResolveExecutablePath(directory.FullName, Enum.Parse<FfmpegPlatform>(platformName)));
    }

    [Fact]
    public void MacCommandLineBundleUsesApplicationRelativeExecutable()
    {
        var directory = Directory.CreateDirectory(Path.Combine(_applicationDirectory.FullName, "MacOS"));
        var bundle = Directory.CreateDirectory(Path.Combine(directory.FullName, "FFmpeg"));

        Assert.Equal(Path.Combine(bundle.FullName, "openwave-ffmpeg"),
            FfmpegRuntime.ResolveExecutablePath(directory.FullName, FfmpegPlatform.MacOS));
    }

    [Fact]
    public void RecordingAndRemuxUseSharedExecutableResolution()
    {
        var format = AudioRecordingFormats.GetRecordingFormat(1);
        var recording = AudioRecorder.CreateRecordingStartInfo("partial.m4a", format);
        var remux = AudioRecorder.CreateCompatibilityRemuxStartInfo("partial.m4a", "final.m4a");

        Assert.Equal(FfmpegRuntime.ExecutablePath, recording.FileName);
        Assert.Equal(FfmpegRuntime.ExecutablePath, remux.FileName);
        Assert.False(recording.UseShellExecute);
        Assert.False(remux.UseShellExecute);
    }

    public void Dispose() => _applicationDirectory.Delete(recursive: true);
}
