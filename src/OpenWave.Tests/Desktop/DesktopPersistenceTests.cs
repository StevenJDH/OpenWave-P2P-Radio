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

using System.Text.Json;
using OpenWave.Desktop.Models;
using OpenWave.Desktop.Services;
using OpenWave.Protocol.Identity;
using Xunit;

namespace OpenWave.Tests.Desktop;

public sealed class DesktopPersistenceTests
{
    [Fact]
    public void PreferencesRoundTripUsesAtomicStorage()
    {
        string directory = CreateFolder();

        try
        {
            string path = Path.Combine(directory, "settings.json");
            var store = new DesktopPreferencesStore(path);

            store.Save(new DesktopPreferences { StationName = "Station one", AudioVisualizationStyle = 2 });
            store.Save(new DesktopPreferences
            {
                StationName = "Station two",
                AudioVisualizationStyle = 3,
                StartupWindowMode = "Centered",
                AdvertisedHostOverride = "radio.example.org:9000",
                RegisterTunerRelays = true,
                TunerRelayMaxPeers = 5,
                TunerRelayPeerKiBPerSecond = 96,
                TunerRelayAdvertisedHost = "relay.example.org:9001",
                RecastSourceIndex = 2,
                RecastSourcePath = "/music/station.m3u8",
                ShuffleRecast = true,
                RepeatRecast = true,
                MonitorRecastLocally = true,
                CasterRecordEnabled = true,
                LocalPlaybackSourceIndex = 1,
                LocalPlaybackSourcePath = "/music/recordings",
                ShuffleLocalPlayback = true,
                RepeatLocalPlayback = true,
                TunerRecordEnabled = true,
                FavoritesIncludeLanScan = false,
                DiscoverPageSizeIndex = 2,
                CasterRecordingFormatIndex = 1,
                TunerRecordingFormatIndex = 3,
                CasterRecordingQualities = new(StringComparer.OrdinalIgnoreCase)
                {
                    [".mp3"] = 4,
                    [".m4a"] = 3
                },
                TunerRecordingQualities = new(StringComparer.OrdinalIgnoreCase)
                {
                    [".flac"] = 2
                }
            });

            var restored = new DesktopPreferencesStore(path).Load();

            Assert.Equal("Station two", restored.StationName);
            Assert.Equal(3, restored.AudioVisualizationStyle);
            Assert.Equal("Centered", restored.StartupWindowMode);
            Assert.Equal("radio.example.org:9000", restored.AdvertisedHostOverride);
            Assert.Equal(2, restored.RecastSourceIndex);
            Assert.Equal("/music/station.m3u8", restored.RecastSourcePath);
            Assert.True(restored.ShuffleRecast);
            Assert.True(restored.RepeatRecast);
            Assert.True(restored.MonitorRecastLocally);
            Assert.True(restored.CasterRecordEnabled);
            Assert.Equal(1, restored.LocalPlaybackSourceIndex);
            Assert.Equal("/music/recordings", restored.LocalPlaybackSourcePath);
            Assert.True(restored.ShuffleLocalPlayback);
            Assert.True(restored.RepeatLocalPlayback);
            Assert.True(restored.TunerRecordEnabled);
            Assert.False(restored.FavoritesIncludeLanScan);
            Assert.Equal(2, restored.DiscoverPageSizeIndex);
            Assert.Equal(1, restored.CasterRecordingFormatIndex);
            Assert.Equal(3, restored.TunerRecordingFormatIndex);
            Assert.Equal(4, restored.CasterRecordingQualities[".mp3"]);
            Assert.Equal(3, restored.CasterRecordingQualities[".m4a"]);
            Assert.Equal(2, restored.TunerRecordingQualities[".flac"]);
            Assert.True(restored.RegisterTunerRelays);
            Assert.Equal(5, restored.TunerRelayMaxPeers);
            Assert.Equal(96, restored.TunerRelayPeerKiBPerSecond);
            Assert.Equal("relay.example.org:9001", restored.TunerRelayAdvertisedHost);
            Assert.Empty(Directory.EnumerateFiles(directory, "*.tmp"));
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    [Fact]
    public void PartialPreferencesUseDefaultsAndIndependentRegistrationConsent()
    {
        string directory = CreateFolder();

        try
        {
            string path = Path.Combine(directory, "settings.json");

            File.WriteAllText(path, "{\"stationName\":\"Existing station\",\"registerInDirectory\":true}");

            var restored = new DesktopPreferencesStore(path).Load(out var warning);

            Assert.Null(warning);
            Assert.Equal("Existing station", restored.StationName);
            Assert.Null(restored.AdvertisedHostOverride);
            Assert.True(restored.RegisterInDirectory);
            Assert.False(restored.RegisterTunerRelays);
            Assert.Equal(3, restored.TunerRelayMaxPeers);
            Assert.Equal(64, restored.TunerRelayPeerKiBPerSecond);
            Assert.Null(restored.TunerRelayAdvertisedHost);
            Assert.Equal(0, restored.RecastSourceIndex);
            Assert.Equal(string.Empty, restored.RecastSourcePath);
            Assert.False(restored.ShuffleRecast);
            Assert.False(restored.RepeatRecast);
            Assert.False(restored.MonitorRecastLocally);
            Assert.False(restored.CasterRecordEnabled);
            Assert.Equal(0, restored.LocalPlaybackSourceIndex);
            Assert.Equal(string.Empty, restored.LocalPlaybackSourcePath);
            Assert.False(restored.ShuffleLocalPlayback);
            Assert.False(restored.RepeatLocalPlayback);
            Assert.False(restored.TunerRecordEnabled);
            Assert.True(restored.FavoritesIncludeLanScan);
            Assert.Equal(1, restored.DiscoverPageSizeIndex);
            Assert.Equal("Maximized", restored.StartupWindowMode);
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    [Theory]
    [InlineData("{ invalid JSON")]
    [InlineData("null")]
    public void InvalidPreferencesWarnAndPreserveOriginalBeforeSavingDefaults(string original)
    {
        string directory = CreateFolder();

        try
        {
            string path = Path.Combine(directory, "settings.json");

            File.WriteAllText(path, original);

            var store = new DesktopPreferencesStore(path);
            var restored = store.Load(out var warning);

            Assert.NotNull(warning);
            Assert.Equal("Preferences reset", warning.Title);
            Assert.Equal("My OpenWave Station", restored.StationName);

            string backup = Assert.Single(Directory.GetFiles(directory, "settings.json.invalid-*.bak"));

            Assert.Equal(original, File.ReadAllText(backup));
            store.Save(restored);
            Assert.Contains("\"stationName\"", File.ReadAllText(path));
            Assert.Equal(original, File.ReadAllText(backup));
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    [Fact]
    public void MissingPreferencesUseDefaultsWithoutWarningOrBackup()
    {
        string directory = CreateFolder();

        try
        {
            var store = new DesktopPreferencesStore(Path.Combine(directory, "settings.json"));
            var restored = store.Load(out var warning);

            Assert.Null(warning);
            Assert.Equal("My OpenWave Station", restored.StationName);
            Assert.Empty(Directory.GetFiles(directory));
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    [Fact]
    public void FavoritesRoundTripUsesAtomicStorage()
    {
        string directory = CreateFolder();

        try
        {
            using var station = StationIdentity.Create();
            string invite = station.CreateInvite("127.0.0.1", 43120).ToUri().ToString();
            var favorite = new FavoriteStation
            {
                StationId = station.StationId,
                PublicKey = station.PublicKey,
                Name = "Test station",
                OriginalInvite = invite
            };
            string path = Path.Combine(directory, "favorites.json");
            var store = new FavoriteStationStore(path);

            store.Save([favorite]);

            using var json = JsonDocument.Parse(File.ReadAllText(path));
            var entry = json.RootElement[0];

            Assert.Equal(station.StationId, entry.GetProperty("stationId").GetGuid());
            Assert.Equal(station.PublicKey, entry.GetProperty("publicKey").GetString());
            Assert.Equal("Test station", entry.GetProperty("name").GetString());
            Assert.Equal(invite, entry.GetProperty("originalInvite").GetString());

            var restored = new FavoriteStationStore(path).Load();
            var saved = Assert.Single(restored);

            Assert.Equal("Test station", saved.Name);
            Assert.Equal(invite, saved.OriginalInvite);
            Assert.Empty(Directory.EnumerateFiles(directory, "*.tmp"));
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    [Fact]
    public void LoadingFavoritesPreservesTheFirstValidRouteAndOrderDespiteDamagedEntries()
    {
        using var first = StationIdentity.Create();
        using var second = StationIdentity.Create();
        var original = CreateFavorite(first, "Zulu", 43120);
        var other = CreateFavorite(second, "Alpha", 43121);
        var invalid = original.Copy();

        // The stored identity and the station named by the invitation disagree.
        invalid.OriginalInvite = other.OriginalInvite;

        var duplicate = CreateFavorite(first, "Replacement", 43122);
        var loaded = LoadFavorites([null!, invalid, original, duplicate, other]);

        Assert.Collection(loaded,
            favorite =>
            {
                Assert.Equal(original.StationId, favorite.StationId);
                Assert.Equal(original.Name, favorite.Name);
                Assert.Equal(original.OriginalInvite, favorite.OriginalInvite);
            },
            favorite => Assert.Equal(other.StationId, favorite.StationId));
    }

    [Fact]
    public void InvalidAndDuplicateFavoritesDoNotConsumeTheLimit()
    {
        var entries = new List<FavoriteStation>();

        for (var index = 0; index <= FavoriteStationStore.MaxFavorites; index++)
        {
            using var station = StationIdentity.Create();

            entries.Add(CreateFavorite(station, $"Station {index}", 43120));
        }

        var loaded = LoadFavorites([new FavoriteStation(), entries[0], .. entries]);

        Assert.Equal(entries.Take(FavoriteStationStore.MaxFavorites).Select(entry => entry.StationId),
            loaded.Select(entry => entry.StationId));
    }

    private static FavoriteStation CreateFavorite(StationIdentity station, string name, int port)
        => new()
        {
            StationId = station.StationId,
            PublicKey = station.PublicKey,
            Name = name,
            OriginalInvite = station.CreateInvite("127.0.0.1", port).ToUri().ToString()
        };

    private static List<FavoriteStation> LoadFavorites(FavoriteStation[] entries)
    {
        string directory = CreateFolder();

        try
        {
            // Save validates the collection. Write the on-disk input directly to exercise recovery during load.
            string path = Path.Combine(directory, "favorites.json");
            string json = JsonSerializer.Serialize(entries, FavoriteStationsJsonContext.Default.FavoriteStationArray);

            File.WriteAllText(path, json);

            return new FavoriteStationStore(path).Load();
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    private static string CreateFolder()
    {
        string folder = Path.Combine(Path.GetTempPath(), $"openwave-desktop-persist-{Guid.NewGuid():N}");

        Directory.CreateDirectory(folder);

        return folder;
    }
}
