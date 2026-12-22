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
using Avalonia.Input;
using Avalonia.Media;
using OpenWave.Audio.Microphone;

namespace OpenWave.Desktop.Controls;

/// <summary>
/// Segmented input meters with falling peak-hold markers and an optional mono gate detector meter.
/// </summary>
public sealed class AudioMicrophoneLevelControl : Control
{
    private static readonly IBrush TrackBrush = new SolidColorBrush(Color.Parse("#17273B"));
    private static readonly IBrush GreenBrush = new SolidColorBrush(Color.Parse("#53D968"));
    private static readonly IBrush YellowBrush = new SolidColorBrush(Color.Parse("#EBDD48"));
    private static readonly IBrush OrangeBrush = new SolidColorBrush(Color.Parse("#FFA344"));
    private static readonly IBrush RedBrush = new SolidColorBrush(Color.Parse("#FF5B54"));
    private static readonly IBrush PeakBrush = new SolidColorBrush(Color.Parse("#E8F8FF"));
    private static readonly IBrush ClosedGateBrush = new SolidColorBrush(Color.Parse("#94A3B8"));
    private static readonly IBrush OpenGateBrush = new SolidColorBrush(Color.Parse("#64F9BE"));
    private static readonly IBrush RmsTrackBrush = new SolidColorBrush(Color.Parse("#20354A"));
    private static readonly IBrush RmsGradientBrush = new LinearGradientBrush
    {
        StartPoint = new RelativePoint(0d, 0d, RelativeUnit.Relative),
        EndPoint = new RelativePoint(1d, 0d, RelativeUnit.Relative),
        GradientStops = new GradientStops
        {
            new(Color.Parse("#53D968"), 0d),
            new(Color.Parse("#53D968"), 0.78d),
            new(Color.Parse("#EBDD48"), 0.82d),
            new(Color.Parse("#FFA344"), 0.91d),
            new(Color.Parse("#FF5B54"), 0.96d),
            new(Color.Parse("#FF5B54"), 1d)
        }
    };

    private const int PeakHoldFrames = 15;
    private const double MeterInset = 3d;
    private const double InputMeterHeight = 55d;
    private const double GateMeterHeight = 75d;
    private const double GateRowTop = 61d;
    private const double GateRowHeight = 10d;
    private const double GatePositionTolerance = 1e-6;
    private readonly float[] _levels = new float[2];
    private readonly float[] _peakMarkers = new float[2];
    private readonly int[] _holdFrames = new int[2];
    private readonly float[] _rmsLevels = new float[2];
    private bool _gateEnabled;
    private bool _gateOpen;
    private double _gateDetectorPosition;
    private int _gateThresholdDb = MicrophoneNoiseGate.DefaultThresholdDb;
    private bool _draggingThreshold;

    public AudioMicrophoneLevelControl()
    {
        ClipToBounds = true;
        Height = InputMeterHeight;
    }

    /// <summary>
    /// Fired by dragging the threshold marker on the Gate meter.
    /// </summary>
    public event Action<int>? GateThresholdDragged;

    public bool GateEnabled
    {
        get => _gateEnabled;
        set
        {
            if (_gateEnabled == value)
            {
                return;
            }

            _gateEnabled = value;
            Height = value ? GateMeterHeight : InputMeterHeight;
            _gateOpen = false;
            _gateDetectorPosition = 0d;
            InvalidateVisual();
        }
    }

    public int GateThresholdDb
    {
        get => _gateThresholdDb;
        set
        {
            var threshold = Math.Clamp(value, MicrophoneNoiseGate.MinimumThresholdDb,
                MicrophoneNoiseGate.MaximumThresholdDb);

            if (_gateThresholdDb == threshold)
            {
                return;
            }

            _gateThresholdDb = threshold;
            InvalidateVisual();
        }
    }

    /// <summary>
    /// Applies fast attack, gradual decay, and a short peak hold on the UI thread.
    /// </summary>
    public void SetLevels(MicrophoneInputLevels levels)
    {
        // Use the same gain-adjusted peak for the live bars and their hold caps.
        // RMS is normally lower than the peak, leaving a persistent visual gap.
        UpdateChannel(0, levels.LeftPeak, levels.LeftRms);
        UpdateChannel(1, levels.RightPeak, levels.RightRms);
        InvalidateVisual();
    }

    /// <summary>
    /// Uses the actual smoothed detector reading without further display smoothing.
    /// </summary>
    public void SetGateDetector(double detectorDb, bool isOpen)
    {
        var position = double.IsFinite(detectorDb)
            ? Math.Clamp((detectorDb + 60d) / 60d, 0d, 1d)
            : 0d;

        if (_gateOpen == isOpen && Math.Abs(_gateDetectorPosition - position) < GatePositionTolerance)
        {
            return;
        }

        _gateDetectorPosition = position;
        _gateOpen = isOpen;
        InvalidateVisual();
    }

    public void Clear()
    {
        Array.Clear(_levels);
        Array.Clear(_rmsLevels);
        Array.Clear(_peakMarkers);
        Array.Clear(_holdFrames);
        _gateDetectorPosition = 0d;
        _gateOpen = false;
        InvalidateVisual();
    }

    private void UpdateChannel(int channel, float peak, float rms)
    {
        // Each UI frame represents about 33 ms. Decay the bar by 1.8 dB per frame.
        var currentPeak = ToMeterPosition(peak);

        _levels[channel] = Math.Max(currentPeak, _levels[channel] - 0.03f);

        // Follow rising RMS promptly for responsive input metering.
        // Smooth only the decay. The gate uses a separate post-gain mono detector.
        var currentRms = ToMeterPosition(rms);

        _rmsLevels[channel] = currentRms >= _rmsLevels[channel]
            ? currentRms
            : _rmsLevels[channel] + (currentRms - _rmsLevels[channel]) * 0.14f;

        if (currentPeak > _peakMarkers[channel])
        {
            _peakMarkers[channel] = currentPeak;
            _holdFrames[channel] = PeakHoldFrames;
        }
        else if (_holdFrames[channel] > 0)
        {
            _holdFrames[channel]--;
        }
        else
        {
            // The held cap drops towards the live bar after about half a second.
            _peakMarkers[channel] = Math.Max(Math.Max(currentPeak, _levels[channel]),
                _peakMarkers[channel] - 0.013f);
        }
    }

    private static float ToMeterPosition(float amplitude)
    {
        if (!float.IsFinite(amplitude) || amplitude <= 0f)
        {
            return 0f;
        }

        var db = 20f * MathF.Log10(Math.Min(amplitude, 1f));

        return Math.Clamp((db + 60f) / 60f, 0f, 1f);
    }

    public override void Render(DrawingContext context)
    {
        base.Render(context);

        var width = Bounds.Width;

        if (width <= 24d || Bounds.Height <= 48d)
        {
            return;
        }

        const double segmentGap = 2d;
        var trackWidth = width - MeterInset * 2d;
        var count = Math.Clamp((int)(trackWidth / 13d), 12, 64);
        var segmentWidth = (trackWidth - segmentGap * (count - 1)) / count;

        if (segmentWidth <= 0d)
        {
            return;
        }

        for (var channel = 0; channel < 2; channel++)
        {
            DrawInputChannel(context, channel, trackWidth, count, segmentWidth, segmentGap);
        }

        if (_gateEnabled)
        {
            DrawGateDetector(context, trackWidth);
        }
    }

    private void DrawInputChannel(DrawingContext context, int channel, double trackWidth,
        int count, double segmentWidth, double segmentGap)
    {
        const double rowHeight = 18d;
        const double rowStep = 28d;
        var y = 3d + rowStep * channel;

        for (var index = 0; index < count; index++)
        {
            var progress = (index + 0.5d) / count;
            var brush = progress <= _levels[channel] ? SegmentBrush(progress) : TrackBrush;
            var x = MeterInset + index * (segmentWidth + segmentGap);

            context.DrawRectangle(brush, null,
                new Rect(x, y, segmentWidth, rowHeight), 1.5d, 1.5d);
        }

        // Draw the RMS line as one continuous gradient, clipped to its level.
        // The gradient spans the entire scale (not just the current fill width).
        var rmsY = y + rowHeight + 2d;

        context.DrawRectangle(RmsTrackBrush, null, new Rect(MeterInset, rmsY, trackWidth, 2d));

        if (_rmsLevels[channel] > 0f)
        {
            using (context.PushClip(new Rect(MeterInset, rmsY,
                trackWidth * _rmsLevels[channel], 2d)))
            {
                context.DrawRectangle(RmsGradientBrush, null,
                    new Rect(MeterInset, rmsY, trackWidth, 2d));
            }
        }

        if (_peakMarkers[channel] > 0f)
        {
            var peakX = MeterInset + trackWidth * _peakMarkers[channel];

            context.DrawRectangle(PeakBrush, null,
                new Rect(Math.Clamp(peakX - 2d, MeterInset, Bounds.Width - MeterInset - 4d),
                    y - 2d, 4d, rowHeight + 4d), 1d, 1d);
        }
    }

    private void DrawGateDetector(DrawingContext context, double trackWidth)
    {
        // A continuous, shorter bar distinguishes the processed mono RMS from the input peaks.
        var track = new Rect(MeterInset, GateRowTop, trackWidth, GateRowHeight);

        context.DrawRectangle(TrackBrush, null, track, 2d, 2d);

        if (_gateDetectorPosition > 0d)
        {
            // Keep the gradient aligned with the full dBFS scale, just like the input RMS lines.
            using (context.PushClip(new Rect(MeterInset, GateRowTop,
                trackWidth * _gateDetectorPosition, GateRowHeight)))
            {
                context.DrawRectangle(RmsGradientBrush, null, track, 2d, 2d);
            }
        }

        DrawGateThreshold(context, trackWidth, GateRowTop - 2d, GateRowTop + GateRowHeight + 2d);
    }

    private void DrawGateThreshold(DrawingContext context, double trackWidth, double top, double bottom)
    {
        var gateX = MeterInset + trackWidth * (_gateThresholdDb + 60d) / 60d;
        var pen = new Pen(_gateOpen ? OpenGateBrush : ClosedGateBrush, 2d);

        context.DrawLine(pen, new Point(gateX, top), new Point(gateX, bottom));
    }

    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        base.OnPointerPressed(e);

        if (!_gateEnabled || !e.GetCurrentPoint(this).Properties.IsLeftButtonPressed)
        {
            return;
        }

        var position = e.GetPosition(this);

        // Threshold dragging is limited to the dedicated Gate meter, not the L/R inputs.
        if (position.Y is < (GateRowTop - 2d) or > (GateRowTop + GateRowHeight + 2d))
        {
            return;
        }

        _draggingThreshold = true;
        e.Pointer.Capture(this);
        DragThresholdTo(position.X);
        e.Handled = true;
    }

    protected override void OnPointerMoved(PointerEventArgs e)
    {
        base.OnPointerMoved(e);

        if (!_draggingThreshold)
        {
            return;
        }

        DragThresholdTo(e.GetPosition(this).X);
        e.Handled = true;
    }

    protected override void OnPointerReleased(PointerReleasedEventArgs e)
    {
        base.OnPointerReleased(e);

        if (!_draggingThreshold)
        {
            return;
        }

        DragThresholdTo(e.GetPosition(this).X);
        _draggingThreshold = false;
        e.Pointer.Capture(null);
        e.Handled = true;
    }

    protected override void OnPointerCaptureLost(PointerCaptureLostEventArgs e)
    {
        base.OnPointerCaptureLost(e);
        _draggingThreshold = false;
    }

    private void DragThresholdTo(double pointerX)
    {
        if (!_gateEnabled)
        {
            return;
        }

        var trackWidth = Math.Max(1d, Bounds.Width - MeterInset * 2d);
        var position = Math.Clamp((pointerX - MeterInset) / trackWidth, 0d, 1d);
        var threshold = (int)Math.Round(-60d + 60d * position);

        threshold = Math.Clamp(threshold, MicrophoneNoiseGate.MinimumThresholdDb,
            MicrophoneNoiseGate.MaximumThresholdDb);

        if (_gateThresholdDb == threshold)
        {
            return;
        }

        GateThresholdDb = threshold;
        GateThresholdDragged?.Invoke(threshold);
    }

    private static IBrush SegmentBrush(double progress)
    {
        if (progress < 0.8d)
        {
            return GreenBrush;
        }

        if (progress < 0.9d)
        {
            return YellowBrush;
        }

        return progress < 0.95d ? OrangeBrush : RedBrush;
    }
}
