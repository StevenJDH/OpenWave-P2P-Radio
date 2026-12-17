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

using OpenWave.Desktop.Infrastructure;

namespace OpenWave.Desktop.ViewModels;

public sealed class SettingsViewModel : WorkspaceViewModel
{
    private Func<bool>? _isRegistered;
    private Action? _register;
    private Action? _unregister;
    private Func<bool> _isClosing = () => false;
    private Action<string, string, bool> _notify = (_, _, _) =>
    {
        // Notifications are ignored until the view model is configured.
    };
    private bool _showRegisteredIcon;
    private bool _showDisabledIcon;
    private bool _showErrorIcon;
    private bool _showGuidance;
    private bool _canRegister;
    private bool _canUnregister;
    private string _statusTitle = "Checking registration…";
    private string _status = "Checking the operating system URL association…";

    public SettingsViewModel()
    {
        RegisterCommand = new AsyncRelayCommand(() => ChangeAsync(true), () => CanRegister);
        UnregisterCommand = new AsyncRelayCommand(() => ChangeAsync(false), () => CanUnregister);
    }

    public bool ShowRegisteredIcon
    {
        get => _showRegisteredIcon;
        private set => SetProperty(ref _showRegisteredIcon, value);
    }

    public bool ShowDisabledIcon
    {
        get => _showDisabledIcon;
        private set => SetProperty(ref _showDisabledIcon, value);
    }

    public bool ShowErrorIcon
    {
        get => _showErrorIcon;
        private set => SetProperty(ref _showErrorIcon, value);
    }

    public bool ShowGuidance
    {
        get => _showGuidance;
        private set => SetProperty(ref _showGuidance, value);
    }

    public string StatusTitle
    {
        get => _statusTitle;
        private set => SetProperty(ref _statusTitle, value);
    }

    public string Status
    {
        get => _status;
        private set => SetProperty(ref _status, value);
    }

    public bool CanRegister
    {
        get => _canRegister;
        private set
        {
            if (SetProperty(ref _canRegister, value))
            {
                RegisterCommand.NotifyCanExecuteChanged();
            }
        }
    }

    public bool CanUnregister
    {
        get => _canUnregister;
        private set
        {
            if (SetProperty(ref _canUnregister, value))
            {
                UnregisterCommand.NotifyCanExecuteChanged();
            }
        }
    }

    public AsyncRelayCommand RegisterCommand { get; }
    public AsyncRelayCommand UnregisterCommand { get; }

    internal void Configure(Func<bool> isRegistered, Action register, Action unregister,
        Func<bool> isClosing, Action<string, string, bool> notify)
    {
        _isRegistered = isRegistered;
        _register = register;
        _unregister = unregister;
        _isClosing = isClosing;
        _notify = notify;
    }

    public async Task RefreshAsync()
    {
        if (_isRegistered is not { } isRegistered)
        {
            return;
        }

        try
        {
            var registered = await Task.Run(isRegistered);

            if (_isClosing())
            {
                return;
            }

            UpdateStatusVisuals(registered);
            Status = registered
                ? $"{DesktopApplicationMetadata.Instance.Product} is registered as a URL handler."
                : "Register to open station invitations directly from websites and other apps.";
            ShowGuidance = registered && OperatingSystem.IsWindows();
            CanRegister = !registered;
            CanUnregister = registered;
        }
        catch (Exception error)
        {
            if (_isClosing())
            {
                return;
            }

            UpdateStatusVisuals(null);
            Status = $"Unable to read the system URL association: {error.Message}";
            ShowGuidance = false;
            CanRegister = true;
            CanUnregister = false;
        }
    }

    private void UpdateStatusVisuals(bool? registered)
    {
        ShowRegisteredIcon = registered == true;
        ShowDisabledIcon = registered == false;
        ShowErrorIcon = registered is null;
        StatusTitle = registered switch
        {
            true => "Registered",
            false => "Not registered",
            null => "Status unavailable"
        };
    }

    internal async Task ChangeAsync(bool register)
    {
        if (_register is not { } add || _unregister is not { } remove || _isClosing())
        {
            return;
        }

        CanRegister = false;
        CanUnregister = false;

        try
        {
            await Task.Run(register ? add : remove);

            if (_isClosing())
            {
                return;
            }

            _notify(register ? "URL handler registered" : "URL handler unregistered",
                register && OperatingSystem.IsWindows()
                    ? $"{DesktopApplicationMetadata.Instance.Product} is available in Windows Default apps for OPENWAVE links."
                    : register ? "The openwave:// handler was registered for your user account."
                    : $"The {DesktopApplicationMetadata.Instance.Product} URL association was removed for your user account.",
                true);
        }
        catch (Exception error)
        {
            System.Diagnostics.Trace.TraceWarning($"URL registration failed: {error}");

            if (_isClosing())
            {
                return;
            }

            Status = error.Message;
            _notify("URL handler error", error.Message, false);
        }
        finally
        {
            if (!_isClosing())
            {
                await RefreshAsync();
            }
        }
    }
}
