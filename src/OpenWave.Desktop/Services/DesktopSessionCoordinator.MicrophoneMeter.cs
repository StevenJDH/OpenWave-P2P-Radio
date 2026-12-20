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

using OpenWave.Audio.Microphone;

namespace OpenWave.Desktop.Services;

internal sealed partial class DesktopSessionCoordinator
{
    private ISessionTimer? _microphoneMeterTimer;

    private void InitializeMicrophoneMeter()
    {
        // Display-only metering at ~30 FPS, while capture and broadcasting remain on their own tasks.
        _microphoneMeterTimer = _host.CreateTimer(TimeSpan.FromMilliseconds(33),
            SessionDispatchPriority.Render, RefreshMicrophoneMeter);
    }

    private void RestoreMicrophoneNoiseGatePreferences()
    {
        _viewModel.Caster.NoiseGateEnabled = _preferences.MicrophoneNoiseGateEnabled;
        _viewModel.Caster.NoiseGateThreshold = Math.Clamp(_preferences.MicrophoneNoiseGateThresholdDb,
            MicrophoneNoiseGate.MinimumThresholdDb, MicrophoneNoiseGate.MaximumThresholdDb);
        _viewModel.Caster.MicrophoneGateThresholdLabelText = $"{_viewModel.Caster.NoiseGateThreshold:F0} dBFS";
        _host.SetMicrophoneGateThreshold((int)_viewModel.Caster.NoiseGateThreshold);
        UpdateMicrophoneGateMeterVisibility(_viewModel.Caster.NoiseGateEnabled == true);
        _viewModel.Caster.CanMicrophoneGateThreshold = _viewModel.Caster.NoiseGateEnabled == true;
        RefreshMicrophoneNoiseGateStatus(isLive: false);

        _viewModel.Caster.PropertyChanged += (_, change) =>
        {
            if (change.PropertyName is nameof(_viewModel.Caster.NoiseGateEnabled) or nameof(_viewModel.Caster.NoiseGateThreshold))
            {
                UpdateMicrophoneNoiseGateSettings();
            }
        };
        _host.SubscribeMicrophoneThreshold(threshold =>
            _viewModel.Caster.NoiseGateThreshold = threshold);
    }

    private void RestoreMicrophoneNoiseSuppressionPreferences()
    {
        _viewModel.Caster.NoiseSuppressionEnabled = _preferences.MicrophoneNoiseSuppressionEnabled;
        _viewModel.Caster.NoiseSuppressionStrength = Math.Clamp(
            _preferences.MicrophoneNoiseSuppressionStrengthPercent, 0, 100);
        _viewModel.Caster.MicrophoneSuppressionStrengthLabelText = $"{_viewModel.Caster.NoiseSuppressionStrength:F0}%";
        _viewModel.Caster.CanMicrophoneSuppressionStrength = _viewModel.Caster.NoiseSuppressionEnabled == true;
        RefreshMicrophoneNoiseSuppressionStatus(isLive: false);
        _viewModel.Caster.PropertyChanged += (_, change) =>
        {
            if (change.PropertyName is nameof(_viewModel.Caster.NoiseSuppressionEnabled) or nameof(_viewModel.Caster.NoiseSuppressionStrength))
            {
                UpdateMicrophoneNoiseSuppressionSettings();
            }
        };
    }

    private void UpdateMicrophoneNoiseSuppressionSettings()
    {
        var enabled = _viewModel.Caster.NoiseSuppressionEnabled == true;
        var strength = (int)Math.Clamp(Math.Round(_viewModel.Caster.NoiseSuppressionStrength), 0, 100);

        _preferences.MicrophoneNoiseSuppressionEnabled = enabled;
        _preferences.MicrophoneNoiseSuppressionStrengthPercent = strength;
        _viewModel.Caster.MicrophoneSuppressionStrengthLabelText = $"{strength}%";
        _viewModel.Caster.CanMicrophoneSuppressionStrength = enabled;
        _audio?.ConfigureNoiseSuppression(enabled, strength);
        RefreshMicrophoneNoiseSuppressionStatus(_sessionKind == SessionKind.Live);
    }

    private void UpdateMicrophoneNoiseGateSettings()
    {
        var enabled = _viewModel.Caster.NoiseGateEnabled == true;
        var threshold = (int)Math.Clamp(Math.Round(_viewModel.Caster.NoiseGateThreshold),
            MicrophoneNoiseGate.MinimumThresholdDb, MicrophoneNoiseGate.MaximumThresholdDb);

        _preferences.MicrophoneNoiseGateEnabled = enabled;
        _preferences.MicrophoneNoiseGateThresholdDb = threshold;
        _viewModel.Caster.MicrophoneGateThresholdLabelText = $"{threshold} dBFS";
        _viewModel.Caster.CanMicrophoneGateThreshold = enabled;
        UpdateMicrophoneGateMeterVisibility(enabled);
        _host.SetMicrophoneGateThreshold(threshold);
        _audio?.ConfigureNoiseGate(enabled, threshold);
        RefreshMicrophoneNoiseGateStatus(_sessionKind == SessionKind.Live);
    }

    private void UpdateMicrophoneGateMeterVisibility(bool enabled)
    {
        _host.SetMicrophoneGateEnabled(enabled);
        _viewModel.Caster.ShowMicrophoneGateMeterLabel = enabled;
    }

    private void StartMicrophoneMeter()
    {
        _host.ClearMicrophoneMeter();
        RefreshMicrophoneNoiseGateStatus(isLive: true);
        RefreshMicrophoneNoiseSuppressionStatus(isLive: true);
        _viewModel.Caster.MicrophoneLevelsTitleText = "MICROPHONE LEVELS";
        _microphoneMeterTimer?.Start();
    }

    private void RefreshMicrophoneMeter()
    {
        if (_sessionKind != SessionKind.Live)
        {
            return;
        }

        // Status remains current even with the expander collapsed or no meter data.
        RefreshMicrophoneNoiseGateStatus(isLive: true);
        RefreshMicrophoneNoiseSuppressionStatus(isLive: true);

        var audio = _audio;
        var levels = audio?.InputLevels;

        if (levels is null)
        {
            return;
        }

        // Display the same gain used for the mono broadcast while retaining separate
        // raw L/R measurements where stereo capture is available. Audio is untouched.
        var gain = audio?.CaptureDiagnostics?.MicrophoneGain ?? 1f;

        _host.SetMicrophoneLevels(MicrophoneInputLevelMeter.AdjustForGain(levels, gain));
        _viewModel.Caster.MicrophoneLevelsTitleText = levels.IsStereo
            ? "MICROPHONE LEVELS [STEREO]"
            : "MICROPHONE LEVELS [MONO]";
    }

    private void RefreshMicrophoneNoiseGateStatus(bool isLive)
    {
        if (_viewModel.Caster.NoiseGateEnabled != true)
        {
            _host.SetGateDetector(double.NegativeInfinity, false);
            _viewModel.Caster.MicrophoneNoiseGateStateText = "Noise gate disabled";

            return;
        }

        var audio = _audio;

        if (!isLive || audio?.InputLevels is null || audio.CaptureDiagnostics is null)
        {
            _host.SetGateDetector(double.NegativeInfinity, false);
            _viewModel.Caster.MicrophoneNoiseGateStateText = "Gate waiting for live audio";

            return;
        }

        // The Gate meter follows post-gain mono RMS, while L/R meters show separate input levels.
        // During hold/release it can stay open below the threshold.
        var detectorDb = audio.NoiseGateDetectorRmsDb;
        var gateOpen = audio.NoiseGateOpen;

        // Use the same captured detector value and gate state for the bar and the status line.
        _host.SetGateDetector(detectorDb, gateOpen);

        // The numerical detector readout is independent of the visual meter range.
        string detectorLevel = detectorDb switch
        {
            double.NegativeInfinity => "−∞ dBFS",
            _ when double.IsFinite(detectorDb) => $"{detectorDb:F1} dBFS",
            _ => "unavailable"
        };
        string gateState = gateOpen ? "Gate open" : "Gate closed";

        _viewModel.Caster.MicrophoneNoiseGateStateText = $"{gateState} · Detector: {detectorLevel}";
    }

    private void RefreshMicrophoneNoiseSuppressionStatus(bool isLive)
    {
        var enabled = _viewModel.Caster.NoiseSuppressionEnabled == true;
        var bypassed = _viewModel.Caster.NoiseSuppressionStrength <= 0;
        // A disabled effect or intentional 0% mix should not show a stale failure.
        string? error = isLive && enabled && !bypassed ? _audio?.NoiseSuppressionError : null;
        var hasError = error is { Length: > 0 };

        _viewModel.Caster.MicrophoneNoiseSuppressionStateText = (enabled, bypassed, isLive, hasError) switch
        {
            (false, _, _, _) => "RNNoise disabled",
            (_, true, _, _) => "RNNoise bypassed (0%)",
            (_, _, false, _) => "RNNoise waiting for live audio",
            (_, _, _, true) => "RNNoise unavailable",
            _ => _audio?.NoiseSuppressionActive == true ? "RNNoise active" : "RNNoise waiting for audio"
        };

        // Keep detailed errors outside the expander so collapsed controls cannot hide them.
        _viewModel.Caster.MicrophoneNoiseSuppressionWarningTextText = hasError
            ? $"{error!.TrimEnd().TrimEnd('.')}. Microphone audio will continue without noise suppression."
            : string.Empty;
        _viewModel.Caster.ShowMicrophoneNoiseSuppressionWarning = hasError;
    }

    private void StopMicrophoneMeter()
    {
        _microphoneMeterTimer?.Stop();
        _host.ClearMicrophoneMeter();
        RefreshMicrophoneNoiseGateStatus(isLive: false);
        RefreshMicrophoneNoiseSuppressionStatus(isLive: false);
        _viewModel.Caster.MicrophoneLevelsTitleText = "MICROPHONE LEVELS";
    }
}
