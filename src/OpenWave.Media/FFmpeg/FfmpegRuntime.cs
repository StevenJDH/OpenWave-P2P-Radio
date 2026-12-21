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


// Ignore Spelling: Ffmpeg

using System.Runtime.Versioning;

namespace OpenWave.Media.FFmpeg;

/// <summary>
/// Locates the FFmpeg executable shared by local media and recording.
/// </summary>
public static class FfmpegRuntime
{
    // Keep decoding, recording and finalization on the same executable.
    private static readonly (string Path, bool IsSystem) Selected =
        Resolve(AppContext.BaseDirectory, GetCurrentPlatform(), Environment.GetEnvironmentVariable("PATH"));

    public static string ExecutablePath => Selected.Path;
    public static bool UsesSystemFfmpeg => Selected.IsSystem;

    private static FfmpegPlatform GetCurrentPlatform()
    {
        if (OperatingSystem.IsWindows())
        {
            return FfmpegPlatform.Windows;
        }

        if (OperatingSystem.IsLinux())
        {
            return FfmpegPlatform.Linux;
        }

        if (OperatingSystem.IsMacOS())
        {
            return FfmpegPlatform.MacOS;
        }

        throw new PlatformNotSupportedException("FFmpeg is supported on Windows, Linux and macOS.");
    }

    internal static (string Path, bool IsSystem) Resolve(
        string applicationDirectory, FfmpegPlatform platform, string? searchPath)
    {
        string extension = platform == FfmpegPlatform.Windows ? ".exe" : string.Empty;
        string name = $"openwave-ffmpeg{extension}";
        string bundled = platform == FfmpegPlatform.MacOS && GetMacBundleContents(applicationDirectory) is { } contents
            ? Path.Combine(contents, "Helpers", name)
            : Path.Combine(applicationDirectory, "FFmpeg", name);

        if (File.Exists(bundled))
        {
            return (bundled, false);
        }

        // Search all of PATH for the OpenWave build before considering standard FFmpeg.
        var directories = (searchPath ?? string.Empty).Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries)
            .Select(entry => OperatingSystem.IsWindows() ? entry.Trim('"') : entry)
            .Where(Path.IsPathFullyQualified)
            .ToArray();

        if (FindOnPath(name) is { } openWave)
        {
            return (openWave, false);
        }

        // Keep a fully qualified target when missing so process startup reports the error.
        return FindOnPath($"ffmpeg{extension}") is { } system ? (system, true) : (bundled, false);

        string? FindOnPath(string fileName) => directories
            .Select(directory => Path.Combine(directory, fileName))
            .FirstOrDefault(path => File.Exists(path) && (OperatingSystem.IsWindows() || HasExecutePermission(path)));
    }

    [UnsupportedOSPlatform("windows")]
    private static bool HasExecutePermission(string path)
    {
        try
        {
            const UnixFileMode execute = UnixFileMode.UserExecute | UnixFileMode.GroupExecute | UnixFileMode.OtherExecute;

            return (File.GetUnixFileMode(path) & execute) != 0;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            // A PATH entry can disappear or become inaccessible during the search.
            return false;
        }
    }

    private static string? GetMacBundleContents(string applicationDirectory)
    {
        var directory = new DirectoryInfo(applicationDirectory);

        if (directory.Name != "MacOS" || directory.Parent is not { Name: "Contents" } contents)
        {
            return null;
        }

        return contents.Parent?.Extension.Equals(".app", StringComparison.OrdinalIgnoreCase) == true
            ? contents.FullName : null;
    }
}
