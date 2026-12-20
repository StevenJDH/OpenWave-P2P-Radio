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
using System.Text.Json;
using System.Text.Json.Serialization;
using OpenWave.Desktop.Models;
using OpenWave.Persistence.Infrastructure;

namespace OpenWave.Desktop.Services;

[JsonSourceGenerationOptions(WriteIndented = true,
    PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase)]
[JsonSerializable(typeof(DesktopPreferences))]
internal sealed partial class DesktopPreferencesJsonContext : JsonSerializerContext
{
    // Serialization metadata is supplied by the source generator.
}

// The UI receives a warning for failed loads, not for valid partial settings.
internal sealed record DesktopPreferencesLoadWarning(string Title, string Message);

internal sealed class DesktopPreferencesStore
{
    private readonly string _path;
    private bool _saveBlocked;

    public DesktopPreferencesStore(string? path = null)
    {
        _path = path ?? ApplicationPaths.DesktopSettingsFile;
        AtomicFileStorage.CleanupStaleTemporaryFilesForTarget(_path);
    }

    public DesktopPreferences Load() => Load(out _);

    public DesktopPreferences Load(out DesktopPreferencesLoadWarning? warning)
    {
        warning = null;

        if (!File.Exists(_path))
        {
            return new DesktopPreferences();
        }

        try
        {
            var settings = JsonSerializer.Deserialize(
                File.ReadAllText(_path), DesktopPreferencesJsonContext.Default.DesktopPreferences);

            // JSON null is well-formed but cannot represent a preferences object.
            return settings ?? throw new JsonException("Settings document is null.");
        }
        catch (JsonException ex)
        {
            System.Diagnostics.Trace.TraceWarning($"OpenWave settings are invalid: {ex.Message}");

            string? backupPath = TryBackUpInvalidFile();

            // Never replace a damaged file when its original contents could not be kept.
            _saveBlocked = backupPath is null;
            warning = new DesktopPreferencesLoadWarning("Preferences reset",
                backupPath is not null
                    ? "Saved preferences were invalid. Defaults have been restored. A backup was kept next to settings.json."
                    : "Saved preferences were invalid. Defaults are in use, but the original file could not be backed up and will not be overwritten.");

            return new DesktopPreferences();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            System.Diagnostics.Trace.TraceWarning($"OpenWave settings could not be read: {ex.Message}");
            // A permissions or I/O problem is not proof that the JSON is corrupt.
            _saveBlocked = true;
            warning = new DesktopPreferencesLoadWarning("Preferences unavailable",
                "Saved preferences could not be read. Defaults are in use for this session, so the existing file will not be overwritten.");

            return new DesktopPreferences();
        }
    }

    private string? TryBackUpInvalidFile()
    {
        string backupPath = $"{_path}.invalid-{DateTime.UtcNow:yyyyMMdd-HHmmss}-{Guid.NewGuid():N}.bak";

        try
        {
            File.Copy(_path, backupPath);

            return backupPath;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            System.Diagnostics.Trace.TraceWarning($"OpenWave settings backup failed: {ex.Message}");

            // If the copy started but did not complete, avoid leaving a misleading backup.
            try
            {
                File.Delete(backupPath);
            }
            catch (Exception cleanupError) when (cleanupError is IOException or UnauthorizedAccessException)
            {
                System.Diagnostics.Trace.TraceWarning($"OpenWave settings backup cleanup failed: {cleanupError.Message}");
            }

            return null;
        }
    }

    public void Save(DesktopPreferences preferences)
    {
        if (_saveBlocked)
        {
            throw new IOException("Preferences will not overwrite an unreadable file without a backup.");
        }

        string json = JsonSerializer.Serialize(preferences,
            DesktopPreferencesJsonContext.Default.DesktopPreferences);

        AtomicFileStorage.WriteAllBytes(_path, Encoding.UTF8.GetBytes(json));
    }
}
