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

using System.Text;
using OpenWave.Persistence.Infrastructure;
using OpenWave.Recording;
using Xunit;

namespace OpenWave.Tests.Persistence;

public sealed class AtomicFileStorageTests
{
    [Fact]
    public void SaveReplacesExistingFileAndLeavesNoTemporaryFile()
    {
        var folder = CreateFolder();

        try
        {
            var path = Path.Combine(folder, "settings.json");

            AtomicFileStorage.WriteAllBytes(path, Encoding.UTF8.GetBytes("old"));
            AtomicFileStorage.WriteAllBytes(path, Encoding.UTF8.GetBytes("new"));
            Assert.Equal("new", File.ReadAllText(path));
            Assert.Empty(Directory.EnumerateFiles(folder, "*.tmp"));
        }
        finally
        {
            Directory.Delete(folder, recursive: true);
        }
    }

    [Fact]
    public void SaveWithoutOverwritePreservesExistingFileAndCleansTemporaryFile()
    {
        var folder = CreateFolder();

        try
        {
            var path = Path.Combine(folder, "identity.txt");

            AtomicFileStorage.WriteAllBytes(path, Encoding.UTF8.GetBytes("original"));
            Assert.Throws<IOException>(() => AtomicFileStorage.WriteAllBytes(path,
                Encoding.UTF8.GetBytes("replacement"), overwrite: false));
            Assert.Equal("original", File.ReadAllText(path));
            Assert.Empty(Directory.EnumerateFiles(folder, "*.tmp"));
        }
        finally
        {
            Directory.Delete(folder, recursive: true);
        }
    }

    [Fact]
    public async Task AsyncSaveReplacesExistingFileWithoutLeavingTemporaryFiles()
    {
        var folder = CreateFolder();

        try
        {
            var path = Path.Combine(folder, "recording.mp3.openwave.json");

            await AtomicFileStorage.WriteAllBytesAsync(path, Encoding.UTF8.GetBytes("one"),
                TestContext.Current.CancellationToken);
            await AtomicFileStorage.WriteAllBytesAsync(path, Encoding.UTF8.GetBytes("two"),
                TestContext.Current.CancellationToken);
            Assert.Equal("two", File.ReadAllText(path));
            Assert.Empty(Directory.EnumerateFiles(folder, "*.tmp"));
        }
        finally
        {
            Directory.Delete(folder, recursive: true);
        }
    }

    [Fact]
    public void StartupCleanupOnlyDeletesOldMatchingTemporaryFiles()
    {
        var folder = CreateFolder();

        try
        {
            var path = Path.Combine(folder, "favorites.json");
            var stale = $"{path}.{Guid.NewGuid():N}.tmp";
            var fixedName = $"{path}.tmp";
            var recent = $"{path}.{Guid.NewGuid():N}.tmp";
            var unrelated = Path.Combine(folder, "unrelated.tmp");

            foreach (var file in new[] { stale, fixedName, recent, unrelated })
            {
                File.WriteAllText(file, "unfinished");
            }

            File.SetLastWriteTimeUtc(stale, DateTime.UtcNow.AddMinutes(-15));
            File.SetLastWriteTimeUtc(fixedName, DateTime.UtcNow.AddMinutes(-15));
            File.SetLastWriteTimeUtc(unrelated, DateTime.UtcNow.AddMinutes(-15));
            AtomicFileStorage.CleanupStaleTemporaryFilesForTarget(path);
            Assert.False(File.Exists(stale));
            Assert.False(File.Exists(fixedName));
            Assert.True(File.Exists(recent));
            Assert.True(File.Exists(unrelated));
        }
        finally
        {
            Directory.Delete(folder, recursive: true);
        }
    }

    [Fact]
    public void RecordingStartupCleanupLeavesCompletedFilesAndRecentWritesIntact()
    {
        var folder = CreateFolder();

        try
        {
            var final = Path.Combine(folder, "20261125-233000-Caster.mp3.openwave.json");
            var stale = $"{final}.{Guid.NewGuid():N}.tmp";
            var recent = $"{final}.{Guid.NewGuid():N}.tmp";

            File.WriteAllText(final, "valid metadata");
            File.WriteAllText(stale, "unfinished");
            File.WriteAllText(recent, "active");
            File.SetLastWriteTimeUtc(stale, DateTime.UtcNow.AddMinutes(-15));
            AudioRecorder.CleanupStaleRecordingMetadataFiles(folder);
            Assert.False(File.Exists(stale));
            Assert.True(File.Exists(recent));
            Assert.Equal("valid metadata", File.ReadAllText(final));
        }
        finally
        {
            Directory.Delete(folder, recursive: true);
        }
    }

    [Theory]
    [InlineData(".m4a")]
    [InlineData(".wav")]
    [InlineData(".flac")]
    public void RecordingCleanupRecognizesNewFormatMetadata(string extension)
    {
        var folder = CreateFolder();

        try
        {
            var path = Path.Combine(folder, $"recording{extension}.openwave.json");
            var temp = $"{path}.{Guid.NewGuid():N}.tmp";

            File.WriteAllText(temp, "incomplete");
            File.SetLastWriteTimeUtc(temp, DateTime.UtcNow.AddMinutes(-15));
            AudioRecorder.CleanupStaleRecordingMetadataFiles(folder);
            Assert.False(File.Exists(temp));
        }
        finally
        {
            Directory.Delete(folder, recursive: true);
        }
    }

    private static string CreateFolder()
    {
        var folder = Path.Combine(Path.GetTempPath(), $"openwave-atomic-{Guid.NewGuid():N}");

        Directory.CreateDirectory(folder);

        return folder;
    }
}
