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
    [InlineData(nameof(FfmpegPlatform.Windows), ".exe")]
    [InlineData(nameof(FfmpegPlatform.Linux), "")]
    [InlineData(nameof(FfmpegPlatform.MacOS), "")]
    public void BundledExecutableTakesPrecedenceOverBothPathCandidates(string platformName, string extension)
    {
        string bundled = CreateExecutable("FFmpeg", $"openwave-ffmpeg{extension}");
        var bin = _applicationDirectory.CreateSubdirectory("system bin");

        CreateExecutable(bin.Name, $"openwave-ffmpeg{extension}");
        CreateExecutable(bin.Name, $"ffmpeg{extension}");

        var selected = FfmpegRuntime.Resolve(_applicationDirectory.FullName,
            Enum.Parse<FfmpegPlatform>(platformName), bin.FullName);

        Assert.Equal(bundled, selected.Path);
        Assert.False(selected.IsSystem);
    }

    [Theory]
    [InlineData(nameof(FfmpegPlatform.Windows), ".exe")]
    [InlineData(nameof(FfmpegPlatform.Linux), "")]
    [InlineData(nameof(FfmpegPlatform.MacOS), "")]
    public void OpenWaveOnPathWinsEvenWhenStandardFfmpegAppearsFirst(string platformName, string extension)
    {
        string first = CreateExecutable("first", $"ffmpeg{extension}");
        string second = CreateExecutable("second", $"openwave-ffmpeg{extension}");
        string path = $"{Path.GetDirectoryName(first)}{Path.PathSeparator}{Path.GetDirectoryName(second)}";

        var selected = FfmpegRuntime.Resolve(_applicationDirectory.FullName,
            Enum.Parse<FfmpegPlatform>(platformName), path);

        Assert.Equal(second, selected.Path);
        Assert.False(selected.IsSystem);
    }

    [Theory]
    [InlineData(nameof(FfmpegPlatform.Windows), ".exe")]
    [InlineData(nameof(FfmpegPlatform.Linux), "")]
    [InlineData(nameof(FfmpegPlatform.MacOS), "")]
    public void MissingOpenWaveExecutableUsesStandardFfmpegFromPath(string platformName, string extension)
    {
        // An ordinary executable in an incomplete bundle is not a trusted OpenWave build.
        CreateExecutable("FFmpeg", $"ffmpeg{extension}");
        string system = CreateExecutable("system bin", $"ffmpeg{extension}");

        var selected = FfmpegRuntime.Resolve(_applicationDirectory.FullName,
            Enum.Parse<FfmpegPlatform>(platformName), Path.GetDirectoryName(system));

        Assert.Equal(system, selected.Path);
        Assert.True(selected.IsSystem);
    }

    [Theory]
    [InlineData("openwave-ffmpeg", false)]
    [InlineData("ffmpeg", true)]
    public void TheFirstMatchingAbsolutePathEntryWins(string name, bool system)
    {
        string first = CreateExecutable("first bin", name);
        string second = CreateExecutable("second bin", name);
        string path = string.Join(Path.PathSeparator, ".", string.Empty, Path.GetDirectoryName(first),
            Path.GetDirectoryName(second));

        var selected = FfmpegRuntime.Resolve(_applicationDirectory.FullName, FfmpegPlatform.Linux, path);

        Assert.Equal(first, selected.Path);
        Assert.Equal(system, selected.IsSystem);
    }

    [Fact]
    public void BrokenBundleIsNotSilentlyReplacedBySystemFfmpeg()
    {
        var bundle = _applicationDirectory.CreateSubdirectory("FFmpeg");
        string bundled = Path.Combine(bundle.FullName, "openwave-ffmpeg");
        string system = CreateExecutable("bin", "ffmpeg");

        File.WriteAllText(bundled, string.Empty);

        var selected = FfmpegRuntime.Resolve(_applicationDirectory.FullName,
            FfmpegPlatform.Linux, Path.GetDirectoryName(system));

        Assert.Equal(bundled, selected.Path);
        Assert.False(selected.IsSystem);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData(".")]
    public void MissingExecutableDoesNotClaimASystemFallback(string? path)
    {
        var selected = FfmpegRuntime.Resolve(_applicationDirectory.FullName, FfmpegPlatform.Linux, path);

        Assert.Equal(Path.Combine(_applicationDirectory.FullName, "FFmpeg", "openwave-ffmpeg"), selected.Path);
        Assert.False(selected.IsSystem);
    }

    [Fact]
    public void NonExecutablePathEntryIsIgnoredOnUnix()
    {
        if (OperatingSystem.IsWindows())
        {
            return;
        }

        string system = CreateExecutable("bin", "ffmpeg");
        string openWave = CreateExecutable("bin", "openwave-ffmpeg");

        File.SetUnixFileMode(openWave, UnixFileMode.UserRead | UnixFileMode.UserWrite);

        var selected = FfmpegRuntime.Resolve(_applicationDirectory.FullName,
            FfmpegPlatform.Linux, Path.GetDirectoryName(system));

        Assert.Equal(system, selected.Path);
        Assert.True(selected.IsSystem);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void MacAppPrefersItsHelperAndFallsBackOnlyWhenMissing(bool helperExists)
    {
        string contents = Path.Combine("OpenWave P2P Radio.app", "Contents");
        var appDirectory = _applicationDirectory.CreateSubdirectory(Path.Combine(contents, "MacOS"));
        string system = CreateExecutable("bin", "ffmpeg");
        string expected = helperExists
            ? CreateExecutable(Path.Combine(contents, "Helpers"), "openwave-ffmpeg")
            : system;

        var selected = FfmpegRuntime.Resolve(appDirectory.FullName, FfmpegPlatform.MacOS, Path.GetDirectoryName(system));

        Assert.Equal(expected, selected.Path);
        Assert.Equal(!helperExists, selected.IsSystem);
    }

    [Theory]
    [InlineData(nameof(FfmpegPlatform.Windows), "openwave-ffmpeg.exe")]
    [InlineData(nameof(FfmpegPlatform.Linux), "openwave-ffmpeg")]
    public void NonMacPlatformsIgnoreMacBundleLayout(string platformName, string executableName)
    {
        var directory = Directory.CreateDirectory(Path.Combine(_applicationDirectory.FullName, "Example.app", "Contents", "MacOS"));
        var bundle = Directory.CreateDirectory(Path.Combine(directory.FullName, "FFmpeg"));

        Assert.Equal(Path.Combine(bundle.FullName, executableName),
            FfmpegRuntime.Resolve(directory.FullName, Enum.Parse<FfmpegPlatform>(platformName), null).Path);
    }

    [Fact]
    public void MacCommandLineBundleUsesApplicationRelativeExecutable()
    {
        var directory = Directory.CreateDirectory(Path.Combine(_applicationDirectory.FullName, "MacOS"));
        var bundle = Directory.CreateDirectory(Path.Combine(directory.FullName, "FFmpeg"));

        Assert.Equal(Path.Combine(bundle.FullName, "openwave-ffmpeg"),
            FfmpegRuntime.Resolve(directory.FullName, FfmpegPlatform.MacOS, null).Path);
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

    private string CreateExecutable(string directory, string name)
    {
        string file = Path.Combine(_applicationDirectory.CreateSubdirectory(directory).FullName, name);

        File.WriteAllText(file, "FFmpeg test fixture");

        if (!OperatingSystem.IsWindows())
        {
            File.SetUnixFileMode(file, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
        }

        return file;
    }

    public void Dispose() => _applicationDirectory.Delete(recursive: true);
}
