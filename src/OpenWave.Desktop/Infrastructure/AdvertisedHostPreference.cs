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

using System.Net.Sockets;
using OpenWave.Network.Transport;

namespace OpenWave.Desktop.Infrastructure;

/// <summary>
/// Tracks a host field's automatic or manual preference independently of its displayed value.
/// </summary>
internal sealed class AdvertisedHostPreference(Func<string>? detectLanHost = null)
{
    private readonly Func<string> _detectLanHost = detectLanHost ?? DetectLanHost;
    private bool _automatic = true;
    private bool _restoring;

    internal static string DetectLanHost()
    {
        try
        {
            return NetworkAddresses.PreferredLanAddress();
        }
        catch (SocketException)
        {
            return "127.0.0.1";
        }
    }

    internal void Restore(string? savedOverride, Action<string> assign)
    {
        // Recompute on every launch or explicit reset, and never save a detected LAN IP.
        _automatic = string.IsNullOrWhiteSpace(savedOverride);
        _restoring = true;

        try
        {
            assign(_automatic ? _detectLanHost() : savedOverride!.Trim());
        }
        finally
        {
            _restoring = false;
        }
    }

    internal void OnChanged(string? displayedHost)
    {
        if (!_restoring)
        {
            _automatic = string.IsNullOrWhiteSpace(displayedHost);
        }
    }

    internal void ResetIfEmpty(string? displayedHost, Action<string> assign)
    {
        if (string.IsNullOrWhiteSpace(displayedHost))
        {
            Restore(null, assign);
        }
    }

    internal string? GetOverride(string? displayedHost)
        => _automatic || string.IsNullOrWhiteSpace(displayedHost) ? null : displayedHost.Trim();
}
