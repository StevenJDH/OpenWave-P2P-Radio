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

using System.Diagnostics;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Presenters;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Threading;
using Avalonia.VisualTree;

namespace OpenWave.Desktop.Workarounds;

/// <summary>
/// Works around sporadic opposite-direction wheel messages observed during normal or fast
/// two-finger scrolling on affected Windows touchpads. These messages can cause the workspace
/// to briefly jump away from the top or bottom scroll boundary, sometimes to the opposite end,
/// before returning when scrolling continues in the original direction.
/// The reversals are already present in native Windows input before Avalonia processes it.
/// Changing Windows wheel resolution did not resolve them. This workaround defers suspicious
/// isolated reversals while preserving normal Avalonia scrolling and intentional direction changes.
/// </summary>
/// <remarks>
/// Fractional wheel bursts are a heuristic for touchpad input, not reliable device identification.
/// Reassess the need for this workaround if Windows input handling or Avalonia changes.
/// </remarks>
internal sealed class WindowsScrollInputStabilizer
{
    private const double BoundaryTolerance = 0.5;
    private const double FractionTolerance = 0.000001;
    private readonly Window _window;
    private readonly ScrollViewer _workspace;
    private readonly WindowsScrollDirectionFilter _filter = new();
    private readonly Stopwatch _clock = Stopwatch.StartNew();
    private readonly DispatcherTimer _confirmationTimer;
    private InputElement? _presenter;
    private IPointer? _pointer;
    private PointerWheelEventArgs? _pending;
    private long _pendingSince;
    private bool _replaying;

    internal WindowsScrollInputStabilizer(Window window, ScrollViewer workspace)
    {
        _window = window;
        _workspace = workspace;
        _confirmationTimer = new DispatcherTimer(DispatcherPriority.Input)
        {
            Interval = TimeSpan.FromMilliseconds(WindowsScrollDirectionFilter.ConfirmationMilliseconds)
        };
        _confirmationTimer.Tick += OnConfirmationTimeout;
        workspace.AddHandler(InputElement.PointerWheelChangedEvent, OnWheel, RoutingStrategies.Tunnel);
        workspace.TemplateApplied += OnWorkspaceTemplateApplied;
        AttachPresenterWheelHandler(workspace.Presenter);
        workspace.PropertyChanged += OnWorkspacePropertyChanged;
        workspace.PointerExited += (_, _) => Reset();
        window.AddHandler(InputElement.PointerPressedEvent, (_, _) => Reset(), RoutingStrategies.Tunnel, handledEventsToo: true);
        window.AddHandler(InputElement.KeyDownEvent, (_, _) => Reset(), RoutingStrategies.Tunnel, handledEventsToo: true);
        window.Deactivated += (_, _) => Reset();
        window.Closed += (_, _) => Reset();
    }

    internal void Reset()
    {
        TakePending();
        _filter.Reset();
        _pointer = null;
    }

    private void OnWorkspaceTemplateApplied(object? sender, TemplateAppliedEventArgs e)
        => AttachPresenterWheelHandler(e.NameScope.Find<ScrollContentPresenter>("PART_ContentPresenter"));

    private void AttachPresenterWheelHandler(InputElement? presenter)
    {
        if (ReferenceEquals(_presenter, presenter))
        {
            return;
        }

        _presenter?.RemoveHandler(InputElement.PointerWheelChangedEvent, OnForwardedScrollBarWheel);
        _presenter = presenter;
        _presenter?.AddHandler(InputElement.PointerWheelChangedEvent, OnForwardedScrollBarWheel,
            RoutingStrategies.Tunnel);
        Reset();
    }

    private void OnWheel(object? sender, PointerWheelEventArgs e)
    {
        // ScrollBar forwards wheel input to its owner's presenter. Process that forwarded
        // event there, never the original and forwarded events together.
        if (_replaying || IsOwnedScrollBarSource(e.Source))
        {
            return;
        }

        ProcessWheel(e, fromScrollBar: false);
    }

    private void OnForwardedScrollBarWheel(object? sender, PointerWheelEventArgs e)
    {
        if (_replaying || e.Source is not ScrollBar scrollBar || !IsOwnedScrollBar(scrollBar))
        {
            return;
        }

        ProcessWheel(e, fromScrollBar: true);
    }

    private void ProcessWheel(PointerWheelEventArgs e, bool fromScrollBar)
    {
        if (!IsEligible(e, fromScrollBar))
        {
            Reset();

            return;
        }

        if (!ReferenceEquals(_pointer, e.Pointer))
        {
            Reset();
        }

        _pointer = e.Pointer;

        var now = _clock.ElapsedMilliseconds;
        var delta = e.Delta.Y;
        var fractional = Math.Abs(delta - Math.Round(delta)) > FractionTolerance;
        var maximum = _workspace.Extent.Height - _workspace.Viewport.Height;
        var decision = _filter.Observe(Math.Sign(delta), fractional,
            _workspace.Offset.Y <= BoundaryTolerance,
            maximum - _workspace.Offset.Y <= BoundaryTolerance, now);

        switch (decision)
        {
            case WindowsScrollDirectionFilter.Decision.Defer:
                Defer(e, now);
                break;
            case WindowsScrollDirectionFilter.Decision.DiscardPending:
                TakePending();
                break;
            case WindowsScrollDirectionFilter.Decision.ReplayPending:
                ReplayPending();
                break;
        }
    }

    private bool IsEligible(PointerWheelEventArgs e, bool fromScrollBar)
    {
        if (e.Pointer.Type != PointerType.Mouse || e.Pointer.Captured is not null ||
            e.KeyModifiers != KeyModifiers.None || e.Delta.X != 0 || !double.IsFinite(e.Delta.Y) ||
            e.Delta.Y == 0 || _workspace.Extent.Height - _workspace.Viewport.Height <= BoundaryTolerance)
        {
            return false;
        }

        // Do not interfere with controls that own their own wheel behavior, or scrolling
        // in nested vertical scroll viewers. A single-line TextBox may still bubble to us.
        return e.Source is InputElement source &&
            (fromScrollBar ? source is ScrollBar scrollBar && IsOwnedScrollBar(scrollBar)
                : IsWorkspaceSource(source));
    }

    private bool IsOwnedScrollBar(ScrollBar scrollBar)
        => scrollBar.IsEffectivelyVisible &&
            ReferenceEquals(scrollBar.TemplatedParent, _workspace) &&
            scrollBar.GetVisualAncestors().Contains(_workspace);

    private bool IsOwnedScrollBarSource(object? source)
    {
        if (source is not Visual visual)
        {
            return false;
        }

        return visual is ScrollBar scrollBar && IsOwnedScrollBar(scrollBar) ||
            visual.GetVisualAncestors().OfType<ScrollBar>().Any(IsOwnedScrollBar);
    }

    private bool IsWorkspaceSource(InputElement source)
    {
        if (!source.IsEffectivelyVisible)
        {
            return false;
        }

        if (ReferenceEquals(source, _workspace))
        {
            return true;
        }

        if (OwnsWheel(source))
        {
            return false;
        }

        foreach (var ancestor in source.GetVisualAncestors())
        {
            if (ReferenceEquals(ancestor, _workspace))
            {
                return true;
            }

            if (OwnsWheel(ancestor))
            {
                return false;
            }
        }

        return false;
    }

    private static bool OwnsWheel(Visual visual)
        // ListBox selection does not itself consume wheel input. Its template's scroll
        // viewer is checked separately, so an expanding list can use workspace scrolling.
        => (visual is SelectingItemsControl && visual is not ListBox) ||
            visual is RangeBase or NumericUpDown ||
            visual is ScrollViewer nested && nested.Extent.Height - nested.Viewport.Height > BoundaryTolerance;

    private void Defer(PointerWheelEventArgs e, long now)
    {
        // Keep an independent event with the original source, pointer and delta. Re-raising
        // it later retains Avalonia's native wheel routing, rather than setting Offset ourselves.
        _pending = new PointerWheelEventArgs(e.Source!, e.Pointer, _window, e.GetPosition(_window),
            e.Timestamp, e.GetCurrentPoint(_window).Properties, e.KeyModifiers, e.Delta);
        _pendingSince = now;
        e.Handled = true;
        _confirmationTimer.Start();
    }

    private PointerWheelEventArgs? TakePending()
    {
        _confirmationTimer.Stop();

        var pending = _pending;

        _pending = null;

        return pending;
    }

    private void ReplayPending()
    {
        var pending = TakePending();

        if (pending?.Source is not InputElement source ||
            !(IsWorkspaceSource(source) || source is ScrollBar scrollBar && IsOwnedScrollBar(scrollBar)))
        {
            return;
        }

        _replaying = true;

        try
        {
            source.RaiseEvent(pending);
        }
        finally
        {
            _replaying = false;
        }
    }

    private void OnConfirmationTimeout(object? sender, EventArgs e)
    {
        // A UI timer is not a real-time clock. Never treat an early tick as confirmation.
        if (_pending is null || _clock.ElapsedMilliseconds - _pendingSince <
            WindowsScrollDirectionFilter.ConfirmationMilliseconds)
        {
            return;
        }

        _filter.Reset();
        ReplayPending();
    }

    private void OnWorkspacePropertyChanged(object? sender, AvaloniaPropertyChangedEventArgs e)
    {
        if (e.Property == ScrollViewer.ExtentProperty || e.Property == ScrollViewer.ViewportProperty ||
            (_pending is not null && e.Property == ScrollViewer.OffsetProperty))
        {
            Reset();
        }
    }
}
