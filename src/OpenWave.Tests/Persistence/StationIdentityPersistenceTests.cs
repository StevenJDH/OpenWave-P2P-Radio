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

using OpenWave.Persistence;
using Xunit;

namespace OpenWave.Tests.Persistence;

public sealed class StationIdentityPersistenceTests
{
    [Theory]
    [InlineData("11111111-1111-1111-1111-111111111111")]
    [InlineData("00000000-0000-0000-0000-000000000000\nAQ==")]
    [InlineData("11111111-1111-1111-1111-111111111111\nnot-base64")]
    public void InvalidIdentityIsRejectedWithoutReplacingTheOriginalFile(string contents)
    {
        var folder = Directory.CreateTempSubdirectory("openwave-identity-");

        try
        {
            string path = Path.Combine(folder.FullName, "station-identity.txt");
            byte[] original = System.Text.Encoding.UTF8.GetBytes(contents);
            File.WriteAllBytes(path, original);
            var store = new StationIdentityStore(path);

            Assert.Throws<InvalidDataException>(() => store.LoadOrCreate());
            Assert.Equal(original, File.ReadAllBytes(path));
        }
        finally
        {
            folder.Delete(recursive: true);
        }
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void IdentityStorageCreatesMissingDirectoriesAndPreservesExistingPermissions(bool existing)
    {
        var root = Directory.CreateTempSubdirectory("openwave-identity-");

        try
        {
            string folder = Path.Combine(root.FullName, "profile");
            string path = Path.Combine(folder, "station-identity.txt");
            const UnixFileMode ownerOnly = UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute;

            if (existing)
            {
                Directory.CreateDirectory(folder);

                if (!OperatingSystem.IsWindows())
                {
                    File.SetUnixFileMode(folder, ownerOnly | UnixFileMode.GroupExecute);
                }
            }

            using var created = new StationIdentityStore(path).LoadOrCreate();
            using var reopened = new StationIdentityStore(path).LoadOrCreate();

            Assert.Equal(created.StationId, reopened.StationId);
            Assert.Equal(created.PublicKey, reopened.PublicKey);

            if (!OperatingSystem.IsWindows())
            {
                Assert.Equal(existing ? ownerOnly | UnixFileMode.GroupExecute : ownerOnly, File.GetUnixFileMode(folder));
            }
        }
        finally
        {
            root.Delete(recursive: true);
        }
    }

    [Fact]
    public void IdentityRemainsStableAfterReloadAndCanBeRegenerated()
    {
        string folder = Path.Combine(Path.GetTempPath(), $"openwave-identity-{Guid.NewGuid():N}");

        Directory.CreateDirectory(folder);

        try
        {
            string path = Path.Combine(folder, "station-identity.txt");
            var store = new StationIdentityStore(path);
            Guid originalId;
            string originalKey;

            using (var identity = store.LoadOrCreate())
            {
                originalId = identity.StationId;
                originalKey = identity.PublicKey;
            }

            using (var reopened = new StationIdentityStore(path).LoadOrCreate())
            {
                Assert.Equal(originalId, reopened.StationId);
                Assert.Equal(originalKey, reopened.PublicKey);
            }

            using (var regenerated = store.Regenerate())
            {
                Assert.NotEqual(originalId, regenerated.StationId);
            }

            Assert.Empty(Directory.EnumerateFiles(folder, "*.tmp"));
        }
        finally
        {
            Directory.Delete(folder, recursive: true);
        }
    }
}
