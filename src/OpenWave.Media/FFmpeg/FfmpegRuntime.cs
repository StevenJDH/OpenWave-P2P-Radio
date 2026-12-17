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

namespace OpenWave.Media.FFmpeg;

/// <summary>
/// Locates the FFmpeg executable shared by local media and recording.
/// </summary>
public static class FfmpegRuntime
{
    /// <summary>
    /// Prefers the application-local bundle over the development host's FFmpeg.
    /// </summary>
    public static string ExecutablePath =>
        ResolveExecutablePath(AppContext.BaseDirectory, GetCurrentPlatform());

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

    internal static string ResolveExecutablePath(string applicationDirectory, FfmpegPlatform platform)
    {
        if (platform == FfmpegPlatform.MacOS && GetMacBundleContents(applicationDirectory) is { } contents)
        {
            return Path.Combine(contents, "Helpers", "openwave-ffmpeg");
        }

        var bundleDirectory = Path.Combine(applicationDirectory, "FFmpeg");

        if (!Directory.Exists(bundleDirectory))
        {
            return "ffmpeg";
        }

        // An incomplete bundle is an error, not a reason to run another FFmpeg version.
        return Path.Combine(bundleDirectory, platform == FfmpegPlatform.Windows ? "openwave-ffmpeg.exe" : "openwave-ffmpeg");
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
