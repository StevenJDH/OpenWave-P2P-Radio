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

using OpenWave.Network.Directory;
using OpenWave.Network.Nodes;

namespace OpenWave.Desktop.Services;

internal sealed partial class DesktopSessionCoordinator
{
    private const int DirectoryBatchSize = DirectoryBrowseLimits.MaximumGroups;
    private const int MaximumDirectoryBatches = 4;
    private CancellationTokenSource? _directoryBrowseCancellation;
    private string? _pendingDirectoryUrl;
    private bool _pendingManualLookup;
    private string? _directoryBrowseUrl;
    private string _directorySearch = string.Empty;
    private int _directoryPage;
    private int _directoryTotal;
    private bool _directoryTruncatedEndpoints;

    private string CurrentDirectoryUrl => _viewModel.Discover.DirectoryUrl?.Trim() ?? string.Empty;
    private string CurrentDirectorySearch => _viewModel.Discover.SearchText?.Trim() ?? string.Empty;

    private Task OnScanDirectory()
        => BrowseDirectoryAsync(CurrentDirectoryUrl, CurrentDirectorySearch, 1, debounce: false, manual: true);

    private Task OnLoadMoreDirectory()
        => CanLoadMoreDirectory() ? BrowseDirectoryAsync(_directoryBrowseUrl!, _directorySearch,
            _directoryPage + 1, debounce: false, manual: false) : Task.CompletedTask;

    private bool CanLoadMoreDirectory()
        => !_closing && !IsTransitioning && _directoryBrowseCancellation is null && _directoryBrowseUrl is not null &&
            _directoryPage < MaximumDirectoryBatches && _directoryTotal > _directoryPage * DirectoryBatchSize &&
            string.Equals(_directorySearch, CurrentDirectorySearch, StringComparison.Ordinal) &&
            string.Equals(_directoryBrowseUrl, CurrentDirectoryUrl, StringComparison.Ordinal);

    private void UpdateDirectoryBrowseControls()
    {
        _viewModel.Discover.ShowLoadMoreDirectory = _directoryBrowseUrl is not null &&
            _directoryPage < MaximumDirectoryBatches && _directoryTotal > _directoryPage * DirectoryBatchSize;
        _viewModel.Discover.CanLoadMoreDirectory = CanLoadMoreDirectory();
    }

    private void ResetDirectoryBrowse()
    {
        CancelDirectoryBrowse();
        _directoryBrowseUrl = null;
        _directorySearch = string.Empty;
        _directoryPage = 0;
        _directoryTotal = 0;
        _directoryTruncatedEndpoints = false;
        UpdateDirectoryBrowseControls();
    }

    private void CancelDirectoryBrowse()
    {
        var previous = _directoryBrowseCancellation;

        _directoryBrowseCancellation = null;
        _pendingDirectoryUrl = null;
        _pendingManualLookup = false;
        previous?.Cancel();
    }

    private void OnDirectoryUrlChanged()
    {
        if (_directoryBrowseUrl is null && _directoryBrowseCancellation is null)
        {
            return;
        }

        if (string.Equals(_pendingDirectoryUrl ?? _directoryBrowseUrl, CurrentDirectoryUrl, StringComparison.Ordinal))
        {
            return;
        }

        var hadDirectoryResults = _directoryBrowseUrl is not null;

        ResetDirectoryBrowse();

        if (hadDirectoryResults)
        {
            ClearDiscoveredStations();
        }

        _viewModel.Discover.SetDirectoryBrowseStatus("Browse directory to search the new URL.");
        UpdateSessionUi();
    }

    private void OnStationSearchChanged()
    {
        if (_closing)
        {
            return;
        }

        string? url = _pendingDirectoryUrl ?? _directoryBrowseUrl;

        if (url is not null && string.Equals(url, CurrentDirectoryUrl, StringComparison.Ordinal))
        {
            _ = BrowseDirectoryAsync(
                url,
                CurrentDirectorySearch,
                1,
                debounce: true,
                manual: _pendingManualLookup || _directoryBrowseUrl is null);

            return;
        }

        RefreshStationBrowsePage(resetPage: true);
    }

    private async Task BrowseDirectoryAsync(string url, string search, int page, bool debounce, bool manual)
    {
        if (_closing)
        {
            return;
        }

        CancelDirectoryBrowse();

        using var request = new CancellationTokenSource();

        _directoryBrowseCancellation = request;
        _pendingDirectoryUrl = url;
        _pendingManualLookup = manual;

        var listener = ActiveDiscoveryListener();
        var sessionToken = _session?.Token ?? CancellationToken.None;

        try
        {
            if (_scanCancellation is null)
            {
                _viewModel.Discover.SetLanScanStatus(null);
            }

            _viewModel.Discover.SetDirectoryBrowseStatus(page > 1 ? "Loading more stations…" : "Browsing directory…");
            UpdateDirectoryBrowseControls();

            if (debounce)
            {
                await Task.Delay(TimeSpan.FromMilliseconds(400), request.Token);
            }

            var directory = CreateDirectoryClient(url)
                ?? throw new InvalidOperationException("Enter an HTTPS directory URL (HTTP allowed on localhost).");
            var result = await directory.BrowseAsync(search, page, DirectoryBatchSize, request.Token);

            request.Token.ThrowIfCancellationRequested();

            if (_closing)
            {
                return;
            }

            ApplyDirectoryPage(url, search, result);
            await TryImportDirectoryBrowseRoutesAsync(directory, result, listener, manual, sessionToken, request.Token);
        }
        catch (OperationCanceledException) when (request.IsCancellationRequested)
        {
            // Expected cancellation of the directory browse request.
        }
        catch (Exception ex)
        {
            if (!_closing && !request.IsCancellationRequested)
            {
                _viewModel.Discover.SetDirectoryBrowseStatus($"Directory browse error: {ex.Message}. Previous results retained.");
            }
        }
        finally
        {
            // A superseded response must not clear the newer request or its progress.
            if (ReferenceEquals(_directoryBrowseCancellation, request))
            {
                _directoryBrowseCancellation = null;
                _pendingDirectoryUrl = null;
                _pendingManualLookup = false;

                if (!_closing)
                {
                    UpdateSessionUi();
                }
            }
        }
    }

    private void ApplyDirectoryPage(string url, string search, DirectoryStationPage result)
    {
        if (_scanCancellation is not null)
        {
            _scanSupersededByDirectory = true;
            _scanCancellation.Cancel();
        }

        _directoryBrowseUrl = url;
        _directorySearch = search;
        _directoryPage = result.PageNumber;
        _directoryTotal = result.TotalCount;

        if (result.PageNumber == 1)
        {
            _directoryTruncatedEndpoints = false;
            ClearDiscoveredStations();
        }

        foreach (var group in result.Stations)
        {
            AppendDirectoryGroup(group, url);
        }

        _viewModel.Discover.SetLanScanStatus(null);
        RefreshStationBrowsePage();

        string status = $"Cached {_stations.Stations.Count} station(s), and the directory reported {_directoryTotal} match(es).";

        if (_directoryPage >= MaximumDirectoryBatches && _directoryTotal > _directoryPage * DirectoryBatchSize)
        {
            status += " Result limit reached. Refine the filter for more matches.";
        }

        if (_directoryTruncatedEndpoints)
        {
            status += " Some stations have additional endpoints.";
        }

        _viewModel.Discover.SetDirectoryBrowseStatus(status);
    }

    private void AppendDirectoryGroup(DirectoryStationGroup group, string url)
    {
        var first = group.Items[0].Announcement;
        var identity = (first.StationId, first.PublicKey);

        // Explicit Load more extends the local snapshot. It never replaces already
        // cached identities even if the live directory shifted between requests.
        if (_directoryBrowseSources.ContainsKey(identity))
        {
            return;
        }

        foreach (var item in group.Items)
        {
            AddStation(item.Announcement, refreshPage: false);
        }

        _directoryBrowseSources[identity] = url;
        _directoryTruncatedEndpoints |= group.HasMoreEndpoints;
    }

    private static bool NeedsActiveStationLookup(DirectoryStationPage result, RadioNode listener, int matchingCount)
        => matchingCount == 0 || result.Stations.Any(group => group.HasMoreEndpoints &&
            group.Items[0].Announcement.StationId == listener.StationId &&
            group.Items[0].Announcement.PublicKey == listener.StationPublicKey);

    private async Task TryImportDirectoryBrowseRoutesAsync(DirectoryClient directory, DirectoryStationPage result,
        RadioNode? listener, bool manual, CancellationToken sessionToken, CancellationToken requestToken)
    {
        try
        {
            await ImportDirectoryBrowseRoutesAsync(directory, result, listener, manual, sessionToken, requestToken);
        }
        catch (OperationCanceledException) when (sessionToken.IsCancellationRequested || requestToken.IsCancellationRequested)
        {
            // Expected cancellation of the session or directory browse request.
        }
        catch (Exception ex)
        {
            System.Diagnostics.Trace.TraceWarning($"Directory route import failed: {ex.Message}");
        }
    }

    private async Task ImportDirectoryBrowseRoutesAsync(DirectoryClient directory, DirectoryStationPage result,
        RadioNode? listener, bool manual, CancellationToken sessionToken, CancellationToken requestToken)
    {
        if (listener is null || _closing || sessionToken.IsCancellationRequested || !ReferenceEquals(listener, _node))
        {
            return;
        }

        using var stop = CancellationTokenSource.CreateLinkedTokenSource(sessionToken, requestToken);
        var matching = result.Stations.SelectMany(group => group.Items).Select(item => item.Announcement)
            .Where(item => item.StationId == listener.StationId && item.PublicKey == listener.StationPublicKey).ToList();

        if (manual && NeedsActiveStationLookup(result, listener, matching.Count))
        {
            // A filtered or bounded browse must still discover the active station's
            // routes, without starting or changing the background directory worker.
            try
            {
                var lookup = await directory.LookupAsync([(listener.StationId, listener.StationPublicKey)], stop.Token);

                matching.AddRange(lookup.Stations.SelectMany(group => group.Items).Select(item => item.Announcement));
            }
            catch (Exception ex) when (ex is HttpRequestException or OperationCanceledException)
            {
                if (!stop.IsCancellationRequested)
                {
                    System.Diagnostics.Trace.TraceWarning($"Active station directory lookup failed: {ex.Message}");
                }
            }
        }

        if (!stop.IsCancellationRequested)
        {
            await SynchronizeDiscoveredCandidatesAsync(listener, matching, stop.Token);
        }
    }
}
