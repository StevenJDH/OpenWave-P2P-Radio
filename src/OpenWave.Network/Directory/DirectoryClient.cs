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
using System.Net.Http.Json;
using System.Text.Json;
using OpenWave.Network.Discovery;
using OpenWave.Network.Nodes;
using OpenWave.Network.Peers;
using OpenWave.Protocol.Identity;

namespace OpenWave.Network.Directory;

public sealed partial class DirectoryClient(HttpClient http, Uri baseAddress)
{
    private Uri StationsUri => new(baseAddress, "/stations");
    private HttpClient BrowseHttp => http;

    private Uri BuildStationsQuery(params (string Name, string Value)[] parameters) => BuildQuery("/stations", parameters);

    private Uri BuildQuery(string path, params (string Name, string Value)[] parameters)
        => new(new Uri(baseAddress, path), "?" + string.Join("&", parameters.Select(parameter =>
            Uri.EscapeDataString(parameter.Name) + "=" + Uri.EscapeDataString(parameter.Value))));

    internal async Task<DirectoryChallenge> ChallengeAsync(DirectoryRegistrationOwner owner, CancellationToken ct)
    {
        using var response = await http.PostAsJsonAsync(new Uri(baseAddress, "/stations/challenge"), owner,
            NetworkJsonContext.Default.DirectoryRegistrationOwner, ct);

        response.EnsureSuccessStatusCode();

        var challenge = await ReadAsync(response, NetworkJsonContext.Default.DirectoryChallenge, ct);

        if (!challenge.IsValid())
        {
            throw new HttpRequestException("Invalid directory challenge.");
        }

        return challenge;
    }

    // A conflict means the server no longer recognizes the nonce (expiry, restart, replay).
    // The publisher may request a new challenge once. Other HTTP failures are not spun on.
    internal async Task<(DirectoryRegistrationReply Reply, HttpStatusCode StatusCode)?> SubmitAsync(
        SignedStationRegistration registration,
        CancellationToken ct)
    {
        using var response = await http.PostAsJsonAsync(StationsUri, registration,
            NetworkJsonContext.Default.SignedStationRegistration, ct);

        if (response.StatusCode == HttpStatusCode.Conflict)
        {
            return null;
        }

        response.EnsureSuccessStatusCode();

        if (registration.Withdraw)
        {
            if (response.StatusCode != HttpStatusCode.NoContent)
            {
                throw new HttpRequestException("Unexpected directory withdrawal response.");
            }

            // Null still means a challenge conflict. A successful withdrawal needs no JSON.
            return (new DirectoryRegistrationReply(NextChallenge: null), response.StatusCode);
        }

        if (response.StatusCode is not (HttpStatusCode.Created or HttpStatusCode.OK))
        {
            throw new HttpRequestException("Unexpected directory registration response.");
        }

        var reply = await ReadAsync(response, NetworkJsonContext.Default.DirectoryRegistrationReply, ct);

        if (reply.NextChallenge?.IsValid() != true)
        {
            throw new HttpRequestException("Directory did not return a valid next challenge.");
        }

        return (reply, response.StatusCode);
    }

    public async Task<IReadOnlyList<StationAnnouncement>> CandidatesAsync(Guid stationId,
        string publicKey, CancellationToken ct, bool relaysOnly = false)
    {
        if (!PublicKeyIdentity.TryFingerprint(publicKey, out var fingerprint, out var derived) || derived != stationId)
        {
            throw new ArgumentException("Invalid station identity.", nameof(publicKey));
        }

        var uri = BuildStationsQuery(("station", fingerprint),
            ("limit", RadioNodeLimits.MaximumUpstreamCandidates.ToString(CultureInfo.InvariantCulture)),
            ("sample", "true"), ("relaysOnly", relaysOnly ? "true" : "false"));
        using var response = await http.GetAsync(uri, ct);

        response.EnsureSuccessStatusCode();

        var page = await ReadAsync(response, NetworkJsonContext.Default.DirectoryPage, ct);

        if (page.Items is null || page.Items.Length > RadioNodeLimits.MaximumUpstreamCandidates ||
            !string.IsNullOrEmpty(page.NextCursor))
        {
            throw new HttpRequestException("Invalid candidate sample.");
        }

        var matching = page.Items.Where(item => IsCandidate(item, fingerprint, stationId, publicKey, relaysOnly))
            .Select(item => item.Announcement).DistinctBy(item => item.ToInvite());

        return PeerRouteSelection.Order(matching, item => item).ToArray();
    }

    private static bool IsCandidate(DirectoryListing? item, string fingerprint, Guid stationId,
        string publicKey, bool relaysOnly)
        => item is { Owner: { } owner, Announcement: { } announcement } &&
            owner.TryGetKey(out _, out var fp, out _) && fp == fingerprint && owner.Matches(announcement) &&
            announcement.StationId == stationId && announcement.PublicKey == publicKey && announcement.IsValid() &&
            (!relaysOnly || announcement.Role == "relay" && announcement.AvailableSlots != 0);

    /// <summary>
    /// Reads one raw listing page. The caller explicitly chooses whether to continue.
    /// </summary>
    public async Task<DirectoryPage> ListPageAsync(string? station, string? after, int limit, CancellationToken ct)
    {
        if (station is not null && !DirectoryQuerySyntax.IsStationFingerprint(station))
        {
            throw new ArgumentException("Invalid station fingerprint.", nameof(station));
        }

        if (after is not null && !DirectoryQuerySyntax.IsCursor(after))
        {
            throw new ArgumentException("Invalid directory pagination cursor.", nameof(after));
        }

        ArgumentOutOfRangeException.ThrowIfLessThan(limit, 1);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(limit, DirectoryQuerySyntax.MaximumPageSize);

        var uri = BuildStationsQuery(("limit", limit.ToString(CultureInfo.InvariantCulture)),
            ("station", station ?? string.Empty), ("after", after ?? string.Empty));
        using var response = await http.GetAsync(uri, ct);

        response.EnsureSuccessStatusCode();

        var page = await ReadAsync(response, NetworkJsonContext.Default.DirectoryPage, ct);

        if (page.Items is null || page.Items.Length > limit)
        {
            throw new HttpRequestException("Invalid directory page.");
        }

        if (!string.IsNullOrEmpty(page.NextCursor) &&
            (!DirectoryQuerySyntax.IsCursor(page.NextCursor) || string.CompareOrdinal(page.NextCursor, after) <= 0))
        {
            throw new HttpRequestException("Invalid directory pagination cursor.");
        }

        return page with { Items = [.. page.Items.Where(item => ValidListing(item, station))]
        };
    }

    private static async Task<T> ReadAsync<T>(HttpResponseMessage response,
        System.Text.Json.Serialization.Metadata.JsonTypeInfo<T> type, CancellationToken ct) where T : class
    {
        try
        {
            return await response.Content.ReadFromJsonAsync(type, ct) ??
                throw new HttpRequestException("Empty directory response.");
        }
        catch (JsonException ex)
        {
            throw new HttpRequestException("Invalid directory response.", ex);
        }
    }
}
