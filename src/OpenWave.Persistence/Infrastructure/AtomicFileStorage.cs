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

using System.Diagnostics;

namespace OpenWave.Persistence.Infrastructure;

/// <summary>
/// Writes complete small files through unique, same-directory temporary files. A
/// successful rename is atomic on supported local filesystems. Syncing file data
/// does not guarantee directory-entry durability against sudden power loss.
/// </summary>
public static class AtomicFileStorage
{
    // Avoid deleting a temporary file that another running instance is writing.
    private static readonly TimeSpan StaleTemporaryAge = TimeSpan.FromMinutes(5);

    public static void WriteAllBytes(string path, ReadOnlySpan<byte> contents,
        bool overwrite = true, UnixFileMode? unixMode = null)
    {
        string fullPath = Path.GetFullPath(path);

        Directory.CreateDirectory(Path.GetDirectoryName(fullPath)!);

        string temporary = $"{fullPath}.{Guid.NewGuid():N}.tmp";

        try
        {
            using (var stream = new FileStream(temporary, CreateOptions(isAsync: false, unixMode)))
            {
                stream.Write(contents);
                stream.Flush(flushToDisk: true);
            }

            File.Move(temporary, fullPath, overwrite);
        }
        finally
        {
            TryDelete(temporary);
        }
    }

    public static async Task WriteAllBytesAsync(string path, ReadOnlyMemory<byte> contents,
        CancellationToken ct = default)
    {
        ct.ThrowIfCancellationRequested();

        string fullPath = Path.GetFullPath(path);

        Directory.CreateDirectory(Path.GetDirectoryName(fullPath)!);

        string temporary = $"{fullPath}.{Guid.NewGuid():N}.tmp";

        try
        {
            using (var stream = new FileStream(temporary, CreateOptions(isAsync: true, unixMode: null)))
            {
                await stream.WriteAsync(contents, ct);
                // FileStream.Flush(true) requests that buffered data reaches the disk.
                stream.Flush(flushToDisk: true);
            }

            ct.ThrowIfCancellationRequested();
            File.Move(temporary, fullPath, overwrite: true);
        }
        finally
        {
            TryDelete(temporary);
        }
    }

    private static FileStreamOptions CreateOptions(bool isAsync, UnixFileMode? unixMode)
    {
        var options = new FileStreamOptions
        {
            Mode = FileMode.CreateNew,
            Access = FileAccess.Write,
            Share = FileShare.None,
            Options = isAsync ? FileOptions.Asynchronous : FileOptions.None
        };

        if (unixMode is { } mode && !OperatingSystem.IsWindows())
        {
            options.UnixCreateMode = mode;
        }

        return options;
    }

    /// <summary>
    /// Cleans stale GUID-suffixed and fixed-name .tmp files for one target.
    /// </summary>
    public static void CleanupStaleTemporaryFilesForTarget(string targetPath)
    {
        string fullPath = Path.GetFullPath(targetPath);
        string name = Path.GetFileName(fullPath);

        CleanupStaleTemporaryFilesInDirectory(Path.GetDirectoryName(fullPath)!, candidate =>
            candidate == $"{name}.tmp" || HasUniqueTemporaryName(candidate, name));
    }

    /// <summary>
    /// Cleans only matching temporary files, leaving recent and active writes alone.
    /// </summary>
    public static void CleanupStaleTemporaryFilesInDirectory(string directory, Func<string, bool> matches)
    {
        if (!Directory.Exists(directory))
        {
            return;
        }

        try
        {
            var cutoff = DateTime.UtcNow - StaleTemporaryAge;

            foreach (var file in Directory.EnumerateFiles(directory, "*.tmp", SearchOption.TopDirectoryOnly))
            {
                if (!matches(Path.GetFileName(file)))
                {
                    continue;
                }

                try
                {
                    if (File.GetLastWriteTimeUtc(file) > cutoff ||
                        (File.GetAttributes(file) & FileAttributes.ReparsePoint) != 0)
                    {
                        continue;
                    }

                    // A still-open writer should not be interrupted by cleanup.
                    using (File.Open(file, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
                    {
                        // Only the ability to open the file exclusively needs to be checked.
                    }

                    File.Delete(file);
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
                {
                    Trace.TraceWarning($"Could not clean stale OpenWave temporary file: {ex.Message}");
                }
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Trace.TraceWarning($"Could not enumerate stale OpenWave temporary files: {ex.Message}");
        }
    }

    private static bool HasUniqueTemporaryName(string candidate, string name)
    {
        string prefix = $"{name}.";

        return candidate.Length == prefix.Length + 36 &&
            candidate.StartsWith(prefix, StringComparison.Ordinal) &&
            candidate.EndsWith(".tmp", StringComparison.Ordinal) &&
            Guid.TryParseExact(candidate.AsSpan(prefix.Length, 32), "N", out _);
    }

    private static void TryDelete(string path)
    {
        try
        {
            File.Delete(path);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Trace.TraceWarning($"Could not remove OpenWave temporary file: {ex.Message}");
        }
    }
}
