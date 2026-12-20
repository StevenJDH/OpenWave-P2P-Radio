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

using System.Collections.Concurrent;
using System.Diagnostics;
using OpenWave.Audio;
using OpenWave.Audio.Capture;
using OpenWave.Audio.Devices;
using Ownaudio.Core;

namespace OpenWave.Tests.Audio;

/// <summary>
/// Supplies a paced mono signal and captures speaker output without opening real audio devices.
/// </summary>
internal sealed class MemoryAudioBackend : IAudioBackend
{
    private long _lastInput;
    private int _returned;
    private int _played;
    private int _audible;
    private Action? _changed;

    internal IReadOnlyList<AudioInputDevice> Inputs { get; set; } =
        [new("mic", "Microphone", "Memory", true, 48000, 1)];
    internal string? Output { get; set; } = "speakers";
    internal bool FailEnumeration { get; set; }
    internal bool FailDefaults { get; set; }
    internal bool CaptureTone { get; set; } = true;
    internal ConcurrentQueue<Exception> Failures { get; } = new();
    internal List<(bool Capture, int Rate, int Channels, string? Device)> Attempts { get; } = [];
    internal int Stops { get; private set; }
    internal int Returned => Volatile.Read(ref _returned);
    internal int Played => Volatile.Read(ref _played);
    internal int Audible => Volatile.Read(ref _audible);
    internal float[]? LastOutput { get; private set; }
    public int InputChannels => 1;
    public int OutputChannels => 2;

    public Task<IReadOnlyList<AudioInputDevice>> GetInputDevicesAsync(CancellationToken ct)
        => FailEnumeration ? throw new IOException("Cannot enumerate inputs.") : Task.FromResult(Inputs);

    public Task<(string? Input, string? Output)> GetDefaultDeviceIdsAsync(CancellationToken ct)
        => FailDefaults ? throw new IOException("Cannot read defaults.") :
            Task.FromResult<(string?, string?)>((Inputs.FirstOrDefault(input => input.IsDefault)?.DeviceId, Output));

    public IDisposable WatchDefaultOutput(Action changed)
    {
        _changed = changed;

        return new Subscription(() => _changed = null);
    }

    private sealed class Subscription(Action stop) : IDisposable
    {
        public void Dispose() => stop();
    }

    internal void NotifyOutputChange() => _changed?.Invoke();

    public Task StartAsync(AudioConfig config, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        Attempts.Add((config.EnableInput, config.SampleRate, config.Channels,
            config.EnableInput ? config.InputDeviceId : config.OutputDeviceId));

        if (Failures.TryDequeue(out var failure))
        {
            throw failure;
        }

        return Task.CompletedTask;
    }

    public Task StopAsync()
    {
        Stops++;

        return Task.CompletedTask;
    }

    public float[]? Receive(out int count)
    {
        if (!CaptureTone || (_lastInput != 0 && Stopwatch.GetElapsedTime(_lastInput) < TimeSpan.FromMilliseconds(20)))
        {
            count = 0;

            return null;
        }

        _lastInput = Stopwatch.GetTimestamp();
        count = AudioEngine.FrameSamples;

        return Enumerable.Range(0, count).Select(i => 0.4f * MathF.Sin(i * MathF.PI / 48)).ToArray();
    }

    public void ReturnInputBuffer(float[] samples) => Interlocked.Increment(ref _returned);

    public void Send(float[] samples)
    {
        LastOutput = samples;
        Interlocked.Increment(ref _played);

        if (Array.Exists(samples, sample => sample != 0))
        {
            Interlocked.Increment(ref _audible);
        }
    }
}
