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
/// Resolves the application-facing capture buffer width separately from the number of
/// physical microphone inputs. OwnAudioSharp may open a stereo device for a mono request.
/// </summary>
public sealed class CaptureChannelLayout
{
    private readonly int _requestedChannels;
    private readonly int _physicalChannels;
    private readonly int _sampleRate;

    public CaptureChannelLayout(int requestedChannels, int physicalChannels, int sampleRate)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(requestedChannels, 1);
        ArgumentOutOfRangeException.ThrowIfLessThan(physicalChannels, 1);
        ArgumentOutOfRangeException.ThrowIfLessThan(sampleRate, 8_000);
        _requestedChannels = requestedChannels;
        _physicalChannels = physicalChannels;
        _sampleRate = sampleRate;
        BufferChannels = requestedChannels;
    }

    public int BufferChannels { get; private set; }

    /// <summary>
    /// Use the requested stream width unless sample arrival rate convincingly shows that
    /// Receive() is returning interleaved physical channels instead. A real 44.1-kHz
    /// mono stream must not be mistaken for stereo.
    /// </summary>
    public bool Observe(double rawSamplesPerSecond)
    {
        if (!double.IsFinite(rawSamplesPerSecond) || rawSamplesPerSecond <= 0)
        {
            return false;
        }

        var width = BufferChannels;
        var physicalRate = rawSamplesPerSecond / _physicalChannels;
        var requestedRate = rawSamplesPerSecond / _requestedChannels;
        var physicalFits = RelativeError(physicalRate) < 0.12;
        var requestedFits = RelativeError(requestedRate) < 0.12;

        if (_physicalChannels != _requestedChannels && physicalFits && !requestedFits)
        {
            width = _physicalChannels;
        }
        else if (requestedFits && !physicalFits)
        {
            width = _requestedChannels;
        }

        if (width == BufferChannels)
        {
            return false;
        }

        BufferChannels = width;

        return true;
    }

    private double RelativeError(double rate) => Math.Abs(rate - _sampleRate) / _sampleRate;
}
