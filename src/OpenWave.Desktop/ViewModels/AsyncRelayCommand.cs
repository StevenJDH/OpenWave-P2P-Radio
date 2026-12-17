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
using System.Windows.Input;

namespace OpenWave.Desktop.ViewModels;

public sealed class AsyncRelayCommand : ICommand
{
    private readonly Func<object?, Task> _execute;
    private readonly Func<bool>? _canExecute;
    private bool _executing;

    public AsyncRelayCommand(Func<Task> execute, Func<bool>? canExecute = null)
        : this(Wrap(execute), canExecute)
    {
        // Initialization is handled by the delegated constructor.
    }

    public AsyncRelayCommand(Func<object?, Task> execute, Func<bool>? canExecute = null)
    {
        _execute = execute ?? throw new ArgumentNullException(nameof(execute));
        _canExecute = canExecute;
    }

    private static Func<object?, Task> Wrap(Func<Task> execute)
    {
        ArgumentNullException.ThrowIfNull(execute);

        return _ => execute();
    }

    public event EventHandler? CanExecuteChanged;

    public bool CanExecute(object? parameter) => !_executing && (_canExecute?.Invoke() ?? true);

    public async void Execute(object? parameter)
    {
        if (!CanExecute(parameter))
        {
            return;
        }

        _executing = true;
        NotifyCanExecuteChanged();

        try
        {
            await _execute(parameter);
        }
        catch (Exception error)
        {
            // Session and platform actions report expected failures to the user.
            // Unexpected command failures are logged rather than escaping async void.
            Trace.TraceError($"Async view command failed: {error}");
        }
        finally
        {
            _executing = false;
            NotifyCanExecuteChanged();
        }
    }

    public void NotifyCanExecuteChanged() => CanExecuteChanged?.Invoke(this, EventArgs.Empty);
}
