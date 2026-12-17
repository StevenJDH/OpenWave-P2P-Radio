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

public sealed class DiscoverViewModel : WorkspaceViewModel
{

    private string? _directoryUrl = null;
    public string? DirectoryUrl
    {
        get => _directoryUrl;
        set => SetProperty(ref _directoryUrl, value);
    }

    private bool _canScanLan = true;
    public bool CanScanLan
    {
        get => _canScanLan;
        set => SetProperty(ref _canScanLan, value);
    }

    private bool _canScanDirectory = true;
    public bool CanScanDirectory
    {
        get => _canScanDirectory;
        set => SetProperty(ref _canScanDirectory, value);
    }

    private const string ReadyStatus = "Ready to scan nearby stations.";
    private string? _lanScanStatus = ReadyStatus;
    private string? _directoryBrowseStatus;
    private string _discoveryStatusText = ReadyStatus;
    public string DiscoveryStatusText => _discoveryStatusText;

    internal void SetLanScanStatus(string? value)
    {
        _lanScanStatus = value;
        UpdateDiscoveryStatus();
    }

    internal void SetDirectoryBrowseStatus(string? value)
    {
        _directoryBrowseStatus = value;
        UpdateDiscoveryStatus();
    }

    // A LAN scan can continue while a directory request is pending or fails.
    // Keep their feedback independent so the countdown cannot hide a directory error.
    private void UpdateDiscoveryStatus()
        => SetProperty(ref _discoveryStatusText, string.Join(Environment.NewLine,
            new[] { _lanScanStatus, _directoryBrowseStatus }.Where(text => !string.IsNullOrEmpty(text))),
            nameof(DiscoveryStatusText));

    private string? _searchText = null;
    public string? SearchText
    {
        get => _searchText;
        set => SetProperty(ref _searchText, value);
    }

    private int _pageSizeIndex = 1;
    public int PageSizeIndex
    {
        get => _pageSizeIndex;
        set => SetProperty(ref _pageSizeIndex, value);
    }

    private string? _stationPageSummaryText = "No stations discovered yet.";
    public string? StationPageSummaryText
    {
        get => _stationPageSummaryText;
        set => SetProperty(ref _stationPageSummaryText, value);
    }

    private System.Collections.IEnumerable? _stations = null;
    public System.Collections.IEnumerable? Stations
    {
        get => _stations;
        set => SetProperty(ref _stations, value);
    }

    private object? _selectedStation = null;
    public object? SelectedStation
    {
        get => _selectedStation;
        set => SetProperty(ref _selectedStation, value);
    }

    private string? _stationEmptyMessageText = "No stations discovered yet.";
    public string? StationEmptyMessageText
    {
        get => _stationEmptyMessageText;
        set => SetProperty(ref _stationEmptyMessageText, value);
    }

    private bool _showStationEmptyMessage = true;
    public bool ShowStationEmptyMessage
    {
        get => _showStationEmptyMessage;
        set => SetProperty(ref _showStationEmptyMessage, value);
    }

    private bool _showStationPager = false;
    public bool ShowStationPager
    {
        get => _showStationPager;
        set => SetProperty(ref _showStationPager, value);
    }

    private bool _canStationPreviousPage = true;
    public bool CanStationPreviousPage
    {
        get => _canStationPreviousPage;
        set => SetProperty(ref _canStationPreviousPage, value);
    }

    private string? _stationPageIndicatorText = null;
    public string? StationPageIndicatorText
    {
        get => _stationPageIndicatorText;
        set => SetProperty(ref _stationPageIndicatorText, value);
    }

    private bool _canStationNextPage = true;
    public bool CanStationNextPage
    {
        get => _canStationNextPage;
        set => SetProperty(ref _canStationNextPage, value);
    }

    private bool _canTuneSelectedStation = true;
    public bool CanTuneSelectedStation
    {
        get => _canTuneSelectedStation;
        set => SetProperty(ref _canTuneSelectedStation, value);
    }

    public ICommand ScanLanCommand { get; internal set; } = RelayCommand.Unavailable;

    public ICommand ScanDirectoryCommand { get; internal set; } = RelayCommand.Unavailable;

    private bool _showLoadMoreDirectory;
    public bool ShowLoadMoreDirectory
    {
        get => _showLoadMoreDirectory;
        set => SetProperty(ref _showLoadMoreDirectory, value);
    }

    private bool _canLoadMoreDirectory;
    public bool CanLoadMoreDirectory
    {
        get => _canLoadMoreDirectory;
        set => SetProperty(ref _canLoadMoreDirectory, value);
    }

    public ICommand LoadMoreDirectoryCommand { get; internal set; } = RelayCommand.Unavailable;

    public ICommand TuneSelectedCommand { get; internal set; } = RelayCommand.Unavailable;

    public ICommand PreviousPageCommand { get; internal set; } = RelayCommand.Unavailable;

    public ICommand NextPageCommand { get; internal set; } = RelayCommand.Unavailable;

    public ICommand ToggleDiscoveredFavoriteCommand { get; internal set; } = RelayCommand.Unavailable;
}
