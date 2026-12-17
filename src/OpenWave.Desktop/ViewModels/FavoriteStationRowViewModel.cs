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

using System.ComponentModel;
using Avalonia.Media;
using OpenWave.Desktop.Models;

namespace OpenWave.Desktop.ViewModels;

public enum FavoriteAvailability
{
    Unknown, Checking, Listed, Streaming, Unreachable
}

/// <summary>
/// Transient display state. An old directory listing is not proof of availability.
/// </summary>
public sealed class FavoriteStationRowViewModel(FavoriteStation station) : INotifyPropertyChanged
{
    public event PropertyChangedEventHandler? PropertyChanged;
    public FavoriteStation Station { get; private set; } = station;
    public FavoriteAvailability Status { get; private set; } = FavoriteAvailability.Unknown;
    public DateTimeOffset? LastListedUtc { get; private set; }
    public bool CanJoin { get; private set; } = true;
    public bool CanRemove { get; private set; } = true;
    public string Name => Station.Name;
    public bool HasDirectory => !string.IsNullOrWhiteSpace(Station.DirectoryUrl);
    public string DirectoryTooltip => $"Associated directory: {Station.DirectoryUrl}";
    public string Detail => $"ID: {Station.StationId.ToString("N")[..8]}";
    public string StatusText => Status.ToString();
    public IBrush StatusBrush => Status switch
    {
        FavoriteAvailability.Streaming => Brushes.LightGreen,
        FavoriteAvailability.Listed => Brushes.LightSkyBlue,
        FavoriteAvailability.Checking => Brushes.Khaki,
        FavoriteAvailability.Unreachable => Brushes.OrangeRed,
        _ => Brushes.Gray
    };
    public string StatusExplanation => Status switch
    {
        FavoriteAvailability.Streaming => "Signed audio recently verified from this station.",
        FavoriteAvailability.Listed => "Advertised on LAN or in a directory, but reachability is unverified.",
        FavoriteAvailability.Checking => "Checking selected discovery sources or connecting.",
        FavoriteAvailability.Unreachable => "A connection attempt failed. The station may still be available elsewhere.",
        _ => "Availability has not been verified. Saved invitations remain usable."
    };

    public void Replace(FavoriteStation value)
    {
        Station = value;
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Name)));
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Detail)));
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(HasDirectory)));
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(DirectoryTooltip)));
    }

    public void SetStatus(FavoriteAvailability status)
    {
        if (Status == status)
        {
            return;
        }

        Status = status;
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(StatusText)));
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(StatusBrush)));
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(StatusExplanation)));
    }

    public void MarkListed()
    {
        LastListedUtc = DateTimeOffset.UtcNow;

        if (Status != FavoriteAvailability.Streaming)
        {
            SetStatus(FavoriteAvailability.Listed);
        }
    }

    public void ResetAfterListening()
    {
        SetStatus(LastListedUtc is { } seen && DateTimeOffset.UtcNow - seen < TimeSpan.FromSeconds(42)
            ? FavoriteAvailability.Listed : FavoriteAvailability.Unknown);
    }

    public void SetActions(bool canJoin, bool canRemove)
    {
        if (CanJoin != canJoin)
        {
            CanJoin = canJoin;
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(CanJoin)));
        }

        if (CanRemove != canRemove)
        {
            CanRemove = canRemove;
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(CanRemove)));
        }
    }
}
