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
using System.ComponentModel;
using Avalonia.Media;
using OpenWave.Network.Discovery;

namespace OpenWave.Desktop.ViewModels;

/// <summary>
/// A station row with selectable endpoint children. The TreeView owns expansion state.
/// </summary>
public sealed class DiscoveryTreeItemViewModel : INotifyPropertyChanged
{
    private static readonly IBrush FavoriteGold = new SolidColorBrush(Color.FromRgb(255, 217, 120));
    private static readonly IBrush FavoriteGray = new SolidColorBrush(Color.FromRgb(160, 176, 201));
    private bool _isFavorite;

    public DiscoveryTreeItemViewModel(DiscoveredStationGroup group, StationAnnouncement? endpoint = null)
    {
        Group = group;
        Endpoint = endpoint;
    }

    public event PropertyChangedEventHandler? PropertyChanged;
    public DiscoveredStationGroup Group { get; }
    public StationAnnouncement? Endpoint { get; private set; }
    public ObservableCollection<DiscoveryTreeItemViewModel> Children { get; } = [];

    public bool IsStation => Endpoint is null;
    public bool IsFavorite => _isFavorite;
    public bool CanToggleFavorite { get; private set; } = true;
    public IBrush FavoriteStarStroke => _isFavorite ? Brushes.Transparent : FavoriteGray;
    public IBrush FavoriteStarFill => _isFavorite ? FavoriteGold : Brushes.Transparent;
    public string FavoriteTooltip => _isFavorite ? "Remove from Favorites" : "Add to Favorites";
    public bool IsCasterEndpoint => Endpoint?.Role == "caster";
    public bool IsRelayEndpoint => Endpoint?.Role == "relay";
    public FontWeight TitleWeight => IsStation ? FontWeight.SemiBold : FontWeight.Normal;
    public string FullStationId => $"Station ID: {Group.StationId:D}";

    public string Title
    {
        get
        {
            if (Endpoint is not null)
            {
                return $"{Endpoint.Host}:{Endpoint.Port}";
            }

            var recasts = Group.Endpoints.Count(endpoint => endpoint.IsRecast);
            string mode = recasts switch
            {
                0 => "LIVE",
                _ when recasts == Group.Endpoints.Count => "RECAST",
                _ => "LIVE / RECAST"
            };

            // Keep the row compact. Hover the name to see the full GUID.
            return $"{mode} — {Group.Name} (ID: {Group.StationId.ToString("N")[..8]})";
        }
    }

    public string Description
    {
        get
        {
            if (Endpoint is not null)
            {
                return $"{(Endpoint.Role == "relay" ? "Relay" : "Caster")} · {(Endpoint.IsRecast ? "RECAST" : "LIVE")}";
            }

            var count = Group.Endpoints.Count;
            string roles = "Caster";

            if (Group.Endpoints.Any(endpoint => endpoint.Role == "relay"))
            {
                roles = Group.Endpoints.Any(endpoint => endpoint.Role == "caster") ? "Caster + Relay" : "Relay";
            }

            return $"{count} endpoint{(count == 1 ? string.Empty : "s")} · {roles}";
        }
    }

    public void SetFavorite(bool isFavorite)
    {
        if (!IsStation || _isFavorite == isFavorite)
        {
            return;
        }

        _isFavorite = isFavorite;
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(IsFavorite)));
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(FavoriteStarStroke)));
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(FavoriteStarFill)));
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(FavoriteTooltip)));
    }

    public void SetFavoriteActionEnabled(bool enabled)
    {
        if (CanToggleFavorite == enabled)
        {
            return;
        }

        CanToggleFavorite = enabled;
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(CanToggleFavorite)));
    }

    public void Refresh()
    {
        if (Endpoint is not null)
        {
            return;
        }

        foreach (var endpoint in Group.Endpoints)
        {
            var item = Children.FirstOrDefault(child =>
                child.Endpoint is not null && DiscoveredStationGroup.SameEndpoint(child.Endpoint, endpoint));

            if (item is null)
            {
                Children.Add(new DiscoveryTreeItemViewModel(Group, endpoint));
            }
            else
            {
                item.UpdateEndpoint(endpoint);
            }
        }

        NotifyDisplayChanged();
    }

    private void UpdateEndpoint(StationAnnouncement announcement)
    {
        if (Endpoint == announcement)
        {
            return;
        }

        Endpoint = announcement;
        NotifyDisplayChanged();
    }

    private void NotifyDisplayChanged()
    {
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(IsStation)));
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(IsCasterEndpoint)));
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(IsRelayEndpoint)));
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Title)));
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(TitleWeight)));
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(FullStationId)));
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Description)));
    }
}
