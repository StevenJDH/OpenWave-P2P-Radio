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
/// Draws audio-reactive neon curves over a PCM-derived envelope. The curves are
/// a stylized visual representation, not a sample-accurate oscilloscope trace.
/// </summary>
public sealed class AudioWaveformControl : Control
{
    private static readonly IBrush BackgroundBrush = new SolidColorBrush(Color.Parse("#090F20"));
    private static readonly IPen CenterPen = new Pen(
        new SolidColorBrush(Color.FromArgb(45, 93, 120, 180)), 1);
    private static readonly IPen EnvelopePen = new Pen(
        new SolidColorBrush(Color.FromArgb(115, 70, 139, 255)), 1);

    private static readonly (IPen Glow, IPen Halo, IPen Core)[] WavePens =
    [
        CreatePens(Color.Parse("#3589FF")),
        CreatePens(Color.Parse("#B34BFF")),
        CreatePens(Color.Parse("#FF45D9"))
    ];

    private readonly float[] _envelope = new float[AudioSpectrumAnalyzer.WaveformPointCount];
    private readonly float[] _bandEnergy = new float[3];
    private float _intensity;
    private double _phase;

    public AudioWaveformControl() => ClipToBounds = true;

    /// <summary>
    /// Updates animation state from real PCM and FFT data on the UI thread.
    /// </summary>
    public void SetAudio(ReadOnlySpan<float> frequencyLevels, ReadOnlySpan<float> envelope)
    {
        if (frequencyLevels.Length != AudioSpectrumAnalyzer.BandCount)
        {
            throw new ArgumentException("Unexpected spectrum band count.", nameof(frequencyLevels));
        }

        if (envelope.Length != _envelope.Length)
        {
            throw new ArgumentException("Unexpected waveform point count.", nameof(envelope));
        }

        for (var index = 0; index < _envelope.Length; index++)
        {
            var target = Math.Clamp(envelope[index], 0f, 1f);

            _envelope[index] = Math.Max(target, _envelope[index] * 0.79f);
        }

        for (var band = 0; band < _bandEnergy.Length; band++)
        {
            _bandEnergy[band] = Math.Max(MeanFrequencyLevel(frequencyLevels, band),
                _bandEnergy[band] * 0.84f);
        }

        var peak = 0f;

        foreach (var level in frequencyLevels)
        {
            peak = Math.Max(peak, Math.Clamp(level, 0f, 1f));
        }

        _intensity = Math.Max(peak, _intensity * 0.85f);
        _phase += 0.07d + _intensity * 0.09d;
        InvalidateVisual();
    }

    /// <summary>
    /// Immediately clears both the PCM envelope and animated curves.
    /// </summary>
    public void Clear()
    {
        Array.Clear(_envelope);
        Array.Clear(_bandEnergy);
        _intensity = 0;
        _phase = 0;
        InvalidateVisual();
    }

    public override void Render(DrawingContext context)
    {
        base.Render(context);

        var width = Bounds.Width;
        var height = Bounds.Height;

        if (width <= 0 || height <= 0)
        {
            return;
        }

        context.DrawRectangle(BackgroundBrush, null, new Rect(0, 0, width, height), 9, 9);

        var center = height / 2d;

        context.DrawLine(CenterPen, new Point(12, center), new Point(width - 12, center));

        if (_intensity < 0.01f)
        {
            return;
        }

        DrawEnvelope(context, width, center, Math.Max(0d, center - 16));

        for (var wave = 0; wave < WavePens.Length; wave++)
        {
            DrawWave(context, wave, width, center, Math.Max(0d, center - 18));
        }
    }

    private void DrawEnvelope(DrawingContext context, double width, double center, double radius)
    {
        for (var index = 0; index < _envelope.Length; index++)
        {
            var position = (double)index / (_envelope.Length - 1);
            var focus = 0.35d + 0.65d * Math.Exp(-Math.Pow((position - 0.5d) / 0.26d, 2));
            var length = _envelope[index] * radius * focus;

            if (length < 1d)
            {
                continue;
            }

            var x = 12d + position * (width - 24d);

            context.DrawLine(EnvelopePen, new Point(x, center - length),
                new Point(x, center + length));
        }
    }

    private void DrawWave(DrawingContext context, int wave, double width, double center, double radius)
    {
        var geometry = BuildWave(wave, width, center, radius);
        var pens = WavePens[wave];

        context.DrawGeometry(null, pens.Glow, geometry);
        context.DrawGeometry(null, pens.Halo, geometry);
        context.DrawGeometry(null, pens.Core, geometry);
    }

    private StreamGeometry BuildWave(int wave, double width, double center, double radius)
    {
        var geometry = new StreamGeometry();
        using var path = geometry.Open();

        for (var index = 0; index < _envelope.Length; index++)
        {
            var position = (double)index / (_envelope.Length - 1);
            var y = center + WaveOffset(wave, position, _envelope[index], radius);
            var point = new Point(12d + position * (width - 24d), y);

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

    private double WaveOffset(int wave, double position, double envelope, double radius)
    {
        var drive = _intensity * 0.4d + _bandEnergy[wave] * 0.6d;
        var focus = 0.40d + 0.6d * Math.Exp(-Math.Pow((position - 0.5d) / 0.32d, 2));
        var motion = Math.Sin(position * (2.1d + 0.3d * wave) * Math.Tau + _phase + wave * 1.8d);

        motion += 0.32d * Math.Sin(position * (4.6d + wave) * Math.Tau - _phase * 0.55d);

        return radius * drive * (0.38d + 0.62d * envelope) * focus * motion;
    }

    private static float MeanFrequencyLevel(ReadOnlySpan<float> levels, int band)
    {
        var first = band * levels.Length / 3;
        var last = (band + 1) * levels.Length / 3;
        var sum = 0f;

        for (var index = first; index < last; index++)
        {
            sum += Math.Clamp(levels[index], 0f, 1f);
        }

        return sum / (last - first);
    }

    private static (IPen Glow, IPen Halo, IPen Core) CreatePens(Color color)
    {
        var glow = new Pen(new SolidColorBrush(Color.FromArgb(24, color.R, color.G, color.B)), 13);
        var halo = new Pen(new SolidColorBrush(Color.FromArgb(83, color.R, color.G, color.B)), 5);
        var core = new Pen(new SolidColorBrush(Color.FromArgb(235, color.R, color.G, color.B)), 1.5);

        return (glow, halo, core);
    }
}
