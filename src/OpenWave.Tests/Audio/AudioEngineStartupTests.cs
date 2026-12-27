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

using OpenWave.Audio;
using Xunit;

namespace OpenWave.Tests.Audio;

public sealed class AudioEngineStartupTests
{
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task CancelledStartupSkipsDeviceSelectionAndPlayback(bool capture)
    {
        await using var engine = new AudioEngine();
        var ct = new CancellationToken(canceled: true);

        var error = await Assert.ThrowsAnyAsync<OperationCanceledException>(
            () => engine.StartAsync(capture, inputDeviceId: "unavailable-input", ct: ct));

        Assert.Equal(ct, error.CancellationToken);
        Assert.False(engine.InputDeviceFallbackUsed);
        Assert.False(engine.PlaybackAvailable);
    }
}
