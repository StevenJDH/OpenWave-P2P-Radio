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

using OpenWave.Desktop.ViewModels;
using OpenWave.Recording;

namespace OpenWave.Desktop.Services;

internal sealed partial class DesktopSessionCoordinator
{
    private bool _populatingRecordingQualitySelector;

    private void InitializeRecordingQualitySelectors()
    {
        CopyRecordingQualitySelections(_preferences.CasterRecordingQualities, _casterRecordingQualities);
        CopyRecordingQualitySelections(_preferences.TunerRecordingQualities, _listenerRecordingQualities);
        InitializeRecordingQualitySelector(_viewModel.Caster, _casterRecordingQualities);
        InitializeRecordingQualitySelector(_viewModel.Tuner, _listenerRecordingQualities);
    }

    private void InitializeRecordingQualitySelector(RecordingWorkspaceViewModel workspace,
        Dictionary<string, int> selections)
    {
        PopulateRecordingQualitySelector(workspace, selections);
        workspace.PropertyChanged += (_, change) =>
        {
            if (change.PropertyName == nameof(RecordingWorkspaceViewModel.RecordingFormatIndex))
            {
                PopulateRecordingQualitySelector(workspace, selections);
            }
            else if (change.PropertyName == nameof(RecordingWorkspaceViewModel.RecordingQualityIndex))
            {
                RememberRecordingQuality(workspace, selections);
            }
        };
    }

    private static void CopyRecordingQualitySelections(Dictionary<string, int>? source,
        Dictionary<string, int> destination)
    {
        if (source is null)
        {
            return;
        }

        foreach (var (extension, index) in source)
        {
            if (AudioRecordingFormats.GetRecordingFormat($"recording{extension}") is { } format)
            {
                destination[format.Extension] = AudioRecordingFormats.NormalizeQualityIndex(format, index);
            }
        }
    }

    private void PopulateRecordingQualitySelector(RecordingWorkspaceViewModel workspace,
        Dictionary<string, int> selections)
    {
        var format = AudioRecordingFormats.GetRecordingFormat(workspace.RecordingFormatIndex);
        var savedIndex = selections.TryGetValue(format.Extension, out var index) ? index : -1;

        _populatingRecordingQualitySelector = true;

        try
        {
            workspace.RecordingQualities = format.Qualities.Select(quality => quality.DisplayName).ToArray();
            workspace.RecordingQualityIndex = AudioRecordingFormats.NormalizeQualityIndex(format, savedIndex);
        }
        finally
        {
            _populatingRecordingQualitySelector = false;
        }
    }

    private void RememberRecordingQuality(RecordingWorkspaceViewModel workspace,
        Dictionary<string, int> selections)
    {
        if (_populatingRecordingQualitySelector || workspace.RecordingQualityIndex < 0)
        {
            return;
        }

        var format = AudioRecordingFormats.GetRecordingFormat(workspace.RecordingFormatIndex);

        selections[format.Extension] = AudioRecordingFormats.NormalizeQualityIndex(format,
            workspace.RecordingQualityIndex);
    }
}
