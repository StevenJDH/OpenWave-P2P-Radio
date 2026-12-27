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

using OpenWave.Recording;

namespace OpenWave.Desktop.Services;

internal sealed partial class DesktopSessionCoordinator
{
    private string _recordingStationName = string.Empty;
    private Guid _recordingStationId;

    private void InitializeSessionRecording(string name, Guid stationId, bool caster)
    {
        _recordingStationName = name;
        _recordingStationId = stationId;
        ClearRecordingError(caster);
    }

    private async Task OnCasterRecordingCheckClick()
        => await ToggleSessionRecordingAsync(caster: true);

    private async Task OnTunerRecordingCheckClick()
        => await ToggleSessionRecordingAsync(caster: false);

    private Task ToggleSessionRecordingAsync(bool caster)
    {
        // Outside microphone LIVE (including during RECAST), the Caster checkbox
        // only configures whether the next LIVE session should be recorded.
        if (!IsRecordingSession(caster))
        {
            UpdateSessionUi();

            return Task.CompletedTask;
        }

        return GuardAsync(async () =>
        {
            if (RecordingWorkspace(caster).RecordingEnabled == true)
            {
                StartSessionRecording(caster, recast: false);
            }
            else
            {
                await StopSessionRecordingAsync(caster);
            }
        });
    }

    private bool IsRecordingSession(bool caster)
        => caster ? _sessionKind == SessionKind.Live
            : _sessionKind == SessionKind.Listening;

    private void StartSessionRecording(bool caster, bool recast)
    {
        if (_recording.Current is not null)
        {
            return;
        }

        ClearRecordingError(caster);

        try
        {
            var recording = StartRecording(_recordingStationName, _recordingStationId,
                caster ? RecordingSource.Caster : RecordingSource.Listener, recast,
                caster ? _viewModel.Caster.RecordingFormatIndex : _viewModel.Tuner.RecordingFormatIndex,
                caster ? _viewModel.Caster.RecordingQualityIndex : _viewModel.Tuner.RecordingQualityIndex);

            if (!caster)
            {
                recording.SetWasRecast(Volatile.Read(ref _lastAnnouncedAudioMode) == 2);
            }

            // Publish the initialized recorder only after FFmpeg and metadata are configured.
            _recording.Publish(recording);
        }
        catch (Exception error)
        {
            RecordingWorkspace(caster).RecordingEnabled = false;
            ShowRecordingError(caster, error);

            return;
        }

        WarnIfUsingSystemFfmpeg();
    }

    private async Task StopSessionRecordingAsync(bool caster, bool unexpectedFailure = false)
    {
        // Do not hold up the PCM callbacks while FFmpeg flushes and finalizes the file.
        var recording = _recording.Detach();

        if (recording is null)
        {
            return;
        }

        try
        {
            await recording.DisposeAsync();

            if (unexpectedFailure)
            {
                ShowRecordingError(caster, new IOException("FFmpeg stopped unexpectedly."));
            }
            else
            {
                ClearRecordingError(caster);
            }
        }
        catch (Exception error)
        {
            ShowRecordingError(caster, error);
        }
        finally
        {
            RecordingWorkspace(caster).RecordingEnabled = false;
        }
    }

    private void CheckSessionRecordingHealth()
    {
        if (IsTransitioning || _recording.Current is not { HasFailed: true })
        {
            return;
        }

        if (_sessionKind is not (SessionKind.Live or SessionKind.Recast or SessionKind.Listening))
        {
            return;
        }

        // The timer runs on the UI dispatcher, and GuardAsync prevents overlapping transitions.
        _ = GuardAsync(() => StopSessionRecordingAsync(
            _sessionKind is SessionKind.Live or SessionKind.Recast, unexpectedFailure: true));
    }

    private void ShowRecordingError(bool caster, Exception error)
    {
        var workspace = RecordingWorkspace(caster);

        workspace.RecordingError = $"Recording failed: {error.Message}";
        workspace.HasRecordingError = true;
        workspace.IsRecordingOptionsExpanded = true;
    }

    private void ClearRecordingError(bool caster)
    {
        var workspace = RecordingWorkspace(caster);

        workspace.RecordingError = string.Empty;
        workspace.HasRecordingError = false;
    }
}
