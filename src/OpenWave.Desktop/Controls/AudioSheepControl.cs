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

using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using OpenWave.Audio.Visualization;

namespace OpenWave.Desktop.Controls;

/// <summary>
/// Draws a simple retro cartoon sheep on a blue-sky and green-field background.
/// Sheep proportions come from the provided SVG reference and are lightly animated.
/// </summary>
public sealed class AudioSheepControl : Control
{
    private static readonly IBrush SkyBrush = new LinearGradientBrush
    {
        StartPoint = new RelativePoint(0, 0, RelativeUnit.Relative),
        EndPoint = new RelativePoint(0, 1, RelativeUnit.Relative),
        GradientStops =
        {
            new GradientStop(Color.Parse("#7184EC"), 0d),
            new GradientStop(Color.Parse("#294AEC"), 0.63d),
            new GradientStop(Color.Parse("#0638EF"), 1d)
        }
    };

    private static readonly IBrush GrassBrush = new SolidColorBrush(Color.Parse("#42D83B"));
    private static readonly IPen GrassStemPen = new Pen(
        new SolidColorBrush(Color.Parse("#27A821")), 2.6d)
    {
        LineCap = PenLineCap.Round
    };
    private static readonly StreamGeometry GrassTuftRightGeometry = StreamGeometry.Parse(
        "M 0 0 Q -5 -8 -9 -12 M 0 0 Q 1 -10 3 -16 M 0 0 Q 6 -7 11 -10");
    private static readonly StreamGeometry GrassTuftLeftGeometry = StreamGeometry.Parse(
        "M 0 0 Q -6 -7 -11 -11 M 0 0 Q -1 -11 -4 -17 M 0 0 Q 5 -8 9 -13");
    private static readonly (double X, double Y, double Scale, bool LeanLeft)[] GrassTufts =
    [
        (115d, 312d, 0.7d, false),
        (275d, 304d, 0.65d, true),
        (560d, 318d, 0.72d, false),
        (710d, 308d, 0.68d, true),
        (65d, 368d, 0.88d, true),
        (215d, 354d, 0.85d, false),
        (350d, 382d, 0.9d, true),
        (635d, 362d, 0.86d, false),
        (755d, 392d, 0.92d, true),
        (145d, 445d, 1.12d, false),
        (310d, 468d, 1.18d, true),
        (495d, 435d, 1.05d, false),
        (610d, 475d, 1.2d, true),
        (725d, 448d, 1.1d, false),
    ];
    private static readonly IBrush WoolBrush = new RadialGradientBrush
    {
        Center = new RelativePoint(0.44d, 0.38d, RelativeUnit.Relative),
        GradientOrigin = new RelativePoint(0.44d, 0.38d, RelativeUnit.Relative),
        RadiusX = new RelativeScalar(0.58d, RelativeUnit.Relative),
        RadiusY = new RelativeScalar(0.58d, RelativeUnit.Relative),
        GradientStops =
        {
            new GradientStop(Color.Parse("#FFA6EC"), 0d),
            new GradientStop(Color.Parse("#FF85E4"), 0.65d),
            new GradientStop(Color.Parse("#E664CA"), 1d)
        }
    };
    private static readonly IBrush SunglassesBrush = new SolidColorBrush(Color.Parse("#8C8C8C"));
    private static readonly IBrush LensReflectionBrush = new SolidColorBrush(Color.FromArgb(115, 255, 255, 255));
    private static readonly IBrush TuftBrush = new SolidColorBrush(Color.Parse("#39E65B"));
    private static readonly IBrush CloudBrush = new SolidColorBrush(Color.Parse("#F8F8F1"));
    private static readonly IBrush EarringBrush = new LinearGradientBrush
    {
        StartPoint = new RelativePoint(0d, 0d, RelativeUnit.Relative),
        EndPoint = new RelativePoint(1d, 1d, RelativeUnit.Relative),
        GradientStops =
        {
            new GradientStop(Color.Parse("#FFF099"), 0d),
            new GradientStop(Color.Parse("#E6B800"), 0.45d),
            new GradientStop(Color.Parse("#997A00"), 1d)
        }
    };
    private static readonly IBrush BellBrush = new SolidColorBrush(Color.Parse("#997A00"));
    private static readonly IBrush NoseBrush = new SolidColorBrush(Color.Parse("#6E4735"));
    private static readonly IBrush NoseHighlightBrush = new SolidColorBrush(Color.Parse("#8F5E48"));
    private static readonly IBrush NostrilBrush = new SolidColorBrush(Color.Parse("#1F110B"));
    private static readonly IBrush CurlShadowBrush = new SolidColorBrush(Color.Parse("#D957BD"));
    private static readonly IBrush CurlHighlightBrush = new SolidColorBrush(Color.Parse("#FFBDF2"));

    private static readonly StreamGeometry TailGeometry = StreamGeometry.Parse(
        "M 594 218 C 608 206, 628 210, 632 224 C 648 228, 650 248, 636 256 C 640 272, 622 282, 608 272 C 596 278, 584 268, 588 256 C 582 242, 584 226, 594 218 Z");
    private static readonly StreamGeometry TailCreasesGeometry = StreamGeometry.Parse(
        "M 632 224 Q 625 227 621 230 M 636 256 Q 629 253 624 250 M 608 272 Q 608 265 609 260");
    private static readonly StreamGeometry WoolShadowCurlsGeometry = StreamGeometry.Parse(
        "M 412 172 C 425 156, 452 158, 458 175 C 462 187, 448 195, 438 187 M 482 178 C 498 164, 524 168, 528 186 C 531 198, 516 205, 507 196 M 388 222 C 402 206, 428 208, 434 225 C 438 237, 424 245, 414 237 M 454 216 C 470 200, 498 202, 504 220 C 508 232, 493 241, 483 232 M 520 226 C 535 212, 558 216, 562 232 C 565 243, 552 250, 543 242 M 418 268 C 434 252, 460 254, 466 271 C 470 283, 456 291, 446 283 M 488 265 C 504 250, 530 253, 535 270 C 538 281, 524 289, 515 281");
    private static readonly StreamGeometry WoolInkCurlsGeometry = StreamGeometry.Parse(
        "M 410 169 C 423 153, 450 155, 456 172 C 460 184, 446 192, 436 184 M 480 175 C 496 161, 522 165, 526 183 C 529 195, 514 202, 505 193 M 386 219 C 400 203, 426 205, 432 222 C 436 234, 422 242, 412 234 M 452 213 C 468 197, 496 199, 502 217 C 506 229, 491 238, 481 229 M 518 223 C 533 209, 556 213, 560 229 C 563 240, 550 247, 541 239 M 416 265 C 432 249, 458 251, 464 268 C 468 280, 454 288, 444 280 M 486 262 C 502 247, 528 250, 533 267 C 536 278, 522 286, 513 278");
    private static readonly StreamGeometry WoolHighlightsGeometry = StreamGeometry.Parse(
        "M 418 164 C 428 157, 442 158, 449 165 M 460 208 C 472 201, 488 202, 495 210 M 424 260 C 435 253, 450 254, 457 262");
    private static readonly StreamGeometry LeftLensReflectionsGeometry = StreamGeometry.Parse(
        "M 274 180 L 284 180 L 268 223 L 258 223 Z M 288 180 L 292 180 L 276 223 L 272 223 Z");
    private static readonly StreamGeometry RightLensReflectionsGeometry = StreamGeometry.Parse(
        "M 317 180 L 327 180 L 311 223 L 301 223 Z M 331 180 L 335 180 L 319 223 L 315 223 Z");
    private static readonly StreamGeometry NosePadGeometry = StreamGeometry.Parse(
        "M -14 -4 C -14 -11, -3 -11, 0 -7 C 3 -11, 14 -11, 14 -4 C 14 2, 6 7, 0 9 C -6 7, -14 2, -14 -4 Z");
    private static readonly StreamGeometry NoseRimGeometry = StreamGeometry.Parse(
        "M -11 -6.5 C -8 -9.5, -3 -9.5, -1 -7.5 M 1 -7.5 C 3 -9.5, 8 -9.5, 11 -6.5");
    private static readonly StreamGeometry NoseMouthGeometry = StreamGeometry.Parse(
        "M 0 8.5 L 0 15 M -8 17 Q 0 13 8 17");
    private readonly AudioSheepMotion _motion = new();

    public AudioSheepControl() => ClipToBounds = true;

    public void SetAudio(ReadOnlySpan<float> frequencyBands, ReadOnlySpan<float> envelope)
    {
        _motion.Advance(frequencyBands, envelope);
        InvalidateVisual();
    }

    public void Clear()
    {
        _motion.Reset();
        InvalidateVisual();
    }

    public override void Render(DrawingContext context)
    {
        base.Render(context);

        var bounds = new Rect(0d, 0d, Bounds.Width, Bounds.Height);

        if (bounds.Width <= 0d || bounds.Height <= 0d)
        {
            return;
        }

        DrawLandscape(context, bounds);

        var layout = SheepLayout.Create(bounds);

        // Keep the feet anchored to the ground while the body leans over them.
        DrawLegs(context, layout);

        using (context.PushTransform(Matrix.CreateTranslation(_motion.Pose.BodySway * layout.Scale, 0d)))
        {
            DrawWool(context, layout);
            DrawHead(context, layout);
        }
    }

    private void DrawLandscape(DrawingContext context, Rect bounds)
    {
        var horizon = bounds.Y + bounds.Height * 0.57d;

        context.FillRectangle(SkyBrush, new Rect(bounds.X, bounds.Y, bounds.Width, horizon - bounds.Y));
        context.FillRectangle(GrassBrush, new Rect(bounds.X, horizon, bounds.Width, bounds.Bottom - horizon));
        DrawGrassTufts(context, bounds);

        DrawCloudBand(context, bounds);
        DrawFence(context, bounds);
    }

    private static void DrawGrassTufts(DrawingContext context, Rect bounds)
    {
        // Map each SVG anchor to the scene without stretching the grass paths.
        // The Tuner panel is much wider than the SVG's original 800 x 500 canvas.
        var horizontalScale = bounds.Width / 800d;
        var verticalScale = bounds.Height / 500d;
        // Keep the exact tuft shape, but render it slightly smaller overall.
        var tuftScale = Math.Min(horizontalScale, verticalScale * 2.8d) * 0.9d;
        var horizon = bounds.Y + bounds.Height * 0.57d;

        foreach (var tuft in GrassTufts)
        {
            var scale = tuftScale * tuft.Scale;
            var x = bounds.X + tuft.X * horizontalScale;
            var y = bounds.Y + tuft.Y * verticalScale;

            // The tallest SVG blade rises 17 units above the anchor.
            // Keep the tufts fully on the floor in shallow visualizer panels.
            y = Math.Max(y, horizon + 17d * scale + 1d);

            using (context.PushTransform(
                Matrix.CreateScale(scale, scale) * Matrix.CreateTranslation(x, y)))
            {
                context.DrawGeometry(null, GrassStemPen,
                    tuft.LeanLeft ? GrassTuftLeftGeometry : GrassTuftRightGeometry);
            }
        }
    }

    private void DrawCloudBand(DrawingContext context, Rect bounds)
    {
        var drift = _motion.Pose.CloudOffset;

        // All clouds share the exact CloudLoopDistance period so wrapping at 1.40f is 100% seamless.
        DrawMovingCloud(context, bounds, 0.18d, 0.22d, 0.105d, drift);
        DrawMovingCloud(context, bounds, 0.42d, 0.15d, 0.115d, drift);
        DrawMovingCloud(context, bounds, 0.82d, 0.08d, 0.125d, drift);
        DrawMovingCloud(context, bounds, 1.18d, 0.19d, 0.095d, drift);
    }

    private static void DrawMovingCloud(DrawingContext context, Rect bounds, double startXRatio, double yRatio,
        double widthRatio, float drift)
    {
        var loop = AudioSheepMotion.CloudLoopDistance;
        var wrapped = startXRatio - drift;

        while (wrapped < -0.20d)
        {
            wrapped += loop;
        }

        var x = bounds.X + bounds.Width * wrapped;
        var y = bounds.Y + bounds.Height * yRatio;

        var maxWidth = Math.Max(12d, bounds.Height * 0.32d);
        var width = Math.Min(maxWidth, Math.Max(24d, bounds.Width * widthRatio));

        DrawCloud(context, x, y, width);
    }

    private static void DrawCloud(DrawingContext context, double x, double y, double width)
    {
        if (width <= 1d)
        {
            return;
        }

        // Stepped horizontal cloud slats with wispy wind streaks.
        var height = width * 0.25d;
        var rowH = height / 6d;
        var cornerRadius = (float)Math.Max(0d, rowH * 0.45d);

        void Slat(double leftRatio, double widthRatio, int row)
        {
            var rect = new Rect(
                x + width * leftRatio,
                y + row * rowH,
                Math.Max(0d, width * widthRatio),
                rowH + 0.6d);

            context.FillRectangle(CloudBrush, rect, cornerRadius);
        }

        // Top puff
        Slat(0.32d, 0.34d, 0);
        // Upper body with left/right wisps.
        Slat(0.14d, 0.66d, 1);
        // Wide wind-streaked middle.
        Slat(0.04d, 0.92d, 2);
        Slat(0.00d, 1.00d, 3);
        // Lower body.
        Slat(0.12d, 0.74d, 4);
        // Bottom belly puff.
        Slat(0.28d, 0.36d, 5);
    }

    private static void DrawFence(DrawingContext context, Rect bounds)
    {
        var scale = Math.Min(bounds.Height / 320d, bounds.Width / 640d);
        var originX = bounds.X + Math.Min(25d * scale, bounds.Width * 0.025d);
        // Anchored directly to the sky/grass horizon line (0.57).
        var horizonY = bounds.Y + bounds.Height * 0.57d;
        var outline = new Pen(Brushes.Black, Math.Max(1.6d, 2.2d * scale))
        {
            LineJoin = PenLineJoin.Miter
        };

        Point P(double x, double y) => new(originX + x * scale, horizonY + y * scale);

        // Three vertical posts receding in perspective (back-to-front).
        // Back post sits cleanly against the blue sky with its base on the horizon line.
        context.DrawRectangle(Brushes.White, outline,
            new Rect(P(102d, -54d), P(109d, 2d)));
        // Middle post spans across the horizon line.
        context.DrawRectangle(Brushes.White, outline,
            new Rect(P(60d, -31d), P(68.5d, 45d)));
        // Front post extends lowest into the foreground grass.
        context.DrawRectangle(Brushes.White, outline,
            new Rect(P(16d, -6d), P(26d, 92d)));

        // Top rail ends slightly higher near the top of the back post (-47 to -39).
        DrawFenceRail(context, outline,
            P(-10d, 22d), P(119d, -47d), P(119d, -39d), P(-10d, 32d));
        // Bottom rail tapers upward to create strong perspective depth.
        DrawFenceRail(context, outline,
            P(-10d, 60d), P(119d, -27d), P(119d, -19d), P(-10d, 70d));
    }

    private static void DrawFenceRail(DrawingContext context, Pen outline,
        Point topLeft, Point topRight, Point bottomRight, Point bottomLeft)
    {
        var rail = new StreamGeometry();

        using (var path = rail.Open())
        {
            path.BeginFigure(topLeft, true);
            path.LineTo(topRight);
            path.LineTo(bottomRight);
            path.LineTo(bottomLeft);
            path.EndFigure(true);
        }

        context.DrawGeometry(Brushes.White, outline, rail);
    }

    private void DrawLegs(DrawingContext context, SheepLayout layout)
    {
        var pose = _motion.Pose;
        var rise = pose.Bounce;
        var bend = pose.KneeBend;
        var lean = pose.LegSway;
        var pen = new Pen(Brushes.Black, 9d * layout.Scale / 1.8d)
        {
            LineCap = PenLineCap.Round,
            LineJoin = PenLineJoin.Round
        };

        // Planted feet do not slide. Only during the airborne hop do they leave the ground.
        var footY = pose.Airborne ? 420d - Math.Max(0d, rise) : 420d;

        DrawLeg(context, pen, layout.Point(395d + lean, 310d - rise), layout.Point(392d, footY), bend * layout.Scale);
        DrawLeg(context, pen, layout.Point(417d + lean, 315d - rise), layout.Point(417d, footY), bend * layout.Scale);
        DrawLeg(context, pen, layout.Point(505d + lean, 315d - rise), layout.Point(502d, footY), bend * layout.Scale);
        DrawLeg(context, pen, layout.Point(528d + lean, 305d - rise), layout.Point(528d, footY), bend * layout.Scale);
    }

    private static void DrawLeg(DrawingContext context, Pen pen, Point hip, Point foot, double kneeBend)
    {
        if (kneeBend <= 0d)
        {
            // A straight leg can lean either way around its fixed foot.
            context.DrawLine(pen, hip, foot);

            return;
        }

        // Only the pre-jump crouch bends the knee, always toward the sheep's head (left).
        var knee = new Point(Math.Min(hip.X, foot.X) - kneeBend,
            hip.Y + (foot.Y - hip.Y) * 0.52d);

        context.DrawLine(pen, hip, knee);
        context.DrawLine(pen, knee, foot);
    }

    private void DrawWool(DrawingContext context, SheepLayout layout)
    {
        var squash = _motion.Pose.Squash;
        var stretch = _motion.Pose.Airborne ? 0.05f : 0f;
        var scaleX = 1d + squash - (stretch * 0.5d);
        var scaleY = 1d - squash + stretch;
        var pivot = layout.Point(465d, 320d - _motion.Pose.Bounce);

        using (context.PushTransform(
            Matrix.CreateTranslation(-pivot.X, -pivot.Y) *
            Matrix.CreateScale(scaleX, scaleY) *
            Matrix.CreateTranslation(pivot.X, pivot.Y)))
        {
            // The tail shares the existing body sway, hop and squash transforms.
            DrawTail(context, layout, _motion.Pose.Bounce);

            var body = CreateWoolGeometry(layout, _motion.Pose.Bounce);

            context.DrawGeometry(WoolBrush, new Pen(Brushes.Black, 5d * layout.Scale / 1.8d)
            {
                LineJoin = PenLineJoin.Round
            }, body);

            DrawWoolCreases(context, layout, _motion.Pose.Bounce);
            DrawInnerWoolCurls(context, layout, _motion.Pose.Bounce);
        }
    }

    private static DrawingContext.PushedState PushSheepCoordinates(
        DrawingContext context, SheepLayout layout, double xOffset, double yOffset)
        => context.PushTransform(
            Matrix.CreateScale(layout.Scale, layout.Scale) *
            Matrix.CreateTranslation(layout.OriginX + xOffset * layout.Scale,
                layout.OriginY + yOffset * layout.Scale));

    private static void DrawTail(DrawingContext context, SheepLayout layout, float bounce)
    {
        using (PushSheepCoordinates(context, layout, 0d, -bounce))
        {
            context.DrawGeometry(WoolBrush, new Pen(Brushes.Black, 5d)
            {
                LineJoin = PenLineJoin.Round
            }, TailGeometry);
            context.DrawGeometry(null, new Pen(Brushes.Black, 4d)
            {
                LineCap = PenLineCap.Round
            }, TailCreasesGeometry);
        }
    }

    private static void DrawInnerWoolCurls(DrawingContext context, SheepLayout layout, float bounce)
    {
        // Keep every curl attached to the existing bouncing and squashing wool body.
        using (PushSheepCoordinates(context, layout, 0d, -bounce))
        {
            context.DrawGeometry(null, new Pen(CurlShadowBrush, 5.5d)
            {
                LineCap = PenLineCap.Round
            }, WoolShadowCurlsGeometry);
            context.DrawGeometry(null, new Pen(Brushes.Black, 3.8d)
            {
                LineCap = PenLineCap.Round
            }, WoolInkCurlsGeometry);
            context.DrawGeometry(null, new Pen(CurlHighlightBrush, 2.6d)
            {
                LineCap = PenLineCap.Round
            }, WoolHighlightsGeometry);
        }
    }

    private static StreamGeometry CreateWoolGeometry(SheepLayout layout, float bounce)
    {
        var geometry = new StreamGeometry();
        using var path = geometry.Open();

        path.BeginFigure(layout.Point(350d, 130d - bounce), true);
        path.CubicBezierTo(layout.Point(365d, 118d - bounce), layout.Point(385d, 118d - bounce), layout.Point(398d, 128d - bounce));
        path.CubicBezierTo(layout.Point(405d, 105d - bounce), layout.Point(435d, 100d - bounce), layout.Point(448d, 118d - bounce));
        path.CubicBezierTo(layout.Point(460d, 100d - bounce), layout.Point(490d, 105d - bounce), layout.Point(495d, 125d - bounce));
        path.CubicBezierTo(layout.Point(512d, 110d - bounce), layout.Point(540d, 120d - bounce), layout.Point(538d, 142d - bounce));
        path.CubicBezierTo(layout.Point(560d, 135d - bounce), layout.Point(582d, 155d - bounce), layout.Point(572d, 175d - bounce));
        path.CubicBezierTo(layout.Point(595d, 178d - bounce), layout.Point(608d, 202d - bounce), layout.Point(592d, 218d - bounce));
        path.CubicBezierTo(layout.Point(612d, 230d - bounce), layout.Point(610d, 258d - bounce), layout.Point(588d, 266d - bounce));
        path.CubicBezierTo(layout.Point(598d, 288d - bounce), layout.Point(575d, 312d - bounce), layout.Point(555d, 302d - bounce));
        path.CubicBezierTo(layout.Point(552d, 325d - bounce), layout.Point(522d, 332d - bounce), layout.Point(505d, 315d - bounce));
        path.CubicBezierTo(layout.Point(492d, 338d - bounce), layout.Point(458d, 338d - bounce), layout.Point(446d, 318d - bounce));
        path.CubicBezierTo(layout.Point(432d, 336d - bounce), layout.Point(402d, 332d - bounce), layout.Point(396d, 312d - bounce));
        path.CubicBezierTo(layout.Point(375d, 325d - bounce), layout.Point(350d, 308d - bounce), layout.Point(355d, 288d - bounce));
        path.CubicBezierTo(layout.Point(332d, 290d - bounce), layout.Point(320d, 265d - bounce), layout.Point(336d, 248d - bounce));
        path.CubicBezierTo(layout.Point(320d, 230d - bounce), layout.Point(325d, 190d - bounce), layout.Point(350d, 130d - bounce));
        path.EndFigure(true);

        return geometry;
    }

    private static void DrawWoolCreases(DrawingContext context, SheepLayout layout, float bounce)
    {
        var pen = new Pen(Brushes.Black, 4.5d * layout.Scale / 1.8d)
        {
            LineCap = PenLineCap.Round
        };

        DrawQuadratic(context, pen, layout.Point(398d, 128d - bounce),
            layout.Point(395d, 138d - bounce), layout.Point(396d, 144d - bounce));
        DrawQuadratic(context, pen, layout.Point(448d, 118d - bounce),
            layout.Point(445d, 128d - bounce), layout.Point(446d, 134d - bounce));
        DrawQuadratic(context, pen, layout.Point(495d, 125d - bounce),
            layout.Point(490d, 134d - bounce), layout.Point(489d, 140d - bounce));
        DrawQuadratic(context, pen, layout.Point(538d, 142d - bounce),
            layout.Point(531d, 150d - bounce), layout.Point(528d, 155d - bounce));
        DrawQuadratic(context, pen, layout.Point(572d, 175d - bounce),
            layout.Point(564d, 179d - bounce), layout.Point(558d, 182d - bounce));
        DrawQuadratic(context, pen, layout.Point(592d, 218d - bounce),
            layout.Point(584d, 218d - bounce), layout.Point(578d, 217d - bounce));
        DrawQuadratic(context, pen, layout.Point(588d, 266d - bounce),
            layout.Point(580d, 262d - bounce), layout.Point(575d, 258d - bounce));
        DrawQuadratic(context, pen, layout.Point(555d, 302d - bounce),
            layout.Point(550d, 294d - bounce), layout.Point(548d, 288d - bounce));
        DrawQuadratic(context, pen, layout.Point(505d, 315d - bounce),
            layout.Point(504d, 305d - bounce), layout.Point(504d, 298d - bounce));
        DrawQuadratic(context, pen, layout.Point(446d, 318d - bounce),
            layout.Point(446d, 308d - bounce), layout.Point(447d, 301d - bounce));
        DrawQuadratic(context, pen, layout.Point(396d, 312d - bounce),
            layout.Point(397d, 303d - bounce), layout.Point(398d, 297d - bounce));
        DrawQuadratic(context, pen, layout.Point(355d, 288d - bounce),
            layout.Point(358d, 279d - bounce), layout.Point(361d, 273d - bounce));
    }

    private void DrawHead(DrawingContext context, SheepLayout layout)
    {
        var dx = _motion.Pose.HeadSway * 1.1d;
        var dy = -_motion.Pose.Bounce + _motion.Pose.HeadDip;
        var pivot = layout.Point(320d + dx, 235d + dy);
        var angleRad = _motion.Pose.HeadAngle * Math.PI / 180d;

        using (context.PushTransform(
        Matrix.CreateTranslation(-pivot.X, -pivot.Y) *
        Matrix.CreateRotation(angleRad) *
        Matrix.CreateTranslation(pivot.X, pivot.Y)))
        {
            DrawHeadAndEars(context, layout, dx, dy, _motion.Pose.EarFlap);
            DrawMohawk(context, layout, dx, dy);
            DrawSunglasses(context, layout, dx, dy);
            DrawNose(context, layout, dx, dy);
        }
    }

    private static void DrawHeadAndEars(DrawingContext context, SheepLayout layout, double dx, double dy, float earFlap)
    {
        var flapRad = earFlap * Math.PI / 180d;
        var leftEarPivot = layout.Point(290d + dx, 148d + dy);

        // Rotate the left ear and its dangling gold earring together so the bell kicks outward.
        using (context.PushTransform(
        Matrix.CreateTranslation(-leftEarPivot.X, -leftEarPivot.Y) *
        Matrix.CreateRotation(flapRad) *
        Matrix.CreateTranslation(leftEarPivot.X, leftEarPivot.Y)))
        {
            var leftEar = new StreamGeometry();

            using (var path = leftEar.Open())
            {
                path.BeginFigure(layout.Point(285d + dx, 135d + dy), true);
                path.CubicBezierTo(
                    layout.Point(245d + dx, 150d + dy),
                    layout.Point(210d + dx, 175d + dy),
                    layout.Point(215d + dx, 186d + dy));
                path.CubicBezierTo(
                    layout.Point(222d + dx, 195d + dy),
                    layout.Point(260d + dx, 175d + dy),
                    layout.Point(295d + dx, 162d + dy));
                path.EndFigure(true);
            }

            context.DrawGeometry(Brushes.Black, null, leftEar);
            DrawEarring(context, layout, dx, dy);
        }

        var rightEarPivot = layout.Point(338d + dx, 148d + dy);

        using (context.PushTransform(
        Matrix.CreateTranslation(-rightEarPivot.X, -rightEarPivot.Y) *
        Matrix.CreateRotation(-flapRad) *
        Matrix.CreateTranslation(rightEarPivot.X, rightEarPivot.Y)))
        {
            var rightEar = new StreamGeometry();

            using (var path = rightEar.Open())
            {
                path.BeginFigure(layout.Point(340d + dx, 130d + dy), true);
                path.CubicBezierTo(
                    layout.Point(375d + dx, 165d + dy),
                    layout.Point(420d + dx, 235d + dy),
                    layout.Point(412d + dx, 246d + dy));
                path.CubicBezierTo(
                    layout.Point(402d + dx, 254d + dy),
                    layout.Point(365d + dx, 205d + dy),
                    layout.Point(335d + dx, 165d + dy));
                path.EndFigure(true);
            }

            context.DrawGeometry(Brushes.Black, null, rightEar);
        }

        using (context.PushTransform(Matrix.CreateRotation(11d * Math.PI / 180d,
        layout.Point(305d + dx, 212d + dy))))
        {
            var head = layout.Rectangle(247d + dx, 120d + dy, 116d, 184d);

            context.DrawEllipse(Brushes.Black, null, head);
        }
    }

    private void DrawMohawk(DrawingContext context, SheepLayout layout, double dx, double dy)
    {
        var sway = _motion.Pose.TuftSwing;
        var mohawk = new StreamGeometry();
        using var path = mohawk.Open();

        path.BeginFigure(layout.Point(305d + dx, 148d + dy), true);
        path.CubicBezierTo(
            layout.Point(295d + dx + sway, 125d + dy),
            layout.Point(292d + dx + sway, 95d + dy),
            layout.Point(296d + dx + sway, 72d + dy));
        path.LineTo(layout.Point(301d + dx + sway, 98d + dy));
        path.LineTo(layout.Point(307d + dx + sway, 48d + dy));
        path.LineTo(layout.Point(311d + dx + sway, 108d + dy));
        path.LineTo(layout.Point(322d + dx + sway, 86d + dy));
        path.CubicBezierTo(
            layout.Point(322d + dx + sway, 105d + dy),
            layout.Point(321d + dx + sway, 125d + dy),
            layout.Point(318d + dx + sway, 145d + dy));
        path.CubicBezierTo(layout.Point(312d + dx, 142d + dy), layout.Point(308d + dx, 143d + dy), layout.Point(305d + dx, 148d + dy));
        path.EndFigure(true);
        context.DrawGeometry(TuftBrush, new Pen(Brushes.Black, 3d * layout.Scale / 1.8d), mohawk);
    }

    private static void DrawSunglasses(DrawingContext context, SheepLayout layout, double dx, double dy)
    {
        var frame = layout.Rectangle(253d + dx, 176d + dy, 106d, 7.5d);

        context.FillRectangle(SunglassesBrush, frame);

        var leftLens = new StreamGeometry();

        using (var path = leftLens.Open())
        {
            path.BeginFigure(layout.Point(265d + dx, 183d + dy), true);
            path.LineTo(layout.Point(304d + dx, 183d + dy));
            path.CubicBezierTo(layout.Point(305d + dx, 205d + dy), layout.Point(296d + dx, 220d + dy), layout.Point(284d + dx, 220d + dy));
            path.CubicBezierTo(layout.Point(272d + dx, 220d + dy), layout.Point(264d + dx, 205d + dy), layout.Point(265d + dx, 183d + dy));
            path.EndFigure(true);
        }

        context.DrawGeometry(SunglassesBrush, null, leftLens);
        DrawLensReflections(context, layout, dx, dy, leftLens, LeftLensReflectionsGeometry);

        var rightLens = new StreamGeometry();

        using (var path = rightLens.Open())
        {
            path.BeginFigure(layout.Point(308d + dx, 183d + dy), true);
            path.LineTo(layout.Point(347d + dx, 183d + dy));
            path.CubicBezierTo(layout.Point(348d + dx, 205d + dy), layout.Point(339d + dx, 220d + dy), layout.Point(327d + dx, 220d + dy));
            path.CubicBezierTo(layout.Point(315d + dx, 220d + dy), layout.Point(307d + dx, 205d + dy), layout.Point(308d + dx, 183d + dy));
            path.EndFigure(true);
        }

        context.DrawGeometry(SunglassesBrush, null, rightLens);
        DrawLensReflections(context, layout, dx, dy, rightLens, RightLensReflectionsGeometry);
    }

    private static void DrawLensReflections(DrawingContext context, SheepLayout layout,
        double dx, double dy, StreamGeometry lens, StreamGeometry reflections)
    {
        // The SVG reflections are clipped to the lenses, so they cannot spill onto the head.
        using (context.PushGeometryClip(lens))
        {
            using (PushSheepCoordinates(context, layout, dx, dy))
            {
                context.DrawGeometry(LensReflectionBrush, null, reflections);
            }
        }
    }

    private static void DrawNose(DrawingContext context, SheepLayout layout, double dx, double dy)
    {
        // The 11-degree SVG nose rotation follows the existing animated head pivot.
        using (context.PushTransform(
            Matrix.CreateRotation(11d * Math.PI / 180d) *
            Matrix.CreateScale(layout.Scale, layout.Scale) *
            Matrix.CreateTranslation(layout.OriginX + (296d + dx) * layout.Scale,
                layout.OriginY + (264d + dy) * layout.Scale)))
        {
            context.DrawGeometry(NoseBrush, null, NosePadGeometry);
            context.DrawGeometry(null, new Pen(NoseHighlightBrush, 1.6d)
            {
                LineCap = PenLineCap.Round
            }, NoseRimGeometry);

            using (context.PushTransform(Matrix.CreateRotation(-22d * Math.PI / 180d,
                new Point(-6.5d, -2.5d))))
            {
                context.DrawEllipse(NostrilBrush, null, new Rect(-9.7d, -4.3d, 6.4d, 3.6d));
            }

            using (context.PushTransform(Matrix.CreateRotation(22d * Math.PI / 180d,
                new Point(6.5d, -2.5d))))
            {
                context.DrawEllipse(NostrilBrush, null, new Rect(3.3d, -4.3d, 6.4d, 3.6d));
            }

            context.DrawGeometry(null, new Pen(NoseBrush, 2.4d)
            {
                LineCap = PenLineCap.Round
            }, NoseMouthGeometry);
        }
    }

    private static void DrawEarring(DrawingContext context, SheepLayout layout, double dx, double dy)
    {
        var outerHoop = new StreamGeometry();

        using (var path = outerHoop.Open())
        {
            path.BeginFigure(layout.Point(232d + dx, 165d + dy), false);
            path.ArcTo(layout.Point(232d + dx, 187d + dy),
            new Size(9d * layout.Scale / 1.8d, 13d * layout.Scale / 1.8d),
            0d, true, SweepDirection.Clockwise);
            path.EndFigure(false);
        }

        context.DrawGeometry(null, new Pen(Brushes.Black, 6.5d * layout.Scale / 1.8d)
        {
            LineCap = PenLineCap.Round
        }, outerHoop);
        context.DrawGeometry(null, new Pen(EarringBrush, 3.5d * layout.Scale / 1.8d)
        {
            LineCap = PenLineCap.Round
        }, outerHoop);
        context.FillRectangle(BellBrush, layout.Rectangle(226.5d + dx, 208d + dy, 4d, 4.5d));

        var bell = new StreamGeometry();

        using (var path = bell.Open())
        {
            path.BeginFigure(layout.Point(224d + dx, 191d + dy), true);
            path.LineTo(layout.Point(233d + dx, 191d + dy));
            path.LineTo(layout.Point(238d + dx, 208d + dy));
            path.LineTo(layout.Point(219d + dx, 208d + dy));
            path.EndFigure(true);
        }

        context.DrawGeometry(EarringBrush, new Pen(Brushes.Black, 1.8d * layout.Scale / 1.8d), bell);
        context.DrawEllipse(EarringBrush, new Pen(Brushes.Black, 1.2d * layout.Scale / 1.8d),
        layout.Rectangle(226d + dx, 187d + dy, 5d, 5d));
    }

    private static void DrawQuadratic(DrawingContext context, Pen pen,
        Point start, Point control, Point end)
    {
        var geometry = new StreamGeometry();
        using var path = geometry.Open();

        path.BeginFigure(start, false);
        path.QuadraticBezierTo(control, end);
        path.EndFigure(false);
        context.DrawGeometry(null, pen, geometry);
    }

    private readonly record struct SheepLayout(double OriginX, double OriginY, double Scale)
    {
        public static SheepLayout Create(Rect bounds)
        {
            var scale = Math.Min(bounds.Width / 800d, bounds.Height / 500d) * 0.73d;
            var originX = bounds.Center.X - 410d * scale;
            var originY = bounds.Y + (bounds.Height - 500d * scale) / 2d + 10d * scale;

            return new SheepLayout(originX, originY, scale);
        }

        public Point Point(double x, double y) => new(OriginX + x * Scale, OriginY + y * Scale);
        public Rect Rectangle(double x, double y, double width, double height)
        => new(OriginX + x * Scale, OriginY + y * Scale, width * Scale, height * Scale);
    }
}
