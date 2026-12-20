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

using System.Net;
using OpenWave.Protocol.Identity;

namespace OpenWave.Desktop.Models;

/// <summary>
/// A station identity with cached routes. Endpoints are hints, not trusted identities.
/// </summary>
public sealed class FavoriteStation
{
    public Guid StationId { get; set; }
    public string PublicKey { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public string OriginalInvite { get; set; } = string.Empty;
    public string DirectoryUrl { get; set; } = string.Empty;
    public string LastVerifiedInvite { get; set; } = string.Empty;
    public List<string> KnownInvites { get; set; } = [];

    public bool Matches(StationInvite invite)
        => StationId == invite.StationId &&
           string.Equals(PublicKey, invite.PublicKey, StringComparison.Ordinal);

    public bool IsValid()
        => StationId != Guid.Empty && Name is { Length: > 0 and <= 80 } &&
           StationInvite.TryParse(OriginalInvite, out var invite) &&
           invite is not null && Matches(invite);

    public FavoriteStation Copy() => new()
    {
        StationId = StationId,
        PublicKey = PublicKey,
        Name = Name,
        OriginalInvite = OriginalInvite,
        DirectoryUrl = DirectoryUrl,
        LastVerifiedInvite = LastVerifiedInvite,
        KnownInvites = KnownInvites?.ToList() ?? []
    };

    public StationInvite[] Candidates()
    {
        var ordered = new List<StationInvite>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        IEnumerable<string> values = [LastVerifiedInvite, OriginalInvite];
        values = values.Concat((KnownInvites ?? []).Take(16));

        foreach (var value in values)
        {
            if (!StationInvite.TryParse(value, out var invite) || invite is null || !Matches(invite))
            {
                continue;
            }

            string endpoint = $"{invite.Host}:{invite.Port}";

            if (seen.Add(endpoint))
            {
                ordered.Add(invite);
            }
        }

        return ordered.ToArray();
    }

    public bool AddCandidate(StationInvite invite)
    {
        if (!Matches(invite) || !invite.IsValid())
        {
            return false;
        }

        if (Candidates().Any(candidate =>
                candidate.Port == invite.Port && string.Equals(candidate.Host, invite.Host,
                    StringComparison.OrdinalIgnoreCase)))
        {
            return false;
        }

        KnownInvites ??= [];

        if (KnownInvites.Count >= 16)
        {
            return false;
        }

        KnownInvites.Add(invite.ToUri().ToString());

        return true;
    }

    /// <summary>
    /// Remember an endpoint only after signed audio was received from that exact IP/port.
    /// </summary>
    public bool RememberVerifiedEndpoint(string? peer)
    {
        if (string.IsNullOrWhiteSpace(peer))
        {
            return false;
        }

        foreach (var invite in Candidates())
        {
            if (!IPAddress.TryParse(invite.Host, out var address))
            {
                continue;
            }

            if (!string.Equals(peer, new IPEndPoint(address, invite.Port).ToString(),
                    StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            string verified = invite.ToUri().ToString();

            if (LastVerifiedInvite == verified)
            {
                return false;
            }

            LastVerifiedInvite = verified;

            return true;
        }

        return false;
    }
}
