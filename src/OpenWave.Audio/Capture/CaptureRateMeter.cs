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
/// Measures PCM frames arriving per wall-clock second, not packet rate.
/// </summary>
public sealed class CaptureRateMeter
{
    private long _samples;
    private TimeSpan _elapsed;

    public double? Observe(int frames, TimeSpan elapsed)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(frames);
        ArgumentOutOfRangeException.ThrowIfLessThan(elapsed, TimeSpan.Zero);
        _samples += frames;
        _elapsed += elapsed;

        if (_elapsed < TimeSpan.FromSeconds(3))
        {
            return null;
        }

        var rate = _samples / _elapsed.TotalSeconds;

        _samples = 0;
        _elapsed = TimeSpan.Zero;

        // This is a *sample* throughput, not a per-channel frame rate. A stereo
        // 192-kHz capture can return 384,000 float samples/sec before downmix.
        return rate is >= 8_000 and <= 192_000 * 16 ? rate : null;
    }
}
