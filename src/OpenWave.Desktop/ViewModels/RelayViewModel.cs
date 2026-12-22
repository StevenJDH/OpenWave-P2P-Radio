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

/// <summary>
/// Preferences and transient presentation state for integrated Tuner relaying.
/// </summary>
public sealed class RelayViewModel : ViewModelBase
{
    public RelayViewModel()
    {
        CapacityEstimator = new PeerCapacityEstimatorViewModel(peers =>
        {
            if (OptionsEditable)
            {
                MaxPeers = peers;
            }
        });
    }

    public PeerCapacityEstimatorViewModel CapacityEstimator { get; }

    public static decimal MinimumPeers => RadioNodeLimits.MinimumConfiguredPeers;
    public static decimal MaximumPeers => RadioNodeLimits.MaximumDownstreamPeers;
    public static decimal MinimumPeerBandwidth => RadioNodeLimits.MinimumPeerKiBPerSecond;
    public static decimal MaximumPeerBandwidth => RadioNodeLimits.MaximumPeerKiBPerSecond;

    private decimal? _peerKiBPerSecond = RadioNodeLimits.DefaultPeerKiBPerSecond;
    public decimal? PeerKiBPerSecond
    {
        get => _peerKiBPerSecond;
        set => SetProperty(ref _peerKiBPerSecond, value);
    }

    private decimal? _maxPeers = RadioNodeLimits.DefaultDesktopPeers;
    public decimal? MaxPeers
    {
        get => _maxPeers;
        set => SetProperty(ref _maxPeers, value);
    }

    private string? _advertisedHost;
    public string? AdvertisedHost
    {
        get => _advertisedHost;
        set => SetProperty(ref _advertisedHost, value);
    }

    private bool _optionsEditable = true;
    public bool OptionsEditable
    {
        get => _optionsEditable;
        set => SetProperty(ref _optionsEditable, value);
    }

    private bool _canCopy;
    public bool CanCopy
    {
        get => _canCopy;
        set => SetProperty(ref _canCopy, value);
    }

    private RelayStatusPresentation _status = RelayStatusPresentation.Idle(RadioNodeLimits.DefaultDesktopPeers);
    public RelayStatusPresentation Status
    {
        get => _status;
        set => SetProperty(ref _status, value);
    }

    public ICommand CopyInvitationCommand { get; internal set; } = RelayCommand.Unavailable;
    public ICommand ResetAdvertisedHostCommand { get; internal set; } = RelayCommand.Unavailable;
}

/// <summary>
/// One consistent presentation snapshot of the Tuner's relay dashboard.
/// </summary>
public sealed record RelayStatusPresentation(bool IsRunning, bool HasVerifiedAudio, int ConnectedPeers,
    int PeerCapacity, int ListeningPort, string EndpointAddress, string EndpointDescription)
{
    public bool IsIdle => !IsRunning;
    public bool IsWaiting => IsRunning && !HasVerifiedAudio;
    public bool IsReady => IsRunning && HasVerifiedAudio;

    public string Text => (IsRunning, HasVerifiedAudio, ConnectedPeers) switch
    {
        (false, _, _) => "Join a station to start relaying.",
        (_, false, _) => "Waiting for verified station audio.",
        (_, _, 0) => "Ready to relay",
        _ => "Relaying audio"
    };

    public static RelayStatusPresentation Idle(int peerCapacity)
        => new(false, false, 0, peerCapacity, 0, string.Empty, string.Empty);
}
