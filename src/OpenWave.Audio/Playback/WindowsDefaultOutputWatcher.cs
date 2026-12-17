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

using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Runtime.InteropServices.Marshalling;
using System.Runtime.Versioning;

namespace OpenWave.Audio.Playback;

/// <summary>
/// Windows Core Audio default-render-endpoint notifications. COM calls run on a
/// dedicated MTA thread. The callback only signals the playback loop and never
/// calls into OwnAudioSharp or blocks a native notification thread.
/// </summary>
[SupportedOSPlatform("windows")]
internal sealed partial class WindowsDefaultOutputWatcher : IDisposable
{
    private static readonly Guid EnumeratorClassId = new("BCDE0395-E52F-467C-8E3D-C4579291692E");
    private static readonly Guid EnumeratorInterfaceId = new("A95664D2-9614-4F35-A746-DE8DB63617E6");
    private readonly ManualResetEventSlim _stop = new(false);
    private readonly Thread _thread;
    private readonly Action _changed;
    private int _disposed;

    private WindowsDefaultOutputWatcher(Action changed)
    {
        _changed = changed;
        _thread = new Thread(Listen)
        {
            IsBackground = true,
            Name = "OpenWave Windows audio endpoint notifications"
        };
        _thread.Start();
    }

    public static WindowsDefaultOutputWatcher? TryStart(Action changed)
    {
        if (!OperatingSystem.IsWindows())
        {
            return null;
        }

        try
        {
            return new WindowsDefaultOutputWatcher(changed);
        }
        catch (Exception error)
        {
            Trace.TraceWarning($"Windows output notifications unavailable: {error.Message}");

            return null;
        }
    }

    private void Listen()
    {
        var hr = CoInitializeEx(nint.Zero, 0); // COINIT_MULTITHREADED

        if (hr < 0)
        {
            Trace.TraceWarning($"Windows audio notification COM initialization failed: 0x{hr:X8}");

            return;
        }

        try
        {
            var classId = EnumeratorClassId;
            var interfaceId = EnumeratorInterfaceId;

            Marshal.ThrowExceptionForHR(CoCreateInstance(in classId, nint.Zero, 1,
                in interfaceId, out var pointer)); // CLSCTX_INPROC_SERVER

            try
            {
                var wrappers = new StrategyBasedComWrappers();
                var enumerator = (IWindowsDeviceEnumerator)wrappers.GetOrCreateObjectForComInstance(
                    pointer, CreateObjectFlags.None);
                var listener = new WindowsNotificationClient(_changed);

                enumerator.RegisterEndpointNotificationCallback(listener);

                try
                {
                    _stop.Wait();
                }
                finally
                {
                    enumerator.UnregisterEndpointNotificationCallback(listener);
                }

                GC.KeepAlive(enumerator);
                GC.KeepAlive(listener);
            }
            finally
            {
                Marshal.Release(pointer);
            }
        }
        catch (Exception error)
        {
            Trace.TraceWarning($"Windows output notifications unavailable: {error.Message}");
        }
        finally
        {
            CoUninitialize();
        }
    }

    public void Dispose()
    {
        if (Interlocked.Exchange(ref _disposed, 1) != 0)
        {
            return;
        }

        _stop.Set();

        // A notification source must not keep a background thread alive after playback.
        if (_thread.Join(TimeSpan.FromSeconds(2)))
        {
            _stop.Dispose();
        }
    }

    [LibraryImport("ole32.dll")]
    private static partial int CoInitializeEx(nint reserved, uint coInit);

    [LibraryImport("ole32.dll")]
    private static partial void CoUninitialize();

    [LibraryImport("ole32.dll")]
    private static partial int CoCreateInstance(in Guid classId, nint outer, uint context,
        in Guid interfaceId, out nint instance);
}

[GeneratedComInterface]
[Guid("A95664D2-9614-4F35-A746-DE8DB63617E6")]
internal partial interface IWindowsDeviceEnumerator
{
    // These first three slots are required to preserve the native COM vtable order.
    void EnumAudioEndpoints(int flow, uint stateMask, out nint devices);
    void GetDefaultAudioEndpoint(int flow, int role, out nint device);
    void GetDevice(nint id, out nint device);
    void RegisterEndpointNotificationCallback(IWindowsNotificationClient listener);
    void UnregisterEndpointNotificationCallback(IWindowsNotificationClient listener);
}

[GeneratedComInterface]
[Guid("7991EEC9-7E89-4D85-8390-6C703CEC60C0")]
internal partial interface IWindowsNotificationClient
{
    void OnDeviceStateChanged(nint deviceId, uint newState);
    void OnDeviceAdded(nint deviceId);
    void OnDeviceRemoved(nint deviceId);
    void OnDefaultDeviceChanged(int flow, int role, nint deviceId);
    void OnPropertyValueChanged(nint deviceId, WindowsPropertyKey propertyKey);
}

[GeneratedComClass]
internal partial class WindowsNotificationClient(Action changed) : IWindowsNotificationClient
{
    public void OnDeviceStateChanged(nint deviceId, uint newState)
    {
        // Only default-device changes are relevant.
    }

    public void OnDeviceAdded(nint deviceId)
    {
        // Only default-device changes are relevant.
    }

    public void OnDeviceRemoved(nint deviceId)
    {
        // Only default-device changes are relevant.
    }

    public void OnDefaultDeviceChanged(int flow, int role, nint deviceId)
    {
        // eRender = 0, eConsole = 0, and eMultimedia = 1. One user selection can
        // generate multiple role notifications. The playback loop coalesces them.
        if (flow == 0 && role is 0 or 1)
        {
            changed();
        }
    }

    public void OnPropertyValueChanged(nint deviceId, WindowsPropertyKey propertyKey)
    {
        // Only default-device changes are relevant.
    }
}

// PROPERTYKEY is passed by value. Preserve its layout on x86 as well as x64/ARM64.
[StructLayout(LayoutKind.Sequential)]
internal readonly struct WindowsPropertyKey
{
    private readonly Guid _formatId;
    private readonly uint _propertyId;
}
