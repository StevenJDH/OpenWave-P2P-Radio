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
/// Draws a stationary amber pulse whose left-to-right amplitude follows FFT frequency bands.
/// Oscillations are stylized, not a sample-accurate oscilloscope.
/// </summary>
public sealed class AudioPulseControl : Control
{
    private static readonly IBrush BackgroundBrush = new SolidColorBrush(Color.Parse("#030305"));
    private static readonly IPen BaselinePen = new Pen(
        new SolidColorBrush(Color.FromArgb(75, 255, 146, 36)), 1);
    private static readonly IPen OuterGlowPen = new Pen(
        new SolidColorBrush(Color.FromArgb(27, 255, 116, 22)), 12);
    private static readonly IPen InnerGlowPen = new Pen(
        new SolidColorBrush(Color.FromArgb(105, 255, 143, 27)), 5);
    private static readonly IPen SignalPen = new Pen(
        new SolidColorBrush(Color.Parse("#FFAA3F")), 1.8);

    private const int CurveSegments = 512;
    private const double WaveCycles = 46d;
    private readonly AudioPulseBands _bands = new();

    public AudioPulseControl() => ClipToBounds = true;

    /// <summary>
    /// Refreshes fixed frequency positions from the same FFT bands as Spectrum.
    /// </summary>
    public void SetAudio(ReadOnlySpan<float> frequencyBands)
    {
        _bands.Update(frequencyBands);
        InvalidateVisual();
    }

    /// <summary>
    /// Clears the signal immediately when playback stops or stalls.
    /// </summary>
    public void Clear()
    {
        _bands.Reset();
        InvalidateVisual();
    }

    public override void Render(DrawingContext context)
    {
        base.Render(context);

        var width = Bounds.Width;
        var height = Bounds.Height;

        if (width <= 24d || height <= 24d)
        {
            return;
        }

        context.DrawRectangle(BackgroundBrush, null, new Rect(0, 0, width, height), 9, 9);

        var center = height / 2d;

        context.DrawLine(BaselinePen, new Point(12, center), new Point(width - 12, center));

        var geometry = BuildPulse(width, center, Math.Max(0d, center - 12d));

        context.DrawGeometry(null, OuterGlowPen, geometry);
        context.DrawGeometry(null, InnerGlowPen, geometry);
        context.DrawGeometry(null, SignalPen, geometry);
    }

    private StreamGeometry BuildPulse(double width, double center, double radius)
    {
        var geometry = new StreamGeometry();
        using var path = geometry.Open();

        for (var index = 0; index <= CurveSegments; index++)
        {
            var progress = (double)index / CurveSegments;
            var level = _bands.Sample(progress);
            var phase = progress * Math.Tau * WaveCycles;
            // A small harmonic gives sharper peaks without altering the source PCM.
            var oscillation = 0.85d * Math.Sin(phase) + 0.15d * Math.Sin(phase * 2d + 0.35d);
            var x = 12d + progress * (width - 24d);
            var y = center + oscillation * level * radius;
            var point = new Point(x, y);

            if (index == 0)
            {
                path.BeginFigure(point, false);
            }
            else
            {
                path.LineTo(point);
            }
        }

        path.EndFigure(false);

        return geometry;
    }
}
