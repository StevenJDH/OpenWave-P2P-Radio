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

namespace OpenWave.Desktop.Services;

internal sealed partial class DesktopSessionCoordinator
{
    private void InitializeViewCommands()
    {
        InitializeSettingsServices();
        _viewModel.Favorites.JoinFavoriteCommand = new AsyncRelayCommand(OnFavoriteJoin);
        _viewModel.Favorites.RemoveFavoriteCommand = new AsyncRelayCommand(OnFavoriteRemove);
        _viewModel.Discover.ToggleDiscoveredFavoriteCommand = new AsyncRelayCommand(OnFavoriteToggleFromDiscover);
        _viewModel.Station.SelectUrlCommand = new RelayCommand(OnShareUrlClicked);
        _viewModel.Station.SelectMarkdownCommand = new RelayCommand(OnShareMarkdownClicked);
        _viewModel.Station.SelectHtmlCommand = new RelayCommand(OnShareHtmlClicked);
        _viewModel.Station.SelectMarkdownButtonCommand = new RelayCommand(OnShareMarkdownButtonStyleClicked);
        _viewModel.Station.SelectMarkdownButton2Command = new RelayCommand(OnShareMarkdownButton2StyleClicked);
        _viewModel.Station.SelectMarkdownBannerCommand = new RelayCommand(OnShareMarkdownBannerStyleClicked);
        _viewModel.Station.SelectMarkdownBanner2Command = new RelayCommand(OnShareMarkdownBanner2StyleClicked);
        _viewModel.Station.SelectHtmlCardCommand = new RelayCommand(OnShareHtmlCardClicked);
        _viewModel.Station.SelectHtmlCompactButtonCommand = new RelayCommand(OnShareHtmlCompactClicked);
        _viewModel.Station.SelectHtmlCompact2Command = new RelayCommand(OnShareHtmlCompact2Clicked);
        _viewModel.Station.CopyShareCommand = new AsyncRelayCommand(OnCopyStationShare);
        _viewModel.Station.RegenerateIdentityCommand = new AsyncRelayCommand(OnRegenerateIdentity);
        _viewModel.Station.ApplyRegistrationDirectoryUrlCommand = new RelayCommand(OnApplyRegistrationDirectoryUrl);
        _viewModel.Station.ResetAdvertisedHostCommand = new RelayCommand(OnAdvertisedHostLostFocus);
        _viewModel.Caster.RefreshInputDevicesCommand = new AsyncRelayCommand(OnRefreshCasterInputDevices);
        _viewModel.Caster.GoLiveCommand = new AsyncRelayCommand(OnBroadcast);
        _viewModel.Caster.BrowseRecastCommand = new AsyncRelayCommand(OnBrowseRecastSource);
        _viewModel.Caster.PreviewRecastCommand = new AsyncRelayCommand(OnPreviewRecast);
        _viewModel.Caster.RecastCommand = new AsyncRelayCommand(OnRecast);
        _viewModel.Caster.UpdateRecastOptionsCommand = new RelayCommand(OnRecastPlaybackOptionsChanged);
        _viewModel.Caster.UpdateRecastMonitorCommand = new RelayCommand(OnMonitorRecastChanged);
        _viewModel.Caster.ToggleRecordingCommand = new AsyncRelayCommand(OnCasterRecordingCheckClick);
        _viewModel.Tuner.ToggleFavoriteCommand = new AsyncRelayCommand(OnFavoriteToggleFromTuner);
        _viewModel.Tuner.JoinCommand = new AsyncRelayCommand(OnJoin);
        _viewModel.Tuner.Relay.CopyInvitationCommand = new AsyncRelayCommand(OnCopyRelayInvitation);
        _viewModel.Tuner.Relay.ResetAdvertisedHostCommand = new RelayCommand(OnRelayAdvertisedHostLostFocus);
        _viewModel.Tuner.BrowseLocalCommand = new AsyncRelayCommand(OnBrowseLocalSource);
        _viewModel.Tuner.PlayLocalCommand = new AsyncRelayCommand(OnPlayLocal);
        _viewModel.Tuner.UpdateLocalOptionsCommand = new RelayCommand(OnLocalPlaybackOptionsChanged);
        _viewModel.Tuner.ToggleRecordingCommand = new AsyncRelayCommand(OnTunerRecordingCheckClick);
        _viewModel.Favorites.RefreshCommand = new AsyncRelayCommand(OnFavoriteRefresh);
        _viewModel.Favorites.AddCommand = new AsyncRelayCommand(OnFavoriteAdd);
        _viewModel.Discover.ScanLanCommand = new AsyncRelayCommand(OnScanLan);
        _viewModel.Discover.ScanDirectoryCommand = new AsyncRelayCommand(OnScanDirectory);
        _viewModel.Discover.LoadMoreDirectoryCommand = new AsyncRelayCommand(OnLoadMoreDirectory);
        _viewModel.Discover.TuneSelectedCommand = new AsyncRelayCommand(OnJoinSelected);
        _viewModel.Discover.PreviousPageCommand = new RelayCommand(OnStationPreviousPage);
        _viewModel.Discover.NextPageCommand = new RelayCommand(OnStationNextPage);
        _viewModel.ShowStationCommand = new RelayCommand(OnShowStation);
        _viewModel.ShowDirectoryRegistrationCommand = new RelayCommand(OnShowDirectoryRegistration);
        _viewModel.ShowCasterCommand = new RelayCommand(OnShowCaster);
        _viewModel.ShowTunerCommand = new RelayCommand(OnShowTuner);
        _viewModel.ShowFavoritesCommand = new RelayCommand(OnShowFavorites);
        _viewModel.ShowDiscoverCommand = new RelayCommand(OnShowDiscover);
        _viewModel.ShowSettingsCommand = new AsyncRelayCommand(OnShowSettings);
        _viewModel.ShowAboutCommand = new RelayCommand(OnShowAbout);
        _viewModel.StopCommand = new AsyncRelayCommand(OnStop);
    }

    private RecordingWorkspaceViewModel RecordingWorkspace(bool caster)
        => caster ? _viewModel.Caster : _viewModel.Tuner;

    private void OnShowAbout()
    {
        _viewModel.About.EnsureInitialized();
        ShowView(_viewModel.About);
    }
}
