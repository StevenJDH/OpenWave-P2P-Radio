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
using OpenWave.Desktop.Models;
using OpenWave.Desktop.ViewModels;
using OpenWave.Network.Discovery;
using OpenWave.Protocol.Identity;
using System.Linq;

namespace OpenWave.Desktop.Services;

internal sealed partial class DesktopSessionCoordinator
{
    private readonly FavoriteStationStore _favoriteStore;
    private readonly ObservableCollection<FavoriteStationRowViewModel> _favoriteRows = [];
    private CancellationTokenSource? _favoriteRefreshCancellation;
    private (Guid StationId, string PublicKey)? _activeFavoriteIdentity;
    private string? _activeFavoriteDirectory;
    private DateTimeOffset _favoriteJoinStartedUtc;

    private void InitializeFavorites()
    {
        _viewModel.Favorites.Stations = _favoriteRows;

        foreach (var favorite in _favoriteStore.Load())
        {
            _favoriteRows.Add(new FavoriteStationRowViewModel(favorite));
        }

        RefreshDiscoverFavoriteStates();
        UpdateFavoritesUi();
    }

    private void OnShowFavorites() => ShowView(_viewModel.Favorites);

    private void UpdateFavoritesUi()
    {
        _viewModel.Favorites.CanFavoriteAdd = !IsTransitioning;
        _viewModel.Favorites.CanFavoriteRefresh = !IsTransitioning &&
            _favoriteRefreshCancellation is null && _favoriteRows.Count > 0;
        UpdateTunerFavoriteStar();
        _viewModel.Favorites.ShowFavoritesEmptyText = _favoriteRows.Count == 0;

        var canJoin = !IsTransitioning && _sessionKind is not (SessionKind.Live or SessionKind.Recast);

        foreach (var row in _favoriteRows)
        {
            row.SetActions(canJoin, !IsTransitioning);
        }
    }

    private void UpdateTunerFavoriteStar()
    {
        if (!StationInvite.TryParse(_viewModel.Tuner.Invitation, out var invite) ||
            invite is null || !invite.IsValid())
        {
            _viewModel.Tuner.CanTunerFavorite = false;
            _host.SetTunerFavoriteVisual(false, "Enter a valid station invitation");

            return;
        }

        var isFavorite = _favoriteRows.Any(row => row.Station.Matches(invite));

        _viewModel.Tuner.CanTunerFavorite = !IsTransitioning;
        _host.SetTunerFavoriteVisual(isFavorite, isFavorite ? "Remove from Favorites" : "Add to Favorites");
    }

    private static string DefaultFavoriteName(Guid id) => $"Station {id.ToString("N")[..8]}";

    private void SaveFavorite(StationInvite invite, string? name, string? directoryText,
        IEnumerable<StationInvite>? endpoints, bool renameExisting)
    {
        string directory = directoryText?.Trim() ?? string.Empty;
        string requestedName = name?.Trim() ?? string.Empty;

        ValidateFavorite(invite, directory, requestedName);

        var existing = _favoriteRows.FirstOrDefault(row => row.Station.Matches(invite));

        if (existing is null && _favoriteRows.Count >= FavoriteStationStore.MaxFavorites)
        {
            throw new InvalidOperationException("The favorites limit of 100 stations has been reached.");
        }

        var next = existing?.Station.Copy() ?? new FavoriteStation
        {
            StationId = invite.StationId,
            PublicKey = invite.PublicKey,
            OriginalInvite = invite.ToUri().ToString()
        };

        // A custom name changes only when the user explicitly supplies a replacement.
        if (existing is null || (renameExisting && requestedName.Length > 0) ||
            string.Equals(next.Name, DefaultFavoriteName(invite.StationId), StringComparison.Ordinal))
        {
            next.Name = ResolveFavoriteName(invite, requestedName);
        }

        if (!string.IsNullOrEmpty(directory))
        {
            next.DirectoryUrl = directory;
        }

        next.AddCandidate(invite);

        if (endpoints is not null)
        {
            foreach (var endpoint in endpoints)
            {
                next.AddCandidate(endpoint);
            }
        }

        PersistFavorite(existing, next);
        RefreshDiscoverFavoriteStates();
        UpdateFavoritesUi();
        _viewModel.Favorites.FavoriteMessageText = existing is null
            ? $"Added favorite: {next.Name}."
            : $"Already in favorites: {next.Name}.";
        _viewModel.ConnectionStatus = _viewModel.Favorites.FavoriteMessageText;
    }

    private static void ValidateFavorite(StationInvite invite, string directory, string requestedName)
    {
        if (!invite.IsValid())
        {
            throw new FormatException("Invalid station invitation.");
        }

        if (directory.Length > 0 && CreateDirectoryClient(directory) is null)
        {
            throw new FormatException("Favorite directory must use HTTPS (or HTTP on localhost).");
        }

        if (directory.Length > 512)
        {
            throw new ArgumentException("Directory URL is too long.");
        }

        if (requestedName.Length > 80)
        {
            throw new ArgumentException("Favorite name must be 80 characters or fewer.");
        }
    }

    private string ResolveFavoriteName(StationInvite invite, string requestedName)
    {
        if (requestedName.Length > 0)
        {
            return requestedName;
        }

        // Invitations do not carry a name. Reuse a matching Discover advertisement
        // when no name was entered, but never trust a different station identity.
        string discoveredName = _stations.Stations.FirstOrDefault(group =>
            group.StationId == invite.StationId &&
            string.Equals(group.PublicKey, invite.PublicKey, StringComparison.Ordinal))?.Name.Trim() ?? string.Empty;

        return discoveredName.Length is > 0 and <= 80 ? discoveredName : DefaultFavoriteName(invite.StationId);
    }

    private void PersistFavorite(FavoriteStationRowViewModel? existing, FavoriteStation next)
    {
        // Save first so an I/O failure cannot appear as a successfully added favorite.
        var all = _favoriteRows.Select(row => ReferenceEquals(row, existing) ? next : row.Station).ToList();

        if (existing is null)
        {
            all.Add(next);
        }

        _favoriteStore.Save(all);

        if (existing is null)
        {
            _favoriteRows.Add(new FavoriteStationRowViewModel(next));
        }
        else
        {
            existing.Replace(next);
        }
    }

    private async Task OnFavoriteAdd()
        => await GuardAsync(() =>
        {
            if (!StationInvite.TryParse(_viewModel.Favorites.Invitation, out var invite) || invite is null)
            {
                throw new FormatException("Enter a valid openwave://join/... invitation.");
            }

            SaveFavorite(invite, _viewModel.Favorites.StationName, _viewModel.Favorites.DirectoryUrl, null,
                renameExisting: true);
            _viewModel.Favorites.Invitation = string.Empty;
            _viewModel.Favorites.StationName = string.Empty;

            return Task.CompletedTask;
        });

    private async Task OnFavoriteToggleFromTuner()
        => await GuardAsync(() =>
        {
            if (!StationInvite.TryParse(_viewModel.Tuner.Invitation, out var invite) ||
                invite is null || !invite.IsValid())
            {
                throw new FormatException("Enter a valid station invitation in Tuner first.");
            }

            var existing = _favoriteRows.FirstOrDefault(row => row.Station.Matches(invite));

            if (existing is not null)
            {
                RemoveFavorite(existing);
                _viewModel.ConnectionStatus = _viewModel.Favorites.FavoriteMessageText;
            }
            else
            {
                SaveFavorite(invite, null, KnownFavoriteDirectory(invite), null, renameExisting: false);
            }

            return Task.CompletedTask;
        });

    private async Task OnFavoriteToggleFromDiscover(object? parameter)
        => await GuardAsync(() =>
        {
            // Use the clicked station identity, not the TreeView selection (which can be an endpoint).
            if (parameter is not DiscoveryTreeItemViewModel { IsStation: true } item ||
                !_stationItems.TryGetValue(item.Group, out var current) || !ReferenceEquals(item, current))
            {
                return Task.CompletedTask;
            }

            var existing = _favoriteRows.FirstOrDefault(row =>
                row.Station.StationId == item.Group.StationId &&
                string.Equals(row.Station.PublicKey, item.Group.PublicKey, StringComparison.Ordinal));

            if (existing is not null)
            {
                RemoveFavorite(existing);
                _viewModel.ConnectionStatus = _viewModel.Favorites.FavoriteMessageText;

                return Task.CompletedTask;
            }

            var ordered = item.Group.OrderedEndpoints(null);

            if (ordered.Length == 0)
            {
                throw new InvalidOperationException("No endpoints are available for this station.");
            }

            _directoryBrowseSources.TryGetValue(
                (item.Group.StationId, item.Group.PublicKey), out var directory);
            SaveFavorite(ordered[0].ToInvite(), item.Group.Name, directory,
                ordered.Skip(1).Select(endpoint => endpoint.ToInvite()), renameExisting: false);

            return Task.CompletedTask;
        });

    private void RemoveFavorite(FavoriteStationRowViewModel row)
    {
        _favoriteStore.Save(_favoriteRows.Where(other => !ReferenceEquals(other, row))
            .Select(other => other.Station));
        _favoriteRows.Remove(row);
        _viewModel.Favorites.FavoriteMessageText = $"Removed favorite: {row.Name}.";
        RefreshDiscoverFavoriteStates();
        UpdateFavoritesUi();
    }

    private void RefreshDiscoverFavoriteStates()
    {
        var identities = _favoriteRows.Select(row => (row.Station.StationId, row.Station.PublicKey))
            .ToHashSet();

        foreach (var item in _stationItems.Values)
        {
            item.SetFavorite(identities.Contains((item.Group.StationId, item.Group.PublicKey)));
        }
    }

    private async Task OnFavoriteRemove(object? parameter)
        => await GuardAsync(async () =>
        {
            if (parameter is not FavoriteStationRowViewModel row || !_favoriteRows.Contains(row))
            {
                return;
            }

            if (!await _host.ConfirmFavoriteRemovalAsync(row.Name))
            {
                return;
            }

            if (!_closing && _favoriteRows.Contains(row))
            {
                RemoveFavorite(row);
            }
        });

    private async Task OnFavoriteJoin(object? parameter)
        => await GuardAsync(async () =>
        {
            if (parameter is not FavoriteStationRowViewModel row || !_favoriteRows.Contains(row))
            {
                return;
            }

            var candidates = row.Station.Candidates();

            if (candidates.Length == 0)
            {
                throw new InvalidOperationException("No valid endpoints remain for this favorite.");
            }

            _viewModel.Tuner.Invitation = candidates[0].ToUri().ToString();

            try
            {
                await BeginTunerAsync(candidates[0], row.Name, candidates.Skip(1).ToArray());
                row.SetStatus(FavoriteAvailability.Checking);
            }
            catch (Exception error)
            {
                row.SetStatus(error is System.Net.Sockets.SocketException or TimeoutException
                    ? FavoriteAvailability.Unreachable : FavoriteAvailability.Unknown);

                throw;
            }
        });

    private string? KnownFavoriteDirectory(StationInvite invite)
    {
        return FavoriteDirectoryRefresh.ResolveKnownDirectory((invite.StationId, invite.PublicKey),
            _activeFavoriteIdentity, _activeFavoriteDirectory, _directoryBrowseSources);
    }

    private void SetActiveFavoriteStation(StationInvite invite, string? discoveredDirectory)
    {
        _activeFavoriteIdentity = (invite.StationId, invite.PublicKey);
        _activeFavoriteDirectory = discoveredDirectory;
        _favoriteJoinStartedUtc = DateTimeOffset.UtcNow;

        foreach (var row in _favoriteRows.Where(row => row.Station.Matches(invite)))
        {
            row.SetStatus(FavoriteAvailability.Checking);
        }
    }

    private void ResetFavoriteListeningStatus()
    {
        if (_activeFavoriteIdentity is not { } identity)
        {
            return;
        }

        foreach (var row in _favoriteRows)
        {
            if (row.Station.StationId == identity.StationId && row.Station.PublicKey == identity.PublicKey)
            {
                row.ResetAfterListening();
            }
        }

        _activeFavoriteIdentity = null;
        _activeFavoriteDirectory = null;
    }

    private void RefreshFavoriteListeningStatus()
    {
        if (_sessionKind != SessionKind.Listening || _node is null ||
            _activeFavoriteIdentity is not { } identity)
        {
            return;
        }

        var row = _favoriteRows.FirstOrDefault(item => item.Station.StationId == identity.StationId &&
            item.Station.PublicKey == identity.PublicKey);

        if (row is null)
        {
            return;
        }

        var last = Interlocked.Read(ref _lastVerifiedAudioUtcTicks);
        var now = DateTime.UtcNow;
        var sinceAudio = last <= 0 ? TimeSpan.MaxValue : TimeSpan.FromTicks(now.Ticks - last);
        var connection = _node.Status;

        if (sinceAudio > TimeSpan.FromSeconds(5))
        {
            var noResponse = !connection.Connected &&
                DateTimeOffset.UtcNow - _favoriteJoinStartedUtc > TimeSpan.FromSeconds(10) &&
                sinceAudio > TimeSpan.FromSeconds(10);

            row.SetStatus(noResponse ? FavoriteAvailability.Unreachable : FavoriteAvailability.Checking);

            return;
        }

        row.SetStatus(FavoriteAvailability.Streaming);

        if (row.Station.RememberVerifiedEndpoint(connection.Parent))
        {
            try
            {
                _favoriteStore.Save(_favoriteRows.Select(item => item.Station));
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                System.Diagnostics.Trace.TraceWarning($"Favorite endpoint was not saved: {ex.Message}");
            }
        }
    }

    private async Task OnFavoriteRefresh()
    {
        if (_favoriteRefreshCancellation is not null || _favoriteRows.Count == 0)
        {
            return;
        }

        var snapshot = _favoriteRows.ToArray();
        var favorites = snapshot.Select(row => row.Station.Copy()).ToArray();
        string? fallback = _viewModel.Discover.DirectoryUrl?.Trim();
        var includeLan = _viewModel.Favorites.IncludeLanScan == true;

        MarkFavoriteRefreshStarted(snapshot, fallback, includeLan);

        if (!includeLan && !favorites.Any(station => FavoriteDirectoryRefresh.HasSource(station, fallback)))
        {
            _viewModel.Favorites.FavoriteMessageText =
                "No directory sources configured. Enable LAN scanning or configure a discovery directory.";

            return;
        }

        using var stop = new CancellationTokenSource();

        _favoriteRefreshCancellation = stop;
        _viewModel.Favorites.FavoriteMessageText = "Checking discovery sources…";
        UpdateFavoritesUi();

        try
        {
            var result = await FavoriteDirectoryRefresh.ReadAsync(favorites, fallback, ReadFavoriteBatchAsync, stop.Token);
            var lan = new List<StationAnnouncement>();
            var lanFailed = includeLan && !await TryReadFavoriteLanAsync(lan, stop.Token);

            stop.Token.ThrowIfCancellationRequested();
            ApplyFavoriteRefresh(snapshot, result, lan, fallback, includeLan, lanFailed);
        }
        catch (OperationCanceledException) when (stop.IsCancellationRequested)
        {
            // Expected cancellation of the favorites refresh.
        }
        catch (Exception ex)
        {
            _viewModel.Favorites.FavoriteMessageText = $"Favorites refresh failed: {ex.Message}";

            foreach (var row in snapshot)
            {
                if (row.Status == FavoriteAvailability.Checking)
                {
                    row.SetStatus(FavoriteAvailability.Unknown);
                }
            }
        }
        finally
        {
            _favoriteRefreshCancellation = null;

            if (!_closing)
            {
                UpdateFavoritesUi();
            }
        }
    }

    private static void MarkFavoriteRefreshStarted(IEnumerable<FavoriteStationRowViewModel> rows,
        string? fallback, bool includeLan)
    {
        foreach (var row in rows.Where(row => row.Status != FavoriteAvailability.Streaming))
        {
            row.SetStatus(includeLan || FavoriteDirectoryRefresh.HasSource(row.Station, fallback)
                ? FavoriteAvailability.Checking : FavoriteAvailability.Unknown);
        }
    }

    private async Task<bool> TryReadFavoriteLanAsync(List<StationAnnouncement> found, CancellationToken ct)
    {
        if (_scanCancellation is not null)
        {
            return false;
        }

        using var lanScan = CancellationTokenSource.CreateLinkedTokenSource(ct);

        lanScan.CancelAfter(TimeSpan.FromSeconds(8));

        try
        {
            await foreach (var announcement in _network.ListenAsync(lanScan.Token))
            {
                found.Add(announcement);
            }
        }
        catch (OperationCanceledException) when (lanScan.IsCancellationRequested && !ct.IsCancellationRequested)
        {
            // The bounded LAN scan ended. Keep the announcements collected so far.
        }
        catch (Exception ex) when (!ct.IsCancellationRequested)
        {
            System.Diagnostics.Trace.TraceWarning($"Favorite LAN scan failed: {ex.Message}");

            return false;
        }

        ct.ThrowIfCancellationRequested();

        return true;
    }

    private void ApplyFavoriteRefresh(FavoriteStationRowViewModel[] snapshot, FavoriteDirectoryResult result,
        List<StationAnnouncement> lan, string? fallback, bool includeLan, bool lanFailed)
    {
        var updates = new Dictionary<FavoriteStationRowViewModel, FavoriteStation>();
        var listed = 0;
        var associations = 0;
        var remaining = snapshot.Where(_favoriteRows.Contains).ToArray();

        foreach (var row in remaining)
        {
            var identity = (row.Station.StationId, row.Station.PublicKey);

            result.Matches.TryGetValue(identity, out var match);

            var matching = (match?.Announcements ?? []).Concat(lan.Where(item =>
                item.StationId == identity.StationId && item.PublicKey == identity.PublicKey)).ToArray();

            if (matching.Length == 0)
            {
                if (row.Status != FavoriteAvailability.Streaming)
                {
                    row.SetStatus(FavoriteAvailability.Unknown);
                }

                continue;
            }

            listed++;
            row.MarkListed();

            var next = row.Station.Copy();
            var associationChanged = match is not null && FavoriteDirectoryRefresh.TryLearnAssociation(next, match);

            if (associationChanged)
            {
                associations++;
            }

            if (UpdateFavoriteHints(next, matching) || associationChanged)
            {
                updates.Add(row, next);
            }
        }

        // Publish the changed associations only after the existing atomic save succeeds.
        if (updates.Count > 0)
        {
            _favoriteStore.Save(_favoriteRows.Select(row => updates.GetValueOrDefault(row, row.Station)));

            foreach (var (row, station) in updates)
            {
                row.Replace(station);
            }
        }

        var withoutSource = includeLan ? 0 : remaining.Count(row => !FavoriteDirectoryRefresh.HasSource(row.Station, fallback));

        _viewModel.Favorites.FavoriteMessageText = FavoriteDirectoryRefresh.CompletionText(
            listed, remaining.Length, associations, result.Failures, withoutSource, lanFailed);
    }

    private static bool UpdateFavoriteHints(FavoriteStation station, StationAnnouncement[] matching)
    {
        var changed = false;

        // Manual refresh can upgrade old auto-generated labels without
        // changing user-defined names or the pinned station identity.
        if (string.Equals(station.Name, DefaultFavoriteName(station.StationId), StringComparison.Ordinal))
        {
            string? actualName = matching.Select(item => item.Name.Trim())
                .FirstOrDefault(value => value.Length is > 0 and <= 80);

            if (actualName is not null)
            {
                station.Name = actualName;
                changed = true;
            }
        }

        foreach (var announcement in matching.Take(16))
        {
            changed |= station.AddCandidate(announcement.ToInvite());
        }

        return changed;
    }
}
