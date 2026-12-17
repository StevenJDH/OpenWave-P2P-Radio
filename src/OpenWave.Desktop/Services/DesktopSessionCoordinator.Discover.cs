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

using System.Collections.ObjectModel;
using OpenWave.Desktop.ViewModels;
using OpenWave.Network.Discovery;
using OpenWave.Network.Nodes;

namespace OpenWave.Desktop.Services;

internal sealed partial class DesktopSessionCoordinator
{
    private CancellationTokenSource? _scanCancellation;
    private bool _scanSupersededByDirectory;
    private DateTimeOffset _scanEndsAt;
    private readonly StationDiscoveryCatalog _stations = new();
    private readonly Dictionary<DiscoveredStationGroup, DiscoveryTreeItemViewModel> _stationItems = [];
    private readonly ObservableCollection<DiscoveryTreeItemViewModel> _visibleStationItems = [];
    private int _stationPage = 1;
    private int _stationPageSize = 25;
    // A saved Discover URL alone never opts a listener into background directory requests.
    private readonly Dictionary<(Guid StationId, string PublicKey), string> _directoryBrowseSources = [];

    private void OnShowDiscover() => ShowView(_viewModel.Discover);

    private async Task OnScanLan()
    {
        try
        {
            await ScanLanAsync();
        }
        catch (Exception ex)
        {
            _viewModel.Discover.SetLanScanStatus($"LAN discovery error: {ex.Message}");
        }
    }

    private async Task ScanLanAsync()
    {
        if (_scanCancellation is not null)
        {
            return;
        }

        var listener = ActiveDiscoveryListener();
        var sessionToken = _session?.Token ?? CancellationToken.None;

        ResetDirectoryBrowse();
        _viewModel.Discover.SetDirectoryBrowseStatus(null);
        ClearDiscoveredStations();

        using var scan = new CancellationTokenSource(TimeSpan.FromSeconds(8));

        _scanCancellation = scan;
        _scanEndsAt = DateTimeOffset.UtcNow.AddSeconds(8);
        _viewModel.Discover.CanScanLan = false;
        UpdateScanCountdown();

        string? failure = null;
        bool synchronize;

        try
        {
            await foreach (var station in LanDiscovery.ListenAsync(scan.Token))
            {
                if (scan.IsCancellationRequested)
                {
                    break;
                }

                AddStation(station);
            }
        }
        catch (OperationCanceledException) when (scan.IsCancellationRequested)
        {
            // Expected cancellation when the LAN scan stops.
        }
        catch (Exception ex)
        {
            failure = $"LAN discovery error: {ex.Message}";
        }
        finally
        {
            synchronize = !_scanSupersededByDirectory && failure is null;
            _scanCancellation = null;
            _viewModel.Discover.SetLanScanStatus(_scanSupersededByDirectory ? null : failure ?? LanScanCompletionText());
            _scanSupersededByDirectory = false;
            UpdateSessionUi();
        }

        if (synchronize)
        {
            await SynchronizeDiscoveredCandidatesAsync(listener,
                _stations.Stations.SelectMany(group => group.Endpoints), sessionToken);
        }
    }

    private string LanScanCompletionText()
        => _stations.Stations.Count == 0
            ? "Scan complete: no stations found. Check UDP 43121 and multicast isolation."
            : $"Scan complete: {_stations.Stations.Count} station(s) discovered.";

    private void UpdateScanCountdown()
    {
        if (_scanCancellation is null || _scanSupersededByDirectory)
        {
            return;
        }

        var remaining = Math.Max(0, (int)Math.Ceiling((_scanEndsAt - DateTimeOffset.UtcNow).TotalSeconds));

        _viewModel.Discover.SetLanScanStatus($"Scanning LAN… {remaining}s remaining");
    }

    private RadioNode? ActiveDiscoveryListener()
        => !_closing && _sessionKind == SessionKind.Listening ? _node : null;

    private async Task SynchronizeDiscoveredCandidatesAsync(RadioNode? listener,
        IEnumerable<StationAnnouncement> announcements, CancellationToken ct)
    {
        if (listener is null || _closing || ct.IsCancellationRequested || !ReferenceEquals(listener, _node))
        {
            return;
        }

        // A manual browse never starts or reconfigures the background directory candidate worker.
        try
        {
            await listener.AddDiscoveredCandidatesAsync(announcements, ct,
                message => System.Diagnostics.Trace.TraceWarning(message));
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            // Expected cancellation while importing discovered candidates.
        }
    }

    private async Task OnJoinSelected()
        => await GuardAsync(async () =>
        {
            if (_viewModel.Discover.SelectedStation is not DiscoveryTreeItemViewModel selected)
            {
                throw new InvalidOperationException("Select a station or one of its endpoints first.");
            }

            var ordered = selected.Group.OrderedEndpoints(selected.Endpoint);
            var primary = ordered[0].ToInvite();
            var alternatives = ordered.Skip(1).Select(endpoint => endpoint.ToInvite()).ToArray();
            var useDirectoryCandidates = _directoryBrowseSources.TryGetValue(
                (selected.Group.StationId, selected.Group.PublicKey), out var browsedUrl) &&
                string.Equals(browsedUrl, _viewModel.Discover.DirectoryUrl?.Trim(), StringComparison.Ordinal);

            _viewModel.Tuner.Invitation = primary.ToUri().ToString();
            await BeginTunerAsync(primary, selected.Group.Name, alternatives,
                browsedUrl, useDirectoryCandidates);
        });

    private void ClearDiscoveredStations()
    {
        _viewModel.Discover.SelectedStation = null;
        _stations.Clear();
        _directoryBrowseSources.Clear();
        _stationItems.Clear();
        RefreshStationBrowsePage(resetPage: true);
    }

    private void AddStation(StationAnnouncement station, bool refreshPage = true)
    {
        var (group, changed) = _stations.Add(station);

        if (!changed)
        {
            return;
        }

        if (!_stationItems.TryGetValue(group, out var item))
        {
            item = new DiscoveryTreeItemViewModel(group);
            _stationItems.Add(group, item);
        }

        item.Refresh();
        item.SetFavorite(_favoriteRows.Any(row => row.Station.StationId == group.StationId &&
            string.Equals(row.Station.PublicKey, group.PublicKey, StringComparison.Ordinal)));

        if (refreshPage)
        {
            RefreshStationBrowsePage();
        }
    }

    private void RefreshStationBrowsePage(bool resetPage = false)
    {
        if (resetPage)
        {
            _stationPage = 1;
        }

        var page = _directoryBrowseUrl is null
            ? StationBrowseFilter.GetPage(_stations.Stations, _viewModel.Discover.SearchText, _stationPage, _stationPageSize)
            : StationBrowseFilter.GetCachedPage(_stations.Stations, _stationPage, _stationPageSize);

        _stationPage = page.PageNumber;

        var visible = page.Stations.Select(station => _stationItems[station]).ToArray();

        if (_viewModel.Discover.SelectedStation is DiscoveryTreeItemViewModel selected &&
            !visible.Any(item => ReferenceEquals(item.Group, selected.Group)))
        {
            _viewModel.Discover.SelectedStation = null;
        }

        UpdateVisibleStationItems(visible);
        _viewModel.Discover.StationPageSummaryText = page.TotalCount == 0
            ? string.IsNullOrWhiteSpace(_viewModel.Discover.SearchText)
                ? "No stations discovered yet."
                : "No matching stations."
            : $"Showing {page.FirstItem}–{page.LastItem} of {page.TotalCount} stations";

        if (_directoryBrowseUrl is not null && page.TotalCount > 0)
        {
            _viewModel.Discover.StationPageSummaryText = $"Showing {page.FirstItem}–{page.LastItem} of {page.TotalCount} cached stations";
        }

        _viewModel.Discover.StationEmptyMessageText = string.IsNullOrWhiteSpace(_viewModel.Discover.SearchText)
            ? "No stations discovered yet."
            : "No matching stations. Try another name or station ID.";
        _viewModel.Discover.ShowStationEmptyMessage = page.TotalCount == 0;
        _viewModel.Discover.ShowStationPager = page.PageCount > 1;
        _viewModel.Discover.StationPageIndicatorText = $"Page {page.PageNumber} of {page.PageCount}";
        _viewModel.Discover.CanStationPreviousPage = page.PageNumber > 1;
        _viewModel.Discover.CanStationNextPage = page.PageNumber < page.PageCount;
        UpdateDiscoverSelectionUi();
        UpdateDirectoryBrowseControls();
    }

    private void UpdateVisibleStationItems(IReadOnlyList<DiscoveryTreeItemViewModel> visible)
    {
        for (var index = 0; index < visible.Count; index++)
        {
            if (index >= _visibleStationItems.Count)
            {
                _visibleStationItems.Add(visible[index]);
                continue;
            }

            if (ReferenceEquals(_visibleStationItems[index], visible[index]))
            {
                continue;
            }

            var currentIndex = _visibleStationItems.IndexOf(visible[index]);

            if (currentIndex < 0)
            {
                _visibleStationItems.Insert(index, visible[index]);
            }
            else
            {
                _visibleStationItems.Move(currentIndex, index);
            }
        }

        while (_visibleStationItems.Count > visible.Count)
        {
            _visibleStationItems.RemoveAt(_visibleStationItems.Count - 1);
        }
    }

    private void OnStationPageSizeChanged()
    {
        _stationPageSize = _viewModel.Discover.PageSizeIndex switch
        {
            0 => 10,
            2 => 50,
            _ => 25
        };
        RefreshStationBrowsePage(resetPage: true);
    }

    private void OnStationPreviousPage()
    {
        _stationPage--;
        RefreshStationBrowsePage();
    }

    private void OnStationNextPage()
    {
        _stationPage++;
        RefreshStationBrowsePage();
    }

    private void UpdateDiscoverSelectionUi()
    {
        var hasSelection = !_transitioning && _viewModel.Discover.SelectedStation is DiscoveryTreeItemViewModel;

        _viewModel.Discover.CanTuneSelectedStation = hasSelection;

        foreach (var item in _stationItems.Values)
        {
            item.SetFavoriteActionEnabled(!_transitioning);
        }
    }
}
