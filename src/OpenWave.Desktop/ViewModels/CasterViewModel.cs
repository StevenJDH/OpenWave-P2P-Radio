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
using OpenWave.Network.Nodes;

namespace OpenWave.Desktop.ViewModels;

public sealed class CasterViewModel : RecordingWorkspaceViewModel
{

    public CasterViewModel()
    {
        CapacityEstimator = new PeerCapacityEstimatorViewModel(peers =>
        {
            if (BroadcastOptionsEditable)
            {
                MaxPeers = peers;
            }
        }, allowReverseUplink: true);
    }

    public PeerCapacityEstimatorViewModel CapacityEstimator { get; }

    public static decimal MinimumPeers => RadioNodeLimits.MinimumConfiguredPeers;
    public static decimal MaximumPeers => RadioNodeLimits.MaximumDownstreamPeers;
    public static decimal MinimumPeerBandwidth => RadioNodeLimits.MinimumPeerKiBPerSecond;
    public static decimal MaximumPeerBandwidth => RadioNodeLimits.MaximumPeerKiBPerSecond;

    private decimal? _maxPeers = RadioNodeLimits.DefaultDesktopPeers;
    public decimal? MaxPeers
    {
        get => _maxPeers;
        set => SetProperty(ref _maxPeers, value);
    }

    private decimal? _peerKiBPerSecond = RadioNodeLimits.DefaultPeerKiBPerSecond;
    public decimal? PeerKiBPerSecond
    {
        get => _peerKiBPerSecond;
        set => SetProperty(ref _peerKiBPerSecond, value);
    }

    private bool _broadcastOptionsEditable = true;
    public bool BroadcastOptionsEditable
    {
        get => _broadcastOptionsEditable;
        set => SetProperty(ref _broadcastOptionsEditable, value);
    }

    private System.Collections.IEnumerable? _inputDevices = null;
    public System.Collections.IEnumerable? InputDevices
    {
        get => _inputDevices;
        set => SetProperty(ref _inputDevices, value);
    }

    private object? _selectedInputDevice = null;
    public object? SelectedInputDevice
    {
        get => _selectedInputDevice;
        set => SetProperty(ref _selectedInputDevice, value);
    }

    private double _noiseGateThreshold = -40;
    public double NoiseGateThreshold
    {
        get => _noiseGateThreshold;
        set => SetProperty(ref _noiseGateThreshold, value);
    }

    private double _noiseSuppressionStrength = 80;
    public double NoiseSuppressionStrength
    {
        get => _noiseSuppressionStrength;
        set => SetProperty(ref _noiseSuppressionStrength, value);
    }

    private string? _casterInputDeviceLabelText = "Audio input device";
    public string? CasterInputDeviceLabelText
    {
        get => _casterInputDeviceLabelText;
        set => SetProperty(ref _casterInputDeviceLabelText, value);
    }

    private bool _canCasterInputDevice = true;
    public bool CanCasterInputDevice
    {
        get => _canCasterInputDevice;
        set => SetProperty(ref _canCasterInputDevice, value);
    }

    private bool _canRefreshCasterInputDevices = true;
    public bool CanRefreshCasterInputDevices
    {
        get => _canRefreshCasterInputDevices;
        set => SetProperty(ref _canRefreshCasterInputDevices, value);
    }

    private string? _casterInputDeviceStatusText = null;
    public string? CasterInputDeviceStatusText
    {
        get => _casterInputDeviceStatusText;
        set => SetProperty(ref _casterInputDeviceStatusText, value);
    }

    private bool _showCasterInputDeviceStatus = false;
    public bool ShowCasterInputDeviceStatus
    {
        get => _showCasterInputDeviceStatus;
        set => SetProperty(ref _showCasterInputDeviceStatus, value);
    }

    private string? _microphoneLevelsTitleText = "MICROPHONE LEVELS";
    public string? MicrophoneLevelsTitleText
    {
        get => _microphoneLevelsTitleText;
        set => SetProperty(ref _microphoneLevelsTitleText, value);
    }

    private bool _showMicrophoneGateMeterLabel = false;
    public bool ShowMicrophoneGateMeterLabel
    {
        get => _showMicrophoneGateMeterLabel;
        set => SetProperty(ref _showMicrophoneGateMeterLabel, value);
    }

    private bool? _noiseGateEnabled = false;
    public bool? NoiseGateEnabled
    {
        get => _noiseGateEnabled;
        set => SetProperty(ref _noiseGateEnabled, value);
    }

    private bool _canMicrophoneGateThreshold = false;
    public bool CanMicrophoneGateThreshold
    {
        get => _canMicrophoneGateThreshold;
        set => SetProperty(ref _canMicrophoneGateThreshold, value);
    }

    private string? _microphoneGateThresholdLabelText = "-40 dBFS";
    public string? MicrophoneGateThresholdLabelText
    {
        get => _microphoneGateThresholdLabelText;
        set => SetProperty(ref _microphoneGateThresholdLabelText, value);
    }

    private string? _microphoneNoiseGateStateText = "Noise gate disabled";
    public string? MicrophoneNoiseGateStateText
    {
        get => _microphoneNoiseGateStateText;
        set => SetProperty(ref _microphoneNoiseGateStateText, value);
    }

    private bool? _noiseSuppressionEnabled = false;
    public bool? NoiseSuppressionEnabled
    {
        get => _noiseSuppressionEnabled;
        set => SetProperty(ref _noiseSuppressionEnabled, value);
    }

    private bool _canMicrophoneSuppressionStrength = false;
    public bool CanMicrophoneSuppressionStrength
    {
        get => _canMicrophoneSuppressionStrength;
        set => SetProperty(ref _canMicrophoneSuppressionStrength, value);
    }

    private string? _microphoneSuppressionStrengthLabelText = "80%";
    public string? MicrophoneSuppressionStrengthLabelText
    {
        get => _microphoneSuppressionStrengthLabelText;
        set => SetProperty(ref _microphoneSuppressionStrengthLabelText, value);
    }

    private string? _microphoneNoiseSuppressionStateText = "RNNoise disabled";
    public string? MicrophoneNoiseSuppressionStateText
    {
        get => _microphoneNoiseSuppressionStateText;
        set => SetProperty(ref _microphoneNoiseSuppressionStateText, value);
    }

    private bool _showMicrophoneNoiseSuppressionWarning = false;
    public bool ShowMicrophoneNoiseSuppressionWarning
    {
        get => _showMicrophoneNoiseSuppressionWarning;
        set => SetProperty(ref _showMicrophoneNoiseSuppressionWarning, value);
    }

    private string? _microphoneNoiseSuppressionWarningTextText = null;
    public string? MicrophoneNoiseSuppressionWarningTextText
    {
        get => _microphoneNoiseSuppressionWarningTextText;
        set => SetProperty(ref _microphoneNoiseSuppressionWarningTextText, value);
    }

    private bool _canCasterRecord = true;
    public bool CanCasterRecord
    {
        get => _canCasterRecord;
        set => SetProperty(ref _canCasterRecord, value);
    }

    private bool _canCasterRecordingFormat = true;
    public bool CanCasterRecordingFormat
    {
        get => _canCasterRecordingFormat;
        set => SetProperty(ref _canCasterRecordingFormat, value);
    }

    private bool _canCasterRecordingQuality = true;
    public bool CanCasterRecordingQuality
    {
        get => _canCasterRecordingQuality;
        set => SetProperty(ref _canCasterRecordingQuality, value);
    }

    private bool _canGoLive = true;
    public bool CanGoLive
    {
        get => _canGoLive;
        set => SetProperty(ref _canGoLive, value);
    }

    private bool _canRecastSource = true;
    public bool CanRecastSource
    {
        get => _canRecastSource;
        set => SetProperty(ref _canRecastSource, value);
    }

    private int _recastSourceIndex = 0;
    public int RecastSourceIndex
    {
        get => _recastSourceIndex;
        set
        {
            if (!SetProperty(ref _recastSourceIndex, value))
            {
                return;
            }

            RecastSourceRevision++;
            RecastPath = null;
            RecastQueueInfoText = RecastQueuePrompt;
        }
    }

    // Reject picker and preview results belonging to a previous source selection.
    internal int RecastSourceRevision { get; private set; }

    private string? _recastPath = null;
    public string? RecastPath
    {
        get => _recastPath;
        set => SetProperty(ref _recastPath, value);
    }

    private bool _canBrowseRecast = true;
    public bool CanBrowseRecast
    {
        get => _canBrowseRecast;
        set => SetProperty(ref _canBrowseRecast, value);
    }

    private bool? _shuffleRecast = false;
    public bool? ShuffleRecast
    {
        get => _shuffleRecast;
        set => SetProperty(ref _shuffleRecast, value);
    }

    private bool _canShuffleRecast = true;
    public bool CanShuffleRecast
    {
        get => _canShuffleRecast;
        set => SetProperty(ref _canShuffleRecast, value);
    }

    private bool? _repeatRecast = false;
    public bool? RepeatRecast
    {
        get => _repeatRecast;
        set => SetProperty(ref _repeatRecast, value);
    }

    private bool _canRepeatRecast = true;
    public bool CanRepeatRecast
    {
        get => _canRepeatRecast;
        set => SetProperty(ref _canRepeatRecast, value);
    }

    private const string RecastQueuePrompt = "Choose a source, then preview the track list.";
    private string? _recastQueueInfoText = RecastQueuePrompt;
    public string? RecastQueueInfoText
    {
        get => _recastQueueInfoText;
        set => SetProperty(ref _recastQueueInfoText, value);
    }

    private bool _canPreviewRecast = true;
    public bool CanPreviewRecast
    {
        get => _canPreviewRecast;
        set => SetProperty(ref _canPreviewRecast, value);
    }

    private bool? _monitorRecastLocally = false;
    public bool? MonitorRecastLocally
    {
        get => _monitorRecastLocally;
        set => SetProperty(ref _monitorRecastLocally, value);
    }

    private bool _canMonitorRecast = true;
    public bool CanMonitorRecast
    {
        get => _canMonitorRecast;
        set => SetProperty(ref _canMonitorRecast, value);
    }

    private string? _recastMonitorErrorText = null;
    public string? RecastMonitorErrorText
    {
        get => _recastMonitorErrorText;
        set => SetProperty(ref _recastMonitorErrorText, value);
    }

    private bool _showRecastMonitorError = false;
    public bool ShowRecastMonitorError
    {
        get => _showRecastMonitorError;
        set => SetProperty(ref _showRecastMonitorError, value);
    }

    private bool _canRecast = true;
    public bool CanRecast
    {
        get => _canRecast;
        set => SetProperty(ref _canRecast, value);
    }

    public ICommand RefreshInputDevicesCommand { get; internal set; } = RelayCommand.Unavailable;

    public ICommand GoLiveCommand { get; internal set; } = RelayCommand.Unavailable;

    public ICommand BrowseRecastCommand { get; internal set; } = RelayCommand.Unavailable;

    public ICommand PreviewRecastCommand { get; internal set; } = RelayCommand.Unavailable;

    public ICommand RecastCommand { get; internal set; } = RelayCommand.Unavailable;

    public ICommand UpdateRecastOptionsCommand { get; internal set; } = RelayCommand.Unavailable;

    public ICommand UpdateRecastMonitorCommand { get; internal set; } = RelayCommand.Unavailable;

    public ICommand ToggleRecordingCommand { get; internal set; } = RelayCommand.Unavailable;
}
