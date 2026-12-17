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

namespace OpenWave.Desktop.Services;

/// <summary>
/// Serializes session transitions on the owning UI context and is not a cross-thread mutex.
/// </summary>
internal sealed class SessionTransitionGate
{
    private Task _completion = Task.CompletedTask;
    public bool IsActive { get; private set; }

    public async Task RunAsync(Func<Task> action, Action update, Action<Exception> reportError)
    {
        if (IsActive)
        {
            return;
        }

        IsActive = true;

        // RECAST completion can await an ongoing transition (e.g., recording finalization).
        var completion = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);

        _completion = completion.Task;

        try
        {
            update();
            await action();
        }
        catch (Exception ex)
        {
            reportError(ex);
        }
        finally
        {
            IsActive = false;

            try
            {
                update();
            }
            finally
            {
                completion.TrySetResult(true);
            }
        }
    }

    public async Task WaitAsync(CancellationToken ct)
    {
        // Another transition can start before an awaiting continuation resumes.
        while (IsActive)
        {
            await _completion.WaitAsync(ct);
        }
    }
}
