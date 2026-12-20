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

using OpenWave.Audio.Capture;
using Ownaudio.Core;

namespace OpenWave.Audio.Devices;

/// <summary>
/// Device operations for a single capture or playback session.
/// </summary>
internal interface IAudioBackend
{
    int InputChannels { get; }
    int OutputChannels { get; }
    Task<IReadOnlyList<AudioInputDevice>> GetInputDevicesAsync(CancellationToken ct);
    Task<(string? Input, string? Output)> GetDefaultDeviceIdsAsync(CancellationToken ct);
    IDisposable? WatchDefaultOutput(Action changed);
    Task StartAsync(AudioConfig config, CancellationToken ct);
    Task StopAsync();
    float[]? Receive(out int count);
    void ReturnInputBuffer(float[] samples);
    void Send(float[] samples);
}
