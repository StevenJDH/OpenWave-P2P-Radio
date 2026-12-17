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

using Concentus;
using Concentus.Enums;

namespace OpenWave.Media;

/// <summary>
/// One stateful 48-kHz mono Opus encoder per originating stream without an audio device.
/// </summary>
public sealed class OpusFrameEncoder : IDisposable
{
    public const int SampleRate = 48_000;
    public const int FrameSamples = 960;
    private readonly IOpusEncoder _encoder = OpusCodecFactory.CreateEncoder(
        SampleRate, 1, OpusApplication.OPUS_APPLICATION_AUDIO);

    public OpusFrameEncoder() => _encoder.Bitrate = 48_000;

    public byte[] Encode(short[] mono)
    {
        ArgumentOutOfRangeException.ThrowIfNotEqual(mono.Length, FrameSamples);

        var buffer = new byte[1000];
        var written = _encoder.Encode(mono.AsSpan(), FrameSamples, buffer.AsSpan(), buffer.Length);

        return buffer[..written];
    }

    public void Dispose() => _encoder.Dispose();
}
