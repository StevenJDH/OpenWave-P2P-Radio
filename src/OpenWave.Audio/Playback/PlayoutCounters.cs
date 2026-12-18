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


// Ignore Spelling: Playout

namespace OpenWave.Audio.Playback;

/// <summary>
/// Frame-level playout statistics for one Tuner session.
/// </summary>
/// <remarks>
/// Values count PCM frames submitted to the audio output, not verified packets
/// or samples proven to have been heard by a physical speaker.
/// </remarks>
public readonly record struct PlayoutCounts(long PlayedFrames, long ConcealedFrames)
{
    public long TotalFrames => PlayedFrames + ConcealedFrames;
}

/// <summary>
/// Thread-safe counters. Prebuffering does not count as playback.
/// </summary>
public sealed class PlayoutCounters
{
    private long _played;
    private long _concealed;

    public void Record(PlayoutKind kind)
    {
        switch (kind)
        {
            case PlayoutKind.Frame:
                Interlocked.Increment(ref _played);
                break;
            case PlayoutKind.Conceal:
                Interlocked.Increment(ref _concealed);
                break;
        }
    }

    public PlayoutCounts Snapshot()
        => new(Interlocked.Read(ref _played), Interlocked.Read(ref _concealed));

    public void Reset()
    {
        Interlocked.Exchange(ref _played, 0);
        Interlocked.Exchange(ref _concealed, 0);
    }
}
