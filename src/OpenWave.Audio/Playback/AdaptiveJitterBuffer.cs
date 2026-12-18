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

using OpenWave.Protocol.Wire;

namespace OpenWave.Audio.Playback;

public enum PlayoutKind
{
    Buffering, Frame, Conceal
}

public readonly record struct PlayoutResult(PlayoutKind Kind, AudioFrame Frame);

/// <summary>
/// 20-ms reordered frames with bounded latency and automatic reprime after starvation.
/// </summary>
public sealed class AdaptiveJitterBuffer(int initialFrames = 6)
{
    private const int MaxFrames = 64;
    private readonly Dictionary<uint, AudioFrame> _frames = [];
    private readonly Lock _gate = new();
    private uint _next;
    private int _target = Math.Clamp(initialFrames, 3, 12);
    private int _quiet;
    private int _lossRun;
    private bool _started;
    private bool _playing;

    public int TargetFrames
    {
        get
        {
            lock (_gate)
            {
                return _target;
            }
        }
    }

    public int BufferedFrames
    {
        get
        {
            lock (_gate)
            {
                return _frames.Count;
            }
        }
    }

    public long MissingFrames { get; private set; }
    public long DroppedFrames { get; private set; }

    public void Push(AudioFrame frame)
    {
        lock (_gate)
        {
            if (!_started)
            {
                _started = true;
                _next = frame.Sequence;
            }

            var distance = unchecked((int)(frame.Sequence - _next));

            if (distance >= MaxFrames)
            {
                _frames.Clear();
                _next = frame.Sequence;
                _playing = false;
                distance = 0;
            }

            if (distance < 0 || _frames.Count >= MaxFrames)
            {
                DroppedFrames++;

                return;
            }

            if (!_frames.TryAdd(frame.Sequence, frame))
            {
                DroppedFrames++;
            }

            if (!_playing && _frames.Count >= _target)
            {
                _playing = true;
            }
        }
    }

    public PlayoutResult Take()
    {
        lock (_gate)
        {
            if (!_playing)
            {
                return new PlayoutResult(PlayoutKind.Buffering, default);
            }

            var sequence = _next++;

            if (_frames.Remove(sequence, out var frame))
            {
                OnSuccessfulFrame();

                return new PlayoutResult(PlayoutKind.Frame, frame);
            }

            MissingFrames++;
            _quiet = 0;
            _lossRun++;
            _target = Math.Min(12, _target + 1);

            if (_lossRun >= 12)
            {
                ResetAfterStarvation();
            }

            return new PlayoutResult(PlayoutKind.Conceal, default);
        }
    }

    public void Reset()
    {
        lock (_gate)
        {
            _frames.Clear();
            _started = false;
            _playing = false;
            _lossRun = 0;
            _quiet = 0;
        }
    }

    private void OnSuccessfulFrame()
    {
        _lossRun = 0;

        if (++_quiet < 300)
        {
            return;
        }

        _quiet = 0;
        _target = Math.Max(3, _target - 1);
    }

    private void ResetAfterStarvation()
    {
        _frames.Clear();
        _started = false;
        _playing = false;
        _lossRun = 0;
    }
}
