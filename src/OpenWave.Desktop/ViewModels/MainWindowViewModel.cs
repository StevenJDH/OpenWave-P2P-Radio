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

public sealed class MainWindowViewModel : ViewModelBase
{
    private bool _isNavigationHintVisible;

    public MainWindowViewModel(Func<string, Task> openAboutUrl)
    {
        About = new AboutViewModel(openAboutUrl);
    }

    public StationViewModel Station { get; } = new();
    public CasterViewModel Caster { get; } = new();
    public TunerViewModel Tuner { get; } = new();
    public FavoritesViewModel Favorites { get; } = new();
    public DiscoverViewModel Discover { get; } = new();
    public SettingsViewModel Settings { get; } = new();
    public AboutViewModel About { get; }

    public bool IsNavigationHintVisible
    {
        get => _isNavigationHintVisible;
        set => SetProperty(ref _isNavigationHintVisible, value);
    }

    public void Select(WorkspaceViewModel view)
    {
        ArgumentNullException.ThrowIfNull(view);
        Station.IsVisible = ReferenceEquals(view, Station);
        Caster.IsVisible = ReferenceEquals(view, Caster);
        Tuner.IsVisible = ReferenceEquals(view, Tuner);
        Favorites.IsVisible = ReferenceEquals(view, Favorites);
        Discover.IsVisible = ReferenceEquals(view, Discover);
        Settings.IsVisible = ReferenceEquals(view, Settings);
        About.IsVisible = ReferenceEquals(view, About);
    }

    private string? _modeBadgeText = "READY TO CONNECT";
    public string? ModeBadgeText
    {
        get => _modeBadgeText;
        set => SetProperty(ref _modeBadgeText, value);
    }

    private bool _canNavStation = true;
    public bool CanNavStation
    {
        get => _canNavStation;
        set => SetProperty(ref _canNavStation, value);
    }

    private bool _canNavCaster = true;
    public bool CanNavCaster
    {
        get => _canNavCaster;
        set => SetProperty(ref _canNavCaster, value);
    }

    private bool _canNavTuner = true;
    public bool CanNavTuner
    {
        get => _canNavTuner;
        set => SetProperty(ref _canNavTuner, value);
    }

    private bool _canNavFavorites = true;
    public bool CanNavFavorites
    {
        get => _canNavFavorites;
        set => SetProperty(ref _canNavFavorites, value);
    }

    private bool _canNavDiscover = true;
    public bool CanNavDiscover
    {
        get => _canNavDiscover;
        set => SetProperty(ref _canNavDiscover, value);
    }

    private bool _canNavSettings = true;
    public bool CanNavSettings
    {
        get => _canNavSettings;
        set => SetProperty(ref _canNavSettings, value);
    }

    private bool _canNavAbout = true;
    public bool CanNavAbout
    {
        get => _canNavAbout;
        set => SetProperty(ref _canNavAbout, value);
    }

    private string? _connectionStatus = "Idle · no connection";
    public string? ConnectionStatus
    {
        get => _connectionStatus;
        set => SetProperty(ref _connectionStatus, value);
    }

    private bool _showCasterConnectivityIndicators = false;
    public bool ShowCasterConnectivityIndicators
    {
        get => _showCasterConnectivityIndicators;
        set => SetProperty(ref _showCasterConnectivityIndicators, value);
    }

    private bool _showStunIndicator = false;
    public bool ShowStunIndicator
    {
        get => _showStunIndicator;
        set => SetProperty(ref _showStunIndicator, value);
    }

    private string? _stunIndicatorDetailText = null;
    public string? StunIndicatorDetailText
    {
        get => _stunIndicatorDetailText;
        set => SetProperty(ref _stunIndicatorDetailText, value);
    }

    private bool _showReverseUplinkIndicator = false;
    public bool ShowReverseUplinkIndicator
    {
        get => _showReverseUplinkIndicator;
        set => SetProperty(ref _showReverseUplinkIndicator, value);
    }

    private string? _reverseUplinkIndicatorDetailText = null;
    public string? ReverseUplinkIndicatorDetailText
    {
        get => _reverseUplinkIndicatorDetailText;
        set => SetProperty(ref _reverseUplinkIndicatorDetailText, value);
    }

    private bool _showCasterConnectivitySeparator = false;
    public bool ShowCasterConnectivitySeparator
    {
        get => _showCasterConnectivitySeparator;
        set => SetProperty(ref _showCasterConnectivitySeparator, value);
    }

    private string? _playingMode = "Not connected";
    public string? PlayingMode
    {
        get => _playingMode;
        set => SetProperty(ref _playingMode, value);
    }

    private bool _showPlayingTrackPanel = false;
    public bool ShowPlayingTrackPanel
    {
        get => _showPlayingTrackPanel;
        set => SetProperty(ref _showPlayingTrackPanel, value);
    }

    private string? _playingTrackTitle = null;
    public string? PlayingTrackTitle
    {
        get => _playingTrackTitle;
        set => SetProperty(ref _playingTrackTitle, value);
    }

    private string? _playingTrackArtist = null;
    public string? PlayingTrackArtist
    {
        get => _playingTrackArtist;
        set => SetProperty(ref _playingTrackArtist, value);
    }

    private bool _showPlayingTrackArtist = false;
    public bool ShowPlayingTrackArtist
    {
        get => _showPlayingTrackArtist;
        set => SetProperty(ref _showPlayingTrackArtist, value);
    }

    private string? _playingTrackAlbum = null;
    public string? PlayingTrackAlbum
    {
        get => _playingTrackAlbum;
        set => SetProperty(ref _playingTrackAlbum, value);
    }

    private bool _showPlayingTrackAlbum = false;
    public bool ShowPlayingTrackAlbum
    {
        get => _showPlayingTrackAlbum;
        set => SetProperty(ref _showPlayingTrackAlbum, value);
    }

    private string? _playingDetail = "Listen to a station or broadcast your own signal.";
    public string? PlayingDetail
    {
        get => _playingDetail;
        set => SetProperty(ref _playingDetail, value);
    }

    private string? _peerDetails = "No peers connected yet.";
    public string? PeerDetails
    {
        get => _peerDetails;
        set => SetProperty(ref _peerDetails, value);
    }

    private string? _micDetails = null;
    public string? MicDetails
    {
        get => _micDetails;
        set => SetProperty(ref _micDetails, value);
    }

    private bool _showMicDetails = false;
    public bool ShowMicDetails
    {
        get => _showMicDetails;
        set => SetProperty(ref _showMicDetails, value);
    }

    private bool _canStopSession = false;
    public bool CanStopSession
    {
        get => _canStopSession;
        set => SetProperty(ref _canStopSession, value);
    }

    public ICommand ShowStationCommand { get; internal set; } = RelayCommand.Unavailable;

    public ICommand ShowDirectoryRegistrationCommand { get; internal set; } = RelayCommand.Unavailable;

    public ICommand ShowCasterCommand { get; internal set; } = RelayCommand.Unavailable;

    public ICommand ShowTunerCommand { get; internal set; } = RelayCommand.Unavailable;

    public ICommand ShowFavoritesCommand { get; internal set; } = RelayCommand.Unavailable;

    public ICommand ShowDiscoverCommand { get; internal set; } = RelayCommand.Unavailable;

    public ICommand ShowSettingsCommand { get; internal set; } = RelayCommand.Unavailable;

    public ICommand ShowAboutCommand { get; internal set; } = RelayCommand.Unavailable;

    public ICommand StopCommand { get; internal set; } = RelayCommand.Unavailable;
}
