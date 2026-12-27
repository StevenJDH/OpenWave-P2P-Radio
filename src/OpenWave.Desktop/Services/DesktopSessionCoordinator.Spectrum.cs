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

using OpenWave.Audio.Visualization;
using OpenWave.Protocol.Wire;
using OpenWave.Recording;

namespace OpenWave.Desktop.Services;

internal sealed partial class DesktopSessionCoordinator
{
    private readonly AudioSpectrumAnalyzer _spectrumAnalyzer = new();
    private ISessionTimer? _spectrumTimer;

    private void InitializeSpectrum()
    {
        // FFT and UI drawing run at 30 FPS, never on the audio playout thread.
        _spectrumTimer = _host.CreateTimer(TimeSpan.FromMilliseconds(33),
            SessionDispatchPriority.Render, RefreshSpectrum);
        _viewModel.Tuner.PropertyChanged += (_, change) =>
        {
            if (change.PropertyName == nameof(_viewModel.Tuner.VisualizationIndex))
            {
                UpdateSpectrumStyle();
            }
        };
        UpdateSpectrumStyle();
    }

    private void StartSpectrum()
    {
        ResetSpectrum();
        _spectrumTimer?.Start();
    }

    private void UpdateSpectrumStyle()
    {
        var style = _viewModel.Tuner.VisualizationIndex;

        _host.SetSpectrumStyle(style);
        _viewModel.Tuner.ShowSpectrumFrequencyLabels = style == 0;

        // Avoid displaying stale audio when changing visualization modes.
        _host.ClearSpectrum();
    }

    private void RefreshSpectrum()
    {
        if (!_viewModel.Tuner.IsVisible || _sessionKind is not (SessionKind.Listening or SessionKind.LocalPlayback))
        {
            return;
        }

        switch (_viewModel.Tuner.VisualizationIndex)
        {
            case 1:
                _host.RenderWaveform(_spectrumAnalyzer.GetLevels(),
                    _spectrumAnalyzer.GetWaveformEnvelope());
                break;
            case 2:
                // Each horizontal pulse region follows the same FFT bands as Spectrum.
                _host.RenderPulse(_spectrumAnalyzer.GetLevels());
                break;
            case 3:
                // A retro cartoon scene driven by the same playback spectrum and PCM envelope.
                _host.RenderSheep(_spectrumAnalyzer.GetLevels(),
                    _spectrumAnalyzer.GetWaveformEnvelope());
                break;
            default:
                _host.RenderSpectrum(_spectrumAnalyzer.GetLevels());
                break;
        }
    }

    private void StopSpectrum()
    {
        _spectrumTimer?.Stop();
        ResetSpectrum();
    }

    private void ResetSpectrum()
    {
        _spectrumAnalyzer.Reset();
        _host.ClearSpectrum();
    }

    private void RecordAndAnalyzePlayback(short[] samples, AudioFrame? frame)
    {
        var standby = frame is { IsStandby: true };

        Volatile.Write(ref _playoutStandby, standby ? 1 : 0);

        var recording = _recording.Current;

        if (recording is not null)
        {
            // Use the frame selected by the jitter buffer, not the latest received
            // packet or metadata. PLC retains the preceding verified frame's mode.
            var isRecast = false;
            TrackMetadataFrame? track = null;

            if (frame is { IsRecast: true } recastFrame)
            {
                isRecast = true;
                track = _node?.CurrentTrackMetadata;

                if (track is { } metadata &&
                    (metadata.SessionEpoch != recastFrame.SessionEpoch || metadata.IsStandby != standby))
                {
                    track = null;
                }
            }

            recording.TryAppend(samples, track, isRecast, standby);
        }

        _spectrumAnalyzer.AppendSamples(samples);
    }
}
