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

namespace OpenWave.Desktop.Playback;

/// <summary>
/// Represents what a listener can truthfully report. Receipt of a valid packet is
/// distinct from the playout loop having supplied decoded PCM to the audio engine.
/// </summary>
public enum PlaybackHealth
{
    Disconnected,
    WaitingForFirstFrame,
    Buffering,
    Playing,
    Stalled
}

public static class PlaybackHealthEvaluator
{
    private static readonly long FreshnessTicks = TimeSpan.FromSeconds(3).Ticks;

    public static PlaybackHealth Evaluate(bool connected, long verifiedFrames,
        long lastVerifiedTicks, long lastPlayoutTicks, long nowUtcTicks)
    {
        if (!connected)
        {
            return PlaybackHealth.Disconnected;
        }

        if (verifiedFrames == 0)
        {
            return PlaybackHealth.WaitingForFirstFrame;
        }

        if (!IsRecent(lastVerifiedTicks, nowUtcTicks))
        {
            return PlaybackHealth.Stalled;
        }

        return IsRecent(lastPlayoutTicks, nowUtcTicks)
            ? PlaybackHealth.Playing : PlaybackHealth.Buffering;
    }

    private static bool IsRecent(long ticks, long nowTicks)
        => ticks > 0 && nowTicks >= ticks && nowTicks - ticks <= FreshnessTicks;
}
