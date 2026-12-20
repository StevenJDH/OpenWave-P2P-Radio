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

using Xunit;
using OpenWave.Audio.Capture;

namespace OpenWave.Tests.Audio;

public sealed class AudioInputDeviceSelectionTests
{
    private static readonly AudioInputDevice[] Devices =
    [
        new("default-id", "Built-in microphone", "Wasapi", true),
        new("usb-123", "USB audio interface", "Wasapi", false)
    ];

    [Fact]
    public void NoPreferenceUsesSystemDefault()
    {
        Assert.Null(AudioInputDeviceSelection.Resolve(null, Devices));
        Assert.Null(AudioInputDeviceSelection.Resolve("", Devices));
    }

    [Fact]
    public void ExplicitDeviceIsResolvedByStableId()
    {
        Assert.Equal("usb-123", AudioInputDeviceSelection.Resolve("usb-123", Devices));
    }

    [Fact]
    public void MissingSavedDeviceFallsBackToSystemDefault()
    {
        Assert.Null(AudioInputDeviceSelection.Resolve("unplugged-device", Devices));
        Assert.Null(AudioInputDeviceSelection.Resolve("usb-123", []));
    }

    [Fact]
    public void AReconnectedDeviceRestoresTheSavedChoice()
    {
        string savedId = "usb-123";

        Assert.Null(AudioInputDeviceSelection.Resolve(savedId, []));
        Assert.Equal(savedId, AudioInputDeviceSelection.Resolve(savedId, Devices));
    }

    [Fact]
    public void DeviceIdsAreCaseSensitive()
    {
        Assert.Null(AudioInputDeviceSelection.Resolve("USB-123", Devices));
    }
}
