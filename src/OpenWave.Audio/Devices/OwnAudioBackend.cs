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
using OpenWave.Audio.Playback;
using Ownaudio.Core;
using OwnaudioNET;
using NativeAudioEngine = Ownaudio.Safe.AudioEngine;

namespace OpenWave.Audio.Devices;

/// <summary>
/// Adapts the shared OwnAudio engine and platform device notifications.
/// </summary>
internal sealed class OwnAudioBackend : IAudioBackend
{
    private static readonly SemaphoreSlim WindowsDevicesLock = new(1, 1);
    private static int _windowsDeviceGeneration;
    private static int _cachedWindowsDeviceGeneration = -1;
    private static (string? Input, string? Output) _windowsDeviceIds;

    public int InputChannels => Math.Max(1, OwnaudioNet.Engine?.ActualInputChannels ?? 1);
    public int OutputChannels => Math.Max(1, OwnaudioNet.Engine?.ActualOutputChannels ?? 2);

    public async Task StartAsync(AudioConfig config, CancellationToken ct)
    {
        await OwnaudioNet.InitializeAsync(config, useMockEngine: false, cancellationToken: ct);
        OwnaudioNet.Start();
    }

    public Task StopAsync()
    {
        // Finish releasing the shared engine even when the session has been cancelled.
        return OwnaudioNet.IsInitialized
            ? OwnaudioNet.ShutdownAsync(CancellationToken.None)
            : Task.CompletedTask;
    }

    public float[]? Receive(out int count) => OwnaudioNet.Receive(out count);

    public void ReturnInputBuffer(float[] samples) => OwnaudioNet.ReturnInputBuffer(samples);

    public void Send(float[] samples) => OwnaudioNet.Send(samples);

    public Task<IReadOnlyList<AudioInputDevice>> GetInputDevicesAsync(CancellationToken ct)
        => Task.Run<IReadOnlyList<AudioInputDevice>>(() =>
        {
            // OwnaudioNet.GetInputDevicesAsync requires an initialized global engine.
            // Query the underlying native device enumerator without starting a stream
            // or interrupting the process-wide playback/capture engine.
            using var enumerator = NativeAudioEngine.Create();

            return enumerator.EnumerateInputDevices()
                .Where(device => device.MaxInputChannels > 0 && !string.IsNullOrWhiteSpace(device.Name))
                .Select(device => new AudioInputDevice(device.Name, device.Name,
                    "RustAudio", device.IsDefaultInput,
                    device.DefaultSampleRate, device.MaxInputChannels))
                .DistinctBy(device => device.DeviceId)
                .ToArray();
        }, ct);

    public IDisposable? WatchDefaultOutput(Action changed)
    {
        if (!OperatingSystem.IsWindows())
        {
            return null;
        }

        return WindowsDefaultOutputWatcher.TryStart(() =>
        {
            Interlocked.Increment(ref _windowsDeviceGeneration);
            changed();
        });
    }

    public Task<(string? Input, string? Output)> GetDefaultDeviceIdsAsync(CancellationToken ct)
        => OperatingSystem.IsWindows()
            ? GetWindowsDefaultDeviceIdsAsync(ct)
            : Task.FromResult<(string? Input, string? Output)>(default);

    private static async Task<(string? Input, string? Output)> GetWindowsDefaultDeviceIdsAsync(CancellationToken ct)
    {
        await WindowsDevicesLock.WaitAsync(ct);

        try
        {
            // Repeated WASAPI default-device activation can fail with RPC_E_CHANGED_MODE.
            // Cache the generation from before enumeration so a device change during
            // enumeration forces a refresh on the next lookup.
            var generation = Volatile.Read(ref _windowsDeviceGeneration);

            if (_cachedWindowsDeviceGeneration != generation)
            {
                _windowsDeviceIds = await Task.Run(EnumerateWindowsDefaultDeviceIds, ct);
                _cachedWindowsDeviceGeneration = generation;
            }

            return _windowsDeviceIds;
        }
        finally
        {
            WindowsDevicesLock.Release();
        }
    }

    // Only enumerate while the shared native engine is stopped.
    private static (string? Input, string? Output) EnumerateWindowsDefaultDeviceIds()
    {
        using var enumerator = NativeAudioEngine.Create();
        string? input = enumerator.EnumerateInputDevices()
            .FirstOrDefault(device => device.IsDefaultInput)?.Name;
        string? output = enumerator.EnumerateOutputDevices()
            .FirstOrDefault(device => device.IsDefaultOutput)?.Name;

        return (input, output);
    }
}
