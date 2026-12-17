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

namespace OpenWave.Desktop.Views;

public partial class DiscoverView : UserControl
{
    public DiscoverView()
    {
        InitializeComponent();
    }

    private static void OnDiscoverFavoriteStarPointerPressed(object? sender, PointerPressedEventArgs e)
    {
        // The button consumes left-clicks itself. Also block right-click selection in the TreeView.
        if (sender is Button button && e.GetCurrentPoint(button).Properties.IsRightButtonPressed)
        {
            e.Handled = true;
        }
    }

    private static void OnDiscoverFavoriteStarPointerReleased(object? sender, PointerReleasedEventArgs e)
    {
        if (e.InitialPressMouseButton is MouseButton.Right)
        {
            e.Handled = true;
        }
    }

    private static void OnDiscoverFavoriteStarDoubleTapped(object? sender, TappedEventArgs e)
    {
        // Keep double-clicking the star from expanding or collapsing the station row.
        e.Handled = true;
    }
}
