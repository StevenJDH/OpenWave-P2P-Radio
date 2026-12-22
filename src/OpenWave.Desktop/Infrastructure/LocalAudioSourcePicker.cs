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

using Avalonia.Platform.Storage;
using OpenWave.Media.Files;
using OpenWave.Media.Playback;

namespace OpenWave.Desktop.Infrastructure;

/// <summary>
/// Shares file and folder picking for Caster recasts and Tuner offline playback.
/// </summary>
internal static class LocalAudioSourcePicker
{
    public static async Task<string?> PickAsync(IStorageProvider storageProvider,
        RecastSourceKind kind, string fileDialogTitle)
    {
        if (kind == RecastSourceKind.Folder)
        {
            var folders = await storageProvider.OpenFolderPickerAsync(new FolderPickerOpenOptions
            {
                Title = "Choose a folder containing audio files",
                AllowMultiple = false
            });

            return folders.Count == 0 ? null : folders[0].TryGetLocalPath();
        }

        IReadOnlyList<string> patterns = kind switch
        {
            RecastSourceKind.SingleAudioFile => AudioInputFormats.InputPatterns,
            RecastSourceKind.M3uPlaylist => new[] { "*.m3u", "*.m3u8" },
            _ => throw new ArgumentOutOfRangeException(nameof(kind))
        };
        var files = await storageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = fileDialogTitle,
            AllowMultiple = false,
            FileTypeFilter = [new FilePickerFileType("Audio source") { Patterns = patterns }]
        });

        return files.Count == 0 ? null : files[0].TryGetLocalPath();
    }
}
