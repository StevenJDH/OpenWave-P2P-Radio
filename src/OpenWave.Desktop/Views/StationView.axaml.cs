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
using OpenWave.Desktop.ViewModels;

namespace OpenWave.Desktop.Views;

public partial class StationView : UserControl
{
    public StationView()
    {
        InitializeComponent();
    }

    private void OnRegistrationDirectoryUrlKeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Key != Key.Enter || DataContext is not MainWindowViewModel model ||
            !model.Station.CanApplyRegistrationDirectoryUrl)
        {
            return;
        }

        model.Station.ApplyRegistrationDirectoryUrlCommand.Execute(null);
        e.Handled = true;
    }

    private void OnAdvertisedHostLostFocus(object? sender, RoutedEventArgs e)
        => (DataContext as MainWindowViewModel)?.Station.ResetAdvertisedHostCommand.Execute(null);
}
