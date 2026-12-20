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

namespace OpenWave.Media.Playback;

/// <summary>
/// Conservative detection: unknown, remote, virtual and unsupported mounts use an audit.
/// </summary>
internal static class FolderNotificationPolicy
{
    private static readonly HashSet<string> LocalFormats = new(StringComparer.OrdinalIgnoreCase)
    {
        "NTFS", "ReFS", "FAT", "FAT32", "exFAT", "APFS", "HFS", "HFS+", "hfsplus",
        "ext2", "ext3", "ext4", "xfs", "btrfs", "f2fs", "zfs", "tmpfs", "ufs"
    };

    internal static bool IsKnownLocal(string folder)
    {
        try
        {
            // On Unix DriveInfo exposes mount points, not just drive letters.
            // Choose the deepest containing mount, not the root filesystem.
            // Container bind mounts may be backed by a remote host filesystem even
            // when the guest reports a familiar local format. Audit conservatively.
            if (string.Equals(Environment.GetEnvironmentVariable("DOTNET_RUNNING_IN_CONTAINER"), "true", StringComparison.OrdinalIgnoreCase) ||
                OperatingSystem.IsLinux() && File.Exists("/.dockerenv"))
            {
                return false;
            }

            string path = Path.GetFullPath(folder);
            var drive = DriveInfo.GetDrives().Where(item => Contains(item.Name, path))
                .OrderByDescending(item => item.Name.Length).FirstOrDefault();

            return drive is not null && IsNotificationFormat(drive.DriveType, drive.DriveFormat) && !HasReparsePoint(path);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or PlatformNotSupportedException)
        {
            return false;
        }
    }

    internal static bool IsNotificationFormat(DriveType type, string format)
        => (type is DriveType.Fixed or DriveType.Removable or DriveType.Ram) && LocalFormats.Contains(format);

    private static bool Contains(string root, string path)
    {
        string relative = Path.GetRelativePath(root, path);

        return !Path.IsPathRooted(relative) && relative != ".." &&
            !relative.StartsWith(".." + Path.DirectorySeparatorChar, StringComparison.Ordinal);
    }

    private static bool HasReparsePoint(string path)
    {
        for (DirectoryInfo? directory = new(path); directory is not null; directory = directory.Parent)
        {
            if ((directory.Attributes & FileAttributes.ReparsePoint) != 0)
            {
                return true;
            }
        }

        return false;
    }
}
