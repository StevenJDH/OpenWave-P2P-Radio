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

using System.Windows.Input;

namespace OpenWave.Desktop.ViewModels;

public sealed class RelayCommand : ICommand
{
    private readonly Action? _execute;
    public static RelayCommand Unavailable { get; } = new(null);

    public RelayCommand(Action? execute) => _execute = execute;

    public event EventHandler? CanExecuteChanged
    {
        add
        {
            // The command has no changing execution state to report.
        }
        remove
        {
            // No event subscriptions are retained.
        }
    }

    public bool CanExecute(object? parameter) => _execute is not null;
    public void Execute(object? parameter) => _execute?.Invoke();
}
