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

using System.Windows.Input;

namespace OpenWave.Desktop.ViewModels;

public sealed class TunerViewModel : RecordingWorkspaceViewModel
{
    public RelayViewModel Relay { get; } = new();

    private int _visualizationIndex = 0;
    public int VisualizationIndex
    {
        get => _visualizationIndex;
        set => SetProperty(ref _visualizationIndex, value);
    }

    private bool _showSpectrumFrequencyLabels = true;
    public bool ShowSpectrumFrequencyLabels
    {
        get => _showSpectrumFrequencyLabels;
        set => SetProperty(ref _showSpectrumFrequencyLabels, value);
    }

    private bool _canTunerFavorite = false;
    public bool CanTunerFavorite
    {
        get => _canTunerFavorite;
        set => SetProperty(ref _canTunerFavorite, value);
    }

    private string? _invitation = null;
    public string? Invitation
    {
        get => _invitation;
        set => SetProperty(ref _invitation, value);
    }

    private bool _canListenerRecord = true;
    public bool CanListenerRecord
    {
        get => _canListenerRecord;
        set => SetProperty(ref _canListenerRecord, value);
    }

    private bool _canListenerRecordingFormat = true;
    public bool CanListenerRecordingFormat
    {
        get => _canListenerRecordingFormat;
        set => SetProperty(ref _canListenerRecordingFormat, value);
    }

    private bool _canListenerRecordingQuality = true;
    public bool CanListenerRecordingQuality
    {
        get => _canListenerRecordingQuality;
        set => SetProperty(ref _canListenerRecordingQuality, value);
    }

    private bool _canJoin = true;
    public bool CanJoin
    {
        get => _canJoin;
        set => SetProperty(ref _canJoin, value);
    }

    private int _localSourceIndex = 0;
    public int LocalSourceIndex
    {
        get => _localSourceIndex;
        set
        {
            if (!SetProperty(ref _localSourceIndex, value))
            {
                return;
            }

            LocalSourceRevision++;
            LocalFilePath = null;
        }
    }

    // Reject picker results belonging to a previous source selection.
    internal int LocalSourceRevision { get; private set; }

    private bool _canLocalSource = true;
    public bool CanLocalSource
    {
        get => _canLocalSource;
        set => SetProperty(ref _canLocalSource, value);
    }

    private string? _localFilePath = null;
    public string? LocalFilePath
    {
        get => _localFilePath;
        set => SetProperty(ref _localFilePath, value);
    }

    private bool _canBrowseLocal = true;
    public bool CanBrowseLocal
    {
        get => _canBrowseLocal;
        set => SetProperty(ref _canBrowseLocal, value);
    }

    private bool _canPlayLocal = true;
    public bool CanPlayLocal
    {
        get => _canPlayLocal;
        set => SetProperty(ref _canPlayLocal, value);
    }

    private bool? _shuffleLocal = false;
    public bool? ShuffleLocal
    {
        get => _shuffleLocal;
        set => SetProperty(ref _shuffleLocal, value);
    }

    private bool _canShuffleLocal = true;
    public bool CanShuffleLocal
    {
        get => _canShuffleLocal;
        set => SetProperty(ref _canShuffleLocal, value);
    }

    private bool? _repeatLocal = false;
    public bool? RepeatLocal
    {
        get => _repeatLocal;
        set => SetProperty(ref _repeatLocal, value);
    }

    private bool _canRepeatLocal = true;
    public bool CanRepeatLocal
    {
        get => _canRepeatLocal;
        set => SetProperty(ref _canRepeatLocal, value);
    }

    public ICommand ToggleFavoriteCommand { get; internal set; } = RelayCommand.Unavailable;

    public ICommand JoinCommand { get; internal set; } = RelayCommand.Unavailable;

    public ICommand BrowseLocalCommand { get; internal set; } = RelayCommand.Unavailable;

    public ICommand PlayLocalCommand { get; internal set; } = RelayCommand.Unavailable;

    public ICommand UpdateLocalOptionsCommand { get; internal set; } = RelayCommand.Unavailable;

    public ICommand ToggleRecordingCommand { get; internal set; } = RelayCommand.Unavailable;
}
