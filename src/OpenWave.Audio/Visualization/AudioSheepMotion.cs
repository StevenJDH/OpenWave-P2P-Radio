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

namespace OpenWave.Audio.Visualization;

/// <summary>
/// Converts playback analysis into smooth, playful movement for the sheep scene.
/// This state is visual only. It never modifies or delays audio playback.
/// </summary>
public sealed class AudioSheepMotion
{
    // Keep this period in sync with cloud wrapping in the scene renderer.
    public const float CloudLoopDistance = 1.40f;

    private const int FrequencyBandCount = 32;
    private const float MaxJumpHeight = 36f;

    private int _frame;
    private int _framesSinceBeat = 100;
    private float _prevBass;
    private float _bass;
    private float _midrange;
    private float _treble;
    private float _activity;
    private float _cloudOffset;

    // Spring & velocity state for snappy beat-driven movement.
    private float _jumpY;
    private float _jumpVelocity;
    private float _squash;
    private float _headAngle;
    private float _earFlap;
    private float _bodyLean;
    private int _danceDirection = 1;

    public SheepScenePose Pose { get; private set; }

    /// <summary>
    /// Advances the sheep once per rendered audio frame.
    /// </summary>
    public void Advance(ReadOnlySpan<float> bands, ReadOnlySpan<float> envelope)
    {
        if (bands.Length != FrequencyBandCount)
        {
            throw new ArgumentException("Expected 32 frequency bands.", nameof(bands));
        }

        var rawBass = Average(bands[..6]);
        var rawMid = Average(bands[6..18]);
        var rawTreble = Average(bands[18..]);
        var loudness = Average(envelope);

        _bass = Smooth(_bass, rawBass, 0.35f);
        _midrange = Smooth(_midrange, rawMid, 0.25f);
        _treble = Smooth(_treble, rawTreble, 0.28f);

        // Track overall musical presence so slow/quiet passages still drive gentle swaying.
        var energy = MathF.Max(loudness, MathF.Max(rawBass, (rawMid + rawTreble) * 0.5f));

        _activity = energy > _activity
            ? Smooth(_activity, energy, 0.30f)
            : _activity * 0.96f;

        _frame++;
        _framesSinceBeat++;
        // A fixed step avoids changing cloud speed with the volume of the music.
        _cloudOffset = (_cloudOffset + 0.0013f) % CloudLoopDistance;

        // 1. Detect punchy bass onset, and only hop when grounded so she never double-jumps into the sky.
        var bassDelta = rawBass - _prevBass;

        _prevBass = rawBass;

        var isGrounded = _jumpY <= 0.1f && _jumpVelocity <= 0f;

        if (rawBass > 0.22f && bassDelta > 0.08f && _framesSinceBeat >= 7)
        {
            _framesSinceBeat = 0;
            _danceDirection *= -1; // Alternate lean left/right on every beat.
            _earFlap = 16f + (rawTreble * 18f);

            if (isGrounded)
            {
                _jumpVelocity = 6.5f + (rawBass * 8.5f);
            }
        }

        // 2. Gravity, ceiling clamp, and landing squash physics.
        if (_jumpY > 0f || _jumpVelocity > 0f)
        {
            _jumpY = Math.Min(MaxJumpHeight, _jumpY + _jumpVelocity);
            _jumpVelocity -= 1.85f; // Crisp gravity so hops land cleanly before the next beat.

            if (_jumpY <= 0f)
            {
                _jumpY = 0f;
                _jumpVelocity = 0f;
                _squash = Math.Clamp(_bass * 0.16f, 0.04f, 0.16f); // Landing squish.
            }
        }

        // Decay squash and ear flap.
        _squash *= 0.72f;
        _earFlap *= 0.82f;

        // Smoothly crossfade from beat-snapped leaning to a continuous slow-song sway.
        var slowBlend = Math.Clamp((_framesSinceBeat - 12f) / 18f, 0f, 1f);
        var slowBodySway = MathF.Sin(_frame * 0.11f) * Math.Clamp(_activity * 1.4f, 0f, 1f) * 13f;
        var beatBodyLean = _danceDirection * (6f + _bass * 14f);
        var targetLean = (beatBodyLean * (1f - slowBlend)) + (slowBodySway * slowBlend);

        _bodyLean = Smooth(_bodyLean, targetLean, 0.18f);

        // Blend beat head-tilt with a gentle lag-behind head rock during slow sections.
        var slowHeadTilt = MathF.Sin((_frame * 0.11f) - 0.5f) * Math.Clamp(_activity * 1.4f, 0f, 1f) * 9f;
        var beatHeadAngle = (_danceDirection * (8f + _midrange * 16f))
                            + (MathF.Sin(_frame * 0.28f) * _midrange * 7f);
        var targetHeadAngle = (beatHeadAngle * (1f - slowBlend)) + (slowHeadTilt * slowBlend);

        _headAngle = Smooth(_headAngle, targetHeadAngle, 0.22f);

        var airborne = _jumpY > 1.5f;
        var kneeBend = airborne ? 0f : (_squash * 75f) + (_bass * 5f);
        var bounce = _jumpY - (_squash * 28f) + (MathF.Abs(MathF.Sin(_frame * 0.11f)) * slowBlend * _activity * 2.2f);

        // Continuous side-to-side head slide + vertical up-and-down nod.
        var headSway = (_bodyLean * 0.65f) + (MathF.Sin(_frame * 0.34f) * (_midrange * 10f + _bass * 3f));
        var headDip = (_squash * 22f)
                      + (MathF.Max(0f, -MathF.Sin((_frame * 0.22f) - 0.7f)) * (4f + _midrange * 12f + _bass * 4f));
        var tuftSwing = (MathF.Sin(_frame * 0.35f) * ((2.5f * Math.Clamp(_activity * 2f, 0f, 1f)) + (_treble * 7f))) - (_headAngle * 0.25f);

        Pose = new SheepScenePose
        {
            Bounce = bounce,
            HeadSway = headSway,
            HeadDip = headDip,
            KneeBend = kneeBend,
            LegSway = _bodyLean,
            TuftSwing = tuftSwing,
            CloudOffset = _cloudOffset,
            BodySway = _bodyLean,
            FastPace = _framesSinceBeat < 14,
            Airborne = airborne,
            HeadAngle = _headAngle,
            EarFlap = _earFlap,
            Squash = _squash
        };
    }

    /// <summary>
    /// Restores the still scene between playback sessions.
    /// </summary>
    public void Reset()
    {
        _frame = 0;
        _framesSinceBeat = 100;
        _prevBass = 0f;
        _bass = 0f;
        _midrange = 0f;
        _treble = 0f;
        _activity = 0f;
        _cloudOffset = 0f;
        _jumpY = 0f;
        _jumpVelocity = 0f;
        _squash = 0f;
        _headAngle = 0f;
        _earFlap = 0f;
        _bodyLean = 0f;
        _danceDirection = 1;
        Pose = default;
    }

    private static float Smooth(float current, float target, float amount)
        => current + (target - current) * amount;

    private static float Average(ReadOnlySpan<float> values)
    {
        if (values.IsEmpty)
        {
            return 0f;
        }

        var sum = 0f;

        foreach (var value in values)
        {
            sum += float.IsFinite(value) ? Math.Clamp(value, 0f, 1f) : 0f;
        }

        return sum / values.Length;
    }
}

/// <summary>
/// Offsets in illustration coordinates for the current audio-driven pose.
/// </summary>
public readonly record struct SheepScenePose
{
    public required float Bounce { get; init; }
    public required float HeadSway { get; init; }
    public required float HeadDip { get; init; }
    public required float KneeBend { get; init; }
    public required float LegSway { get; init; }
    public required float TuftSwing { get; init; }
    public required float CloudOffset { get; init; }
    public required float BodySway { get; init; }
    public required bool FastPace { get; init; }
    public required bool Airborne { get; init; }
    public float HeadAngle { get; init; }
    public float EarFlap { get; init; }
    public float Squash { get; init; }
}
