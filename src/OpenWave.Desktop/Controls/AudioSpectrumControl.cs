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
/// Draws smoothed frequency bars and falling peak markers for Tuner playback.
/// </summary>
public sealed class AudioSpectrumControl : Control
{
    private static readonly IBrush BackgroundBrush = new SolidColorBrush(Color.Parse("#0B1529"));
    private static readonly IBrush TrackBrush = new SolidColorBrush(Color.Parse("#1A2942"));
    private static readonly IBrush LowBrush = new SolidColorBrush(Color.Parse("#5B80F5"));
    private static readonly IBrush MidBrush = new SolidColorBrush(Color.Parse("#47C2E4"));
    private static readonly IBrush HighBrush = new SolidColorBrush(Color.Parse("#7BE9BF"));
    private static readonly IBrush PeakBrush = new SolidColorBrush(Color.Parse("#DCFDF4"));

    private readonly float[] _levels = new float[AudioSpectrumAnalyzer.BandCount];
    private readonly float[] _peaks = new float[AudioSpectrumAnalyzer.BandCount];

    /// <summary>
    /// Applies fast attack and gradual decay when called on the UI dispatcher.
    /// </summary>
    public void SetLevels(ReadOnlySpan<float> levels)
    {
        if (levels.Length != _levels.Length)
        {
            throw new ArgumentException("Unexpected spectrum band count.", nameof(levels));
        }

        for (var index = 0; index < _levels.Length; index++)
        {
            var target = Math.Clamp(levels[index], 0f, 1f);

            _levels[index] = Math.Max(target, _levels[index] * 0.82f);
            _peaks[index] = Math.Max(_levels[index], _peaks[index] - 0.014f);
        }

        InvalidateVisual();
    }

    /// <summary>
    /// Immediately clears the display when there is no active audio.
    /// </summary>
    public void Clear()
    {
        Array.Clear(_levels);
        Array.Clear(_peaks);
        InvalidateVisual();
    }

    public override void Render(DrawingContext context)
    {
        base.Render(context);

        var width = Bounds.Width;
        var height = Bounds.Height;

        context.DrawRectangle(BackgroundBrush, null, new Rect(0, 0, width, height), 9, 9);

        const double padding = 12;
        const double gap = 4;
        var barWidth = (width - 2 * padding - gap * (_levels.Length - 1)) / _levels.Length;
        var availableHeight = height - 2 * padding;

        if (barWidth <= 0 || availableHeight <= 0)
        {
            return;
        }

        for (var index = 0; index < _levels.Length; index++)
        {
            DrawBand(context, index, padding + index * (barWidth + gap),
                padding, barWidth, availableHeight);
        }
    }

    private void DrawBand(DrawingContext context, int index, double x,
        double top, double width, double height)
    {
        context.DrawRectangle(TrackBrush, null, new Rect(x, top, width, height), 2, 2);

        if (_levels[index] <= 0 && _peaks[index] <= 0)
        {
            return;
        }

        var barHeight = Math.Max(2, height * _levels[index]);

        context.DrawRectangle(GetBandBrush(index), null,
            new Rect(x, top + height - barHeight, width, barHeight), 2, 2);

        var peakY = top + height - height * _peaks[index];

        context.DrawRectangle(PeakBrush, null, new Rect(x, Math.Max(top, peakY - 2), width, 2), 1, 1);
    }

    private static IBrush GetBandBrush(int index)
    {
        if (index < AudioSpectrumAnalyzer.BandCount / 3)
        {
            return LowBrush;
        }

        return index < AudioSpectrumAnalyzer.BandCount * 2 / 3 ? MidBrush : HighBrush;
    }
}
