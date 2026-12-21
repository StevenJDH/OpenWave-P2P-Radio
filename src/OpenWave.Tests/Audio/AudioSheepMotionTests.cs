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


// Ignore Spelling: Midrange

using OpenWave.Audio.Visualization;
using Xunit;

namespace OpenWave.Tests.Audio;

public sealed class AudioSheepMotionTests
{
    [Fact]
    public void SilenceStillAdvancesTheClouds()
    {
        var motion = new AudioSheepMotion();

        motion.Advance(new float[32], []);

        Assert.True(motion.Pose.CloudOffset > 0f);
        Assert.Equal(0f, motion.Pose.HeadSway);
        Assert.Equal(0f, motion.Pose.TuftSwing);
        Assert.Equal(0f, motion.Pose.Bounce);
    }

    [Fact]
    public void CloudsDriftAtConstantSpeedAndWrapWithoutAJump()
    {
        var motion = new AudioSheepMotion();
        var bands = new float[32];

        float[] loud = [1f];
        float[] silent = [];
        var previous = motion.Pose.CloudOffset;
        var sawWrap = false;

        // Alternate loud and quiet frames across multiple complete cloud loops.
        for (var frame = 0; frame < 2500; frame++)
        {
            motion.Advance(bands, frame % 2 == 0 ? loud : silent);

            var current = motion.Pose.CloudOffset;
            var movement = current - previous;

            if (movement < 0f)
            {
                movement += AudioSheepMotion.CloudLoopDistance;
                sawWrap = true;
            }

            Assert.InRange(movement, 0.00125f, 0.00135f);
            previous = current;
        }

        Assert.True(sawWrap);
    }

    [Fact]
    public void BassOnsetRaisesSheepAndFlapsEars()
    {
        var motion = new AudioSheepMotion();
        var bands = new float[32];

        Array.Fill(bands, 1f, 0, 6);
        motion.Advance(bands, []);

        Assert.True(motion.Pose.Bounce > 0f);
        Assert.True(motion.Pose.Airborne);
        Assert.True(motion.Pose.EarFlap > 0f);
        Assert.True(float.IsFinite(motion.Pose.HeadSway));
    }

    [Fact]
    public void MidrangeMovesHeadAndTrebleMovesTuft()
    {
        var motion = new AudioSheepMotion();
        var bands = new float[32];

        Array.Fill(bands, 1f, 6, 26);
        motion.Advance(bands, []);

        Assert.NotEqual(0f, motion.Pose.HeadSway);
        Assert.NotEqual(0f, motion.Pose.HeadAngle);
        Assert.NotEqual(0f, motion.Pose.TuftSwing);
    }

    [Fact]
    public void ResetClearsThePreviousAudioPose()
    {
        var motion = new AudioSheepMotion();
        var bands = new float[32];

        Array.Fill(bands, 1f);
        motion.Advance(bands, [0.7f]);

        motion.Reset();

        Assert.Equal(default(SheepScenePose), motion.Pose);
    }

    [Fact]
    public void NonFiniteInputsProduceFiniteMovement()
    {
        var motion = new AudioSheepMotion();
        var bands = new float[32];

        bands[0] = float.NaN;
        bands[8] = float.PositiveInfinity;
        bands[20] = float.NegativeInfinity;
        motion.Advance(bands, [float.NaN, float.PositiveInfinity]);

        Assert.True(float.IsFinite(motion.Pose.Bounce));
        Assert.True(float.IsFinite(motion.Pose.HeadSway));
        Assert.True(float.IsFinite(motion.Pose.HeadDip));
        Assert.True(float.IsFinite(motion.Pose.KneeBend));
        Assert.True(float.IsFinite(motion.Pose.LegSway));
        Assert.True(float.IsFinite(motion.Pose.TuftSwing));
        Assert.True(float.IsFinite(motion.Pose.CloudOffset));
        Assert.True(float.IsFinite(motion.Pose.BodySway));
        Assert.True(float.IsFinite(motion.Pose.HeadAngle));
        Assert.True(float.IsFinite(motion.Pose.EarFlap));
        Assert.True(float.IsFinite(motion.Pose.Squash));
        Assert.False(motion.Pose.Airborne);
    }

    [Fact]
    public void LandingFromAHopCompressesWoolAndBendsKnees()
    {
        var motion = new AudioSheepMotion();
        var bands = new float[32];

        Array.Fill(bands, 1f, 0, 6);

        var sawAirborne = false;
        var sawLandingSquash = false;

        for (var frame = 0; frame < 40; frame++)
        {
            if (frame > 0)
            {
                Array.Clear(bands);
            }

            motion.Advance(bands, []);

            if (motion.Pose.Airborne)
            {
                sawAirborne = true;
                Assert.Equal(0f, motion.Pose.KneeBend);
            }
            else if (sawAirborne && motion.Pose.Squash > 0f)
            {
                sawLandingSquash = true;
                Assert.True(motion.Pose.KneeBend > 0f);
            }
        }

        Assert.True(sawAirborne);
        Assert.True(sawLandingSquash);
    }

    [Fact]
    public void RepeatedRapidBeatsNeverDoubleJumpOutOfFrame()
    {
        var motion = new AudioSheepMotion();
        var bands = new float[32];

        for (var frame = 0; frame < 180; frame++)
        {
            Array.Clear(bands);

            if (frame % 7 == 0)
            {
                Array.Fill(bands, 1f, 0, 6);
            }

            motion.Advance(bands, [1f]);
            Assert.InRange(motion.Pose.Bounce, -10f, 36f);
        }
    }

    [Fact]
    public void ConsecutiveBeatsAlternateLeanDirectionAndKeepLegsAttachedToBody()
    {
        var motion = new AudioSheepMotion();
        var bands = new float[32];

        Array.Fill(bands, 1f, 0, 6);
        motion.Advance(bands, []);

        var firstSway = motion.Pose.LegSway;

        Assert.Equal(motion.Pose.BodySway, motion.Pose.LegSway);

        // Wait for the hop to land and trigger a second beat.
        for (var frame = 0; frame < 15; frame++)
        {
            Array.Clear(bands);
            motion.Advance(bands, []);
        }

        Array.Fill(bands, 1f, 0, 6);

        for (var frame = 0; frame < 6; frame++)
        {
            motion.Advance(bands, []);
        }

        Assert.True(firstSway * motion.Pose.LegSway < 0f);
        Assert.Equal(motion.Pose.BodySway, motion.Pose.LegSway);
    }

    [Fact]
    public void SlowPassagesWithoutBeatsStillSwaySmoothly()
    {
        var motion = new AudioSheepMotion();
        var bands = new float[32];

        // Steady midrange/envelope without sharp bass transients.
        Array.Fill(bands, 0.35f, 8, 16);

        var sawLeftLean = false;
        var sawRightLean = false;

        for (var frame = 0; frame < 100; frame++)
        {
            motion.Advance(bands, [0.5f]);
            Assert.False(motion.Pose.FastPace);
            sawLeftLean |= motion.Pose.BodySway < -1f;
            sawRightLean |= motion.Pose.BodySway > 1f;
        }

        Assert.True(sawLeftLean);
        Assert.True(sawRightLean);
    }

    [Fact]
    public void RapidEnergyPeaksTriggerFastPaceAndRepeatedHops()
    {
        var motion = new AudioSheepMotion();
        var bands = new float[32];
        var hopCount = 0;

        for (var frame = 0; frame < 120; frame++)
        {
            bands.AsSpan().Clear();

            if (frame % 12 == 0)
            {
                Array.Fill(bands, 1f, 0, 6);
            }

            motion.Advance(bands, []);

            if (motion.Pose.Airborne)
            {
                hopCount++;
            }
        }

        Assert.True(motion.Pose.FastPace);
        Assert.True(hopCount >= 8);
    }

    [Fact]
    public void WidelySpacedEnergyPeaksReturnToSlowPaceBetweenBeats()
    {
        var motion = new AudioSheepMotion();
        var bands = new float[32];
        var sawSlowPaceBetweenBeats = false;

        for (var frame = 0; frame < 90; frame++)
        {
            bands.AsSpan().Clear();

            if (frame % 35 == 0)
            {
                Array.Fill(bands, 1f, 0, 6);
            }

            motion.Advance(bands, []);

            if (frame % 35 >= 15)
            {
                sawSlowPaceBetweenBeats |= !motion.Pose.FastPace;
            }
        }

        Assert.True(sawSlowPaceBetweenBeats);
    }

    [Fact]
    public void HorizontalHeadMovementChangesDirectionFrequently()
    {
        var motion = new AudioSheepMotion();
        var bands = new float[32];

        Array.Fill(bands, 1f, 8, 12);

        var reversals = 0;
        var previous = 0f;

        for (var frame = 0; frame < 38; frame++)
        {
            motion.Advance(bands, []);

            var current = motion.Pose.HeadSway;

            if (current * previous < 0f)
            {
                reversals++;
            }

            previous = current;
        }

        Assert.True(reversals >= 3);
    }

    [Fact]
    public void IncorrectBandCountThrows()
    {
        var motion = new AudioSheepMotion();

        Assert.Throws<ArgumentException>(() => motion.Advance(new float[8], []));
    }
}
