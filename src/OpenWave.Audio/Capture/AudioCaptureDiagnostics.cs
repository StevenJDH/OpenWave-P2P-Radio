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


// Ignore Spelling: Underrun

namespace OpenWave.Audio.Capture;

/// <summary>
/// All rates are measured at the application-facing capture boundary.
/// </summary>
public sealed record AudioCaptureDiagnostics
{
    public required double RawSamplesPerSecond { get; init; }
    public required double SourceRateHz { get; init; }
    public required int BufferChannels { get; init; }
    public required int DeviceChannels { get; init; }
    public required double InputRmsDb { get; init; }
    public required float MicrophoneGain { get; init; }
    public required long UnderrunFrames { get; init; }
    public required long DroppedSamples { get; init; }
    public required double BufferedMilliseconds { get; init; }
}

public sealed record CaptureFormatSnapshot(
    double RawSamplesPerSecond,
    double SourceRateHz,
    int BufferChannels,
    int DeviceChannels);
