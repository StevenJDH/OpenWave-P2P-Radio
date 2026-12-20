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

using System.Security.Cryptography;
using System.Text;
using OpenWave.Persistence.Infrastructure;
using OpenWave.Protocol.Identity;

namespace OpenWave.Persistence;

/// <summary>
/// Stores the broadcaster's stable signing identity per OS user. The file contains an
/// unencrypted PKCS#8 private key. Restrict file access and protect user backups.
/// For stronger at-rest protection, a future release can integrate OS credential stores.
/// </summary>
public sealed class StationIdentityStore
{
    private static readonly UnixFileMode DirectoryMode = UnixFileMode.UserRead |
        UnixFileMode.UserWrite | UnixFileMode.UserExecute;
    private static readonly UnixFileMode FileMode = UnixFileMode.UserRead | UnixFileMode.UserWrite;

    public string Path { get; }

    public static StationIdentityStore ForRelay(string? path = null, bool headless = false)
        => new(path ?? (headless ? ApplicationPaths.RelayIdentityFile : ApplicationPaths.DesktopRelayIdentityFile));

    public static StationIdentityStore ForCaster(string? path = null)
        => new(path ?? ApplicationPaths.CasterIdentityFile);

    public StationIdentityStore(string? path = null)
    {
        Path = System.IO.Path.GetFullPath(path ?? ApplicationPaths.DesktopStationIdentityFile);
        AtomicFileStorage.CleanupStaleTemporaryFilesForTarget(Path);

        // Also clean up stale station-<guid>.tmp files.
        string directory = System.IO.Path.GetDirectoryName(System.IO.Path.GetFullPath(Path))!;

        AtomicFileStorage.CleanupStaleTemporaryFilesInDirectory(directory, name =>
            name.Length == 44 && name.StartsWith("station-", StringComparison.Ordinal) &&
            name.EndsWith(".tmp", StringComparison.Ordinal) &&
            Guid.TryParseExact(name.AsSpan(8, 32), "N", out _));
    }

    public StationIdentity LoadOrCreate()
    {
        if (File.Exists(Path))
        {
            return Load();
        }

        var identity = StationIdentity.Create();

        try
        {
            Save(identity, overwrite: false);

            return identity;
        }
        catch (IOException) when (File.Exists(Path))
        {
            identity.Dispose();

            return Load();
        }
        catch
        {
            identity.Dispose();

            throw;
        }
    }

    /// <summary>
    /// Replaces the existing signing key and station ID, and prior invitations stop working.
    /// </summary>
    public StationIdentity Regenerate()
    {
        var identity = StationIdentity.Create();

        try
        {
            Save(identity, overwrite: true);

            return identity;
        }
        catch
        {
            identity.Dispose();

            throw;
        }
    }

    private StationIdentity Load()
    {
        var lines = File.ReadAllLines(Path);

        if (lines.Length != 2 || !Guid.TryParse(lines[0], out var stationId) || stationId == Guid.Empty)
        {
            throw new InvalidDataException("Stored station identity is invalid. Restore a backup or regenerate it explicitly.");
        }

        byte[] secret;

        try
        {
            secret = Convert.FromBase64String(lines[1]);
        }
        catch (FormatException ex)
        {
            throw new InvalidDataException("Stored station key is invalid.", ex);
        }

        // Derive the station ID from the signing key rather than trusting the stored GUID.
        try
        {
            return StationIdentity.Import(secret);
        }
        finally
        {
            CryptographicOperations.ZeroMemory(secret);
        }
    }

    private void Save(StationIdentity identity, bool overwrite)
    {
        string directory = System.IO.Path.GetDirectoryName(Path)
            ?? throw new InvalidOperationException("Station identity path has no directory.");

        // Never chmod an existing operator-supplied directory (e.g. a mounted volume).
        if (!Directory.Exists(directory))
        {
            if (OperatingSystem.IsWindows())
            {
                Directory.CreateDirectory(directory);
            }
            else
            {
                Directory.CreateDirectory(directory, DirectoryMode);
            }
        }

        byte[] secret = identity.ExportPrivateKey();
        byte[]? bytes = null;

        try
        {
            bytes = Encoding.UTF8.GetBytes(identity.StationId.ToString("D") + Environment.NewLine +
                Convert.ToBase64String(secret) + Environment.NewLine);
            AtomicFileStorage.WriteAllBytes(Path, bytes, overwrite, FileMode);
        }
        finally
        {
            CryptographicOperations.ZeroMemory(secret);

            if (bytes is not null)
            {
                CryptographicOperations.ZeroMemory(bytes);
            }
        }
    }
}
