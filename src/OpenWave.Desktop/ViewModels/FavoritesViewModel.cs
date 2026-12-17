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

public sealed class FavoritesViewModel : WorkspaceViewModel
{

    private bool _canFavoriteRefresh = true;
    public bool CanFavoriteRefresh
    {
        get => _canFavoriteRefresh;
        set => SetProperty(ref _canFavoriteRefresh, value);
    }

    private bool? _includeLanScan = true;
    public bool? IncludeLanScan
    {
        get => _includeLanScan;
        set => SetProperty(ref _includeLanScan, value);
    }

    private string? _favoriteMessageText = "Refresh is manual, with no background directory polling.";
    public string? FavoriteMessageText
    {
        get => _favoriteMessageText;
        set => SetProperty(ref _favoriteMessageText, value);
    }

    private bool _showFavoritesEmptyText = true;
    public bool ShowFavoritesEmptyText
    {
        get => _showFavoritesEmptyText;
        set => SetProperty(ref _showFavoritesEmptyText, value);
    }

    private System.Collections.IEnumerable? _stations = null;
    public System.Collections.IEnumerable? Stations
    {
        get => _stations;
        set => SetProperty(ref _stations, value);
    }

    private string? _invitation = null;
    public string? Invitation
    {
        get => _invitation;
        set => SetProperty(ref _invitation, value);
    }

    private string? _stationName = null;
    public string? StationName
    {
        get => _stationName;
        set => SetProperty(ref _stationName, value);
    }

    private string? _directoryUrl = null;
    public string? DirectoryUrl
    {
        get => _directoryUrl;
        set => SetProperty(ref _directoryUrl, value);
    }

    private bool _canFavoriteAdd = true;
    public bool CanFavoriteAdd
    {
        get => _canFavoriteAdd;
        set => SetProperty(ref _canFavoriteAdd, value);
    }

    public ICommand RefreshCommand { get; internal set; } = RelayCommand.Unavailable;

    public ICommand AddCommand { get; internal set; } = RelayCommand.Unavailable;

    public ICommand JoinFavoriteCommand { get; internal set; } = RelayCommand.Unavailable;
    public ICommand RemoveFavoriteCommand { get; internal set; } = RelayCommand.Unavailable;
}
