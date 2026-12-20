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

using System.Globalization;
using System.Net;
using OpenWave.Network.Nodes;

namespace OpenWave.Desktop.Infrastructure;

/// <summary>
/// Parses a Station or Tuner host field as an advertised endpoint, not a local bind address.
/// STUN, when explicitly advertised, replaces the complete fallback endpoint.
/// </summary>
internal sealed record AdvertisedEndpoint(string Host, int Port)
{
    public static bool TryParse(string? value, int defaultPort, out AdvertisedEndpoint? endpoint)
    {
        endpoint = null;

        if (string.IsNullOrWhiteSpace(value) || defaultPort is < RadioNodeLimits.MinimumPort or > RadioNodeLimits.MaximumPort)
        {
            return false;
        }

        string input = value.Trim();
        var separator = input.IndexOf(':');
        string host = separator < 0 ? input : input[..separator];
        var port = defaultPort;

        if (separator >= 0 && !int.TryParse(input.AsSpan(separator + 1),
            NumberStyles.None, CultureInfo.InvariantCulture, out port))
        {
            return false;
        }

        if (host.Length is < 1 or > 253 || port is < RadioNodeLimits.MinimumPort or > RadioNodeLimits.MaximumPort ||
            Uri.CheckHostName(host) is not (UriHostNameType.Dns or UriHostNameType.IPv4))
        {
            return false;
        }

        endpoint = new AdvertisedEndpoint(host, port);

        return true;
    }

    public static AdvertisedEndpoint Select(AdvertisedEndpoint fallback, IPEndPoint? advertisedStun)
        => advertisedStun is null ? fallback : new(advertisedStun.Address.ToString(), advertisedStun.Port);
}
