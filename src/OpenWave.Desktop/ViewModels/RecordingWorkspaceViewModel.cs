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

namespace OpenWave.Desktop.ViewModels;

// Recording controls on both workspaces share one state contract, and session ownership remains centralized.
public abstract class RecordingWorkspaceViewModel : WorkspaceViewModel
{
    private bool? _recordingEnabled = false;
    public bool? RecordingEnabled
    {
        get => _recordingEnabled;
        set => SetProperty(ref _recordingEnabled, value);
    }

    private int _recordingFormatIndex = 0;
    public int RecordingFormatIndex
    {
        get => _recordingFormatIndex;
        set => SetProperty(ref _recordingFormatIndex, value);
    }

    private int _recordingQualityIndex = -1;
    public int RecordingQualityIndex
    {
        get => _recordingQualityIndex;
        set => SetProperty(ref _recordingQualityIndex, value);
    }

    private System.Collections.IEnumerable? _recordingQualities = null;
    public System.Collections.IEnumerable? RecordingQualities
    {
        get => _recordingQualities;
        set => SetProperty(ref _recordingQualities, value);
    }

    private bool _isRecordingOptionsExpanded = false;
    public bool IsRecordingOptionsExpanded
    {
        get => _isRecordingOptionsExpanded;
        set => SetProperty(ref _isRecordingOptionsExpanded, value);
    }

    private string? _recordingError = null;
    public string? RecordingError
    {
        get => _recordingError;
        set => SetProperty(ref _recordingError, value);
    }

    private bool _hasRecordingError = false;
    public bool HasRecordingError
    {
        get => _hasRecordingError;
        set => SetProperty(ref _hasRecordingError, value);
    }
}
