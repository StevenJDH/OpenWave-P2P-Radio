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

namespace OpenWave.Audio.Capture;

/// <summary>
/// A recording input exposed by the active cross-platform audio backend.
/// </summary>
public sealed record AudioInputDevice(string DeviceId, string Name, string EngineName, bool IsDefault,
    int PreferredSampleRate = 0, int MaxInputChannels = 0);

/// <summary>
/// Resolves a saved input device without assuming that its OS ID is still available.
/// </summary>
public static class AudioInputDeviceSelection
{
    public static string? Resolve(string? preferredId, IReadOnlyList<AudioInputDevice> devices)
    {
        ArgumentNullException.ThrowIfNull(devices);

        if (string.IsNullOrWhiteSpace(preferredId))
        {
            return null;
        }

        foreach (var device in devices)
        {
            if (string.Equals(device.DeviceId, preferredId, StringComparison.Ordinal))
            {
                return device.DeviceId;
            }
        }

        return null;
    }
}
