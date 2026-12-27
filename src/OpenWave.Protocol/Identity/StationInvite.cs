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

namespace OpenWave.Protocol.Identity;

/// <summary>
/// Invitation contains the broadcaster's public verification key, not a password.
/// </summary>
public sealed record StationInvite(Guid StationId, string Host, int Port, string PublicKey)
{
    public const string Scheme = "openwave";

    public Uri ToUri()
        => new($"{Scheme}://join/{StationId:D}?host={Uri.EscapeDataString(Host)}&port={Port}&pub={Uri.EscapeDataString(PublicKey)}");

    public bool IsValid()
    {
        return Port is >= 1 and <= 65535 && !string.IsNullOrWhiteSpace(Host) &&
            Host.Length <= 253 && !Host.Any(char.IsWhiteSpace) &&
            (Uri.CheckHostName(Host) is UriHostNameType.Dns or UriHostNameType.IPv4) &&
            PublicKeyIdentity.Matches(StationId, PublicKey);
    }

    public static bool TryParse(string? value, out StationInvite? invite)
    {
        invite = null;

        if (!Uri.TryCreate(value, UriKind.Absolute, out var uri) ||
            !string.Equals(uri.Scheme, Scheme, StringComparison.OrdinalIgnoreCase) ||
            !string.Equals(uri.Host, "join", StringComparison.OrdinalIgnoreCase) ||
            !Guid.TryParse(uri.AbsolutePath.Trim('/'), out var id))
        {
            return false;
        }

        var options = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

        foreach (var section in uri.Query.TrimStart('?').Split('&', StringSplitOptions.RemoveEmptyEntries))
        {
            var index = section.IndexOf('=');

            if (index <= 0 || index == section.Length - 1)
            {
                return false;
            }

            if (!options.TryAdd(section[..index], Uri.UnescapeDataString(section[(index + 1)..])))
            {
                return false;
            }
        }

        if (!options.TryGetValue("host", out var host) ||
            !options.TryGetValue("port", out var rawPort) ||
            !options.TryGetValue("pub", out var key) || !int.TryParse(rawPort, out var port))
        {
            return false;
        }

        var candidate = new StationInvite(id, host, port, key);

        if (!candidate.IsValid())
        {
            return false;
        }

        invite = candidate;

        return true;
    }
}
