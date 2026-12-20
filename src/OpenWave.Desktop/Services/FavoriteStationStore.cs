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
[JsonSerializable(typeof(FavoriteStation[]))]
internal sealed partial class FavoriteStationsJsonContext : JsonSerializerContext
{
    // Serialization metadata is supplied by the source generator.
}

internal sealed class FavoriteStationStore
{
    public const int MaxFavorites = 100;
    private readonly string _path;

    public FavoriteStationStore(string? path = null)
    {
        _path = path ?? ApplicationPaths.DesktopFavoritesFile;
        AtomicFileStorage.CleanupStaleTemporaryFilesForTarget(_path);
    }

    public List<FavoriteStation> Load()
    {
        if (!File.Exists(_path))
        {
            return [];
        }

        try
        {
            if (new FileInfo(_path).Length > 256 * 1024)
            {
                throw new JsonException("Favorites file exceeds the supported size.");
            }

            var entries = JsonSerializer.Deserialize(File.ReadAllText(_path),
                FavoriteStationsJsonContext.Default.FavoriteStationArray) ?? [];
            var unique = new HashSet<(Guid, string)>();

            return entries.Where(entry => entry is not null && entry.IsValid() &&
                    unique.Add((entry.StationId, entry.PublicKey)))
                .Take(MaxFavorites).ToList();
        }
        catch (Exception ex) when (ex is JsonException or IOException or UnauthorizedAccessException)
        {
            System.Diagnostics.Trace.TraceWarning($"Favorites could not be loaded: {ex.Message}");

            return [];
        }
    }

    public void Save(IEnumerable<FavoriteStation> favorites)
    {
        var entries = favorites.ToArray();

        if (entries.Length > MaxFavorites || entries.Any(entry => !entry.IsValid()))
        {
            throw new ArgumentException("Invalid or excessive favorite stations.", nameof(favorites));
        }

        string json = JsonSerializer.Serialize(entries,
            FavoriteStationsJsonContext.Default.FavoriteStationArray);

        AtomicFileStorage.WriteAllBytes(_path, Encoding.UTF8.GetBytes(json));
    }
}
