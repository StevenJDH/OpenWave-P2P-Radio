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
/// A bounded PCM clock bridge. Input is application-facing mono FLOAT frames, and
/// output is 960 signed PCM frames on the fixed Opus 48-kHz clock.
/// </summary>
public sealed class ClockedCaptureBuffer
{
    private const int OutputRate = 48_000;
    private const int Capacity = OutputRate * 4;
    private readonly float[] _ring = new float[Capacity];
    private readonly Lock _gate = new();
    private readonly bool _compensateClockDrift;
    private int _head;
    private int _count;
    private double _position;
    private double _inputRate;
    private bool _primed;
    private bool _everPrimed;
    private long _underrunFrames;
    private long _droppedSamples;

    public ClockedCaptureBuffer(double inputRate = OutputRate, bool compensateClockDrift = false)
    {
        _compensateClockDrift = compensateClockDrift;
        SetInputRate(inputRate);
    }

    public double InputRate
    {
        get
        {
            lock (_gate)
            {
                return _inputRate;
            }
        }
    }

    public long UnderrunFrames
    {
        get
        {
            lock (_gate)
            {
                return _underrunFrames;
            }
        }
    }

    public long DroppedSamples
    {
        get
        {
            lock (_gate)
            {
                return _droppedSamples;
            }
        }
    }

    public double BufferedMilliseconds
    {
        get
        {
            lock (_gate)
            {
                return _count * 1_000d / _inputRate;
            }
        }
    }

    public void SetInputRate(double rate)
    {
        if (!double.IsFinite(rate) || rate is < 8_000 or > 192_000)
        {
            throw new ArgumentOutOfRangeException(nameof(rate));
        }

        lock (_gate)
        {
            _inputRate = rate;
        }
    }

    public void Reset()
    {
        lock (_gate)
        {
            _count = 0;
            _head = 0;
            _position = 0;
            _primed = false;
            _everPrimed = false;
        }
    }

    public void Push(ReadOnlySpan<float> mono)
    {
        lock (_gate)
        {
            foreach (var sample in mono)
            {
                if (_count == Capacity)
                {
                    DropOldest(1);
                }

                _ring[(_head + _count) % Capacity] = Math.Clamp(sample, -1f, 1f);
                _count++;
            }

            TrimExcessLatency();
        }
    }

    public bool ReadFrame(Span<short> result)
    {
        ArgumentOutOfRangeException.ThrowIfNotEqual(result.Length, AudioEngine.FrameSamples);

        lock (_gate)
        {
            var warmup = Math.Clamp((int)(_inputRate * 0.08), 480, 16_000);

            if (!_primed && _count < warmup)
            {
                return Unavailable(result);
            }

            var ratio = EffectiveRatio();
            var last = _position + ((result.Length - 1) * ratio);
            var required = (int)Math.Floor(last) + 1;

            if (_count < required)
            {
                _primed = false;

                return Unavailable(result);
            }

            _primed = true;
            _everPrimed = true;
            Render(result, ratio);

            return true;
        }
    }

    private bool Unavailable(Span<short> result)
    {
        result.Clear();

        if (_everPrimed)
        {
            _underrunFrames++;
        }

        return false;
    }

    private double EffectiveRatio()
    {
        var ratio = _inputRate / OutputRate;

        if (!_compensateClockDrift)
        {
            return ratio;
        }

        // Small clock-drift correction only. It must not turn a channel-layout mistake
        // into a 2x resampling operation. Keep the correction inaudible (< 0.3%).
        var target = _inputRate * 0.10;
        var correction = Math.Clamp((_count - target) / (_inputRate * 10), -0.003, 0.003);

        return ratio * (1 + correction);
    }

    private void Render(Span<short> result, double ratio)
    {
        var start = _position;

        for (var index = 0; index < result.Length; index++)
        {
            var position = start + (index * ratio);
            var firstIndex = (int)position;
            var fraction = (float)(position - firstIndex);
            var first = _ring[(_head + firstIndex) % Capacity];
            var nextIndex = Math.Min(firstIndex + 1, _count - 1);
            var next = _ring[(_head + nextIndex) % Capacity];
            var sample = first + ((next - first) * fraction);

            result[index] = (short)Math.Clamp(MathF.Round(sample * 32767f), short.MinValue, short.MaxValue);
        }

        var advanced = start + (result.Length * ratio);
        var consumed = Math.Min((int)advanced, _count);

        Discard(consumed);
        _position = advanced - consumed;
    }

    private void TrimExcessLatency()
    {
        if (!_compensateClockDrift || !_everPrimed)
        {
            return;
        }

        var maximum = (int)(_inputRate * 0.50);

        if (_count <= maximum)
        {
            return;
        }

        var target = (int)(_inputRate * 0.20);

        DropOldest(_count - target);
    }

    private void DropOldest(int count)
    {
        Discard(count);
        _position = Math.Max(0, _position - count);
        _droppedSamples += count;
    }

    private void Discard(int count)
    {
        if (count <= 0)
        {
            return;
        }

        _head = (_head + count) % Capacity;
        _count -= count;
    }
}
