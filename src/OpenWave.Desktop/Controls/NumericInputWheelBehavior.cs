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

using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.VisualTree;

namespace OpenWave.Desktop.Controls;

/// <summary>
/// Keep numeric inputs from intercepting page scrolling.
/// </summary>
internal static class NumericInputWheelBehavior
{
    // Register once for the application lifetime, before any numeric inputs are created.
    internal static void Register()
        => InputElement.PointerWheelChangedEvent.AddClassHandler<NumericUpDown>(ForwardWheel, RoutingStrategies.Tunnel);

    private static void ForwardWheel(NumericUpDown control, PointerWheelEventArgs e)
    {
        // Stop the original event before the internal spinner sees it, then resume
        // routing outside the numeric input so the containing page scrolls normally.
        e.Handled = true;

        if (control.GetVisualParent() is not Interactive parent || TopLevel.GetTopLevel(control) is not { } root)
        {
            return;
        }

        parent.RaiseEvent(new PointerWheelEventArgs(parent, e.Pointer, root, e.GetPosition(root),
            e.Timestamp, e.GetCurrentPoint(root).Properties, e.KeyModifiers, e.Delta));
    }
}
