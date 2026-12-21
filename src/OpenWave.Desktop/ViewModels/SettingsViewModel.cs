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


// Ignore Spelling: Unregister

using OpenWave.Desktop.Infrastructure;

namespace OpenWave.Desktop.ViewModels;

public sealed class SettingsViewModel : WorkspaceViewModel
{
    private Func<UrlHandlerRegistration>? _inspect;
    private Action<UrlHandlerRegistration>? _register;
    private Action<UrlHandlerRegistration>? _unregister;
    private UrlHandlerRegistration _registration;
    private bool _changing;
    private int _refreshVersion;
    private string _registerButtonText = "Register URL handler";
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

    public string RegisterButtonText
    {
        get => _registerButtonText;
        private set => SetProperty(ref _registerButtonText, value);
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

    internal void Configure(Func<UrlHandlerRegistration> inspect, Action<UrlHandlerRegistration> register,
        Action<UrlHandlerRegistration> unregister,
        Func<bool> isClosing, Action<string, string, bool> notify)
    {
        _inspect = inspect;
        _register = register;
        _unregister = unregister;
        _isClosing = isClosing;
        _notify = notify;
    }

    public async Task RefreshAsync()
    {
        if (_inspect is not { } inspect || _changing || _isClosing())
        {
            return;
        }

        int version = ++_refreshVersion;

        CanRegister = false;
        CanUnregister = false;

        try
        {
            var registration = await Task.Run(inspect);

            if (!_isClosing() && version == _refreshVersion)
            {
                ShowRegistration(registration);
            }
        }
        catch (Exception error)
        {
            if (!_isClosing() && version == _refreshVersion)
            {
                ShowRegistration(new(UrlHandlerState.Unavailable));
                Status = $"Unable to read the system URL association: {error.Message}";
            }
        }
    }

    private void ShowRegistration(UrlHandlerRegistration registration)
    {
        _registration = registration;
        var state = registration.State;
        bool update = state == UrlHandlerState.DifferentPath;

        RegisterButtonText = update ? "Update URL handler" : "Register URL handler";
        ShowRegisteredIcon = state == UrlHandlerState.Current;
        ShowDisabledIcon = state == UrlHandlerState.NotRegistered || update;
        ShowErrorIcon = state is UrlHandlerState.Conflict or UrlHandlerState.Unavailable;
        ShowGuidance = ShowRegisteredIcon && OperatingSystem.IsWindows();

        (StatusTitle, Status) = state switch
        {
            UrlHandlerState.Current => ("Registered", $"{DesktopApplicationMetadata.Instance.Product} is registered as a URL handler."),
            UrlHandlerState.NotRegistered => ("Not registered", "Register to open station invitations directly from websites and other apps."),
            UrlHandlerState.DifferentPath => ("Different location", "Update the URL handler to open invitations with this copy of OpenWave P2P Radio."),
            UrlHandlerState.Conflict => ("Registration unverified", "OpenWave P2P Radio could not verify the existing URL handler. It will be left unchanged."),
            _ => ("Status unavailable", OperatingSystem.IsMacOS()
                ? "Launch OpenWave P2P Radio from the packaged .app bundle to manage invitation links."
                : "URL handler registration is unavailable on this system.")
        };

        CanRegister = state is UrlHandlerState.NotRegistered or UrlHandlerState.DifferentPath;
        CanUnregister = state == UrlHandlerState.Current;
    }

    internal async Task ChangeAsync(bool register)
    {
        var change = register ? _register : _unregister;
        bool enabled = register ? CanRegister : CanUnregister;

        if (change is null || !enabled || _changing || _isClosing())
        {
            return;
        }

        var expected = _registration;

        _changing = true;
        CanRegister = false;
        CanUnregister = false;

        try
        {
            await Task.Run(() => change(expected));

            if (!_isClosing())
            {
                NotifyChange(expected.State);
            }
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
            _changing = false;

            if (!_isClosing())
            {
                await RefreshAsync();
            }
        }
    }

    private void NotifyChange(UrlHandlerState previous)
    {
        string product = DesktopApplicationMetadata.Instance.Product;

        if (previous == UrlHandlerState.DifferentPath)
        {
            _notify("URL handler updated", $"The URL handler now points to this copy of {product}.", true);
        }
        else if (previous == UrlHandlerState.Current)
        {
            _notify("URL handler unregistered", $"The {product} URL association was removed for your user account.", true);
        }
        else
        {
            string message = OperatingSystem.IsWindows()
                ? $"{product} is available in Windows Default apps for OPENWAVE links."
                : "The openwave:// handler was registered for your user account.";

            _notify("URL handler registered", message, true);
        }
    }
}
