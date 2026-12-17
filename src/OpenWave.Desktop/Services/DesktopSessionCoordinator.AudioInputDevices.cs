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
using OpenWave.Audio;
using OpenWave.Audio.Capture;

namespace OpenWave.Desktop.Services;

internal sealed partial class DesktopSessionCoordinator
{
    private sealed record CasterInputDeviceOption(string Label, string? DeviceId)
    {
        public override string ToString() => Label;
    }

    private string? _preferredCasterInputDeviceId;
    private bool _updatingCasterInputChoices;
    private bool _scanningCasterInputs;

    // RECAST does not capture microphone audio, so prepare the input for the next LIVE session.
    private bool CanConfigureCasterInput => !_closing && !_transitioning &&
        (_sessionKind is SessionKind.Idle or SessionKind.Recast);

    private void InitializeCasterInputDevices()
    {
        _preferredCasterInputDeviceId = _preferences.AudioInputDeviceId;
        _viewModel.Caster.PropertyChanged += (_, change) =>
        {
            if (change.PropertyName != nameof(_viewModel.Caster.SelectedInputDevice) || _updatingCasterInputChoices)
            {
                return;
            }

            _preferredCasterInputDeviceId =
                (_viewModel.Caster.SelectedInputDevice as CasterInputDeviceOption)?.DeviceId;
            _preferences.AudioInputDeviceId = _preferredCasterInputDeviceId;
            SetCasterInputDeviceStatus(string.Empty);
        };
        // Display the default immediately. The async refresh restores a saved choice
        // if it is still present, without blocking startup or opening an audio stream.
        _updatingCasterInputChoices = true;

        try
        {
            _viewModel.Caster.InputDevices =
                new[] { new CasterInputDeviceOption("System default input", null) };
            _viewModel.Caster.SelectedInputDevice = _viewModel.Caster.InputDevices!.Cast<object>().First();
        }
        finally
        {
            _updatingCasterInputChoices = false;
        }

        _ = RefreshCasterInputDevicesAsync();
    }

    private async Task OnRefreshCasterInputDevices()
        => await RefreshCasterInputDevicesAsync();

    private async Task RefreshCasterInputDevicesAsync()
    {
        if (!CanConfigureCasterInput || _scanningCasterInputs)
        {
            return;
        }

        _scanningCasterInputs = true;
        _viewModel.Caster.CanRefreshCasterInputDevices = false;
        _viewModel.Caster.CasterInputDeviceLabelText = "Audio input device | Scanning audio inputs...";
        SetCasterInputDeviceStatus(string.Empty);

        try
        {
            var devices = await AudioEngine.GetInputDevicesAsync();

            if (!CanConfigureCasterInput)
            {
                return;
            }

            var defaultDevice = devices.FirstOrDefault(device => device.IsDefault);
            var defaultLabel = defaultDevice is null
                ? "System default input"
                : $"System default input [{defaultDevice.Name}]";
            var choices = new List<CasterInputDeviceOption>
            {
                new(defaultLabel, null)
            };

            foreach (var device in devices)
            {
                var name = device.Name +
                    (device.IsDefault ? " [default]" : string.Empty);

                choices.Add(new CasterInputDeviceOption(name, device.DeviceId));
            }

            var availableId = AudioInputDeviceSelection.Resolve(_preferredCasterInputDeviceId, devices);
            var savedDeviceMissing = !string.IsNullOrWhiteSpace(_preferredCasterInputDeviceId) &&
                availableId is null;

            if (savedDeviceMissing)
            {
                choices.Insert(1, new CasterInputDeviceOption(
                    "Saved input unavailable (using system default)", _preferredCasterInputDeviceId));
            }

            _updatingCasterInputChoices = true;

            try
            {
                _viewModel.Caster.InputDevices = choices;
                _viewModel.Caster.SelectedInputDevice = choices.FirstOrDefault(item =>
                    string.Equals(item.DeviceId, _preferredCasterInputDeviceId, StringComparison.Ordinal)) ?? choices[0];
            }
            finally
            {
                _updatingCasterInputChoices = false;
            }

            if (savedDeviceMissing)
            {
                SetCasterInputDeviceStatus("Saved input is unavailable. System default will be used. Select System default to forget the saved choice.");
            }
            else if (devices.Count == 0)
            {
                SetCasterInputDeviceStatus("No audio input devices reported. Check OS permissions or connect an input, then refresh.");
            }
            else
            {
                SetCasterInputDeviceStatus(string.Empty);
            }
        }
        catch (Exception ex)
        {
            Trace.TraceWarning($"Audio input enumeration failed: {ex.Message}");

            if (CanConfigureCasterInput)
            {
                SetCasterInputDeviceStatus($"Could not list audio inputs: {ex.Message}");
            }
        }
        finally
        {
            _viewModel.Caster.CasterInputDeviceLabelText = "Audio input device";
            _scanningCasterInputs = false;
            _viewModel.Caster.CanRefreshCasterInputDevices = CanConfigureCasterInput;
        }
    }

    private void SetCasterInputDeviceStatus(string message)
    {
        _viewModel.Caster.CasterInputDeviceStatusText = message;
        _viewModel.Caster.ShowCasterInputDeviceStatus = !string.IsNullOrEmpty(message);
    }
}
