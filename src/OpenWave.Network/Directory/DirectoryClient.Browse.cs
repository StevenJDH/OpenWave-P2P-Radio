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
using OpenWave.Protocol.Identity;

namespace OpenWave.Network.Directory;

public sealed partial class DirectoryClient
{
    /// <summary>
    /// Reads one bounded page of station groups and never follows pages implicitly.
    /// </summary>
    public async Task<DirectoryStationPage> BrowseAsync(string? search, int page, int limit, CancellationToken ct)
    {
        search ??= string.Empty;

        if (!DirectoryBrowseLimits.IsSearchValid(search))
        {
            throw new ArgumentException("Invalid station search.", nameof(search));
        }

        ArgumentOutOfRangeException.ThrowIfLessThan(page, 1);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(page, DirectoryBrowseLimits.MaximumPageNumber);
        ArgumentOutOfRangeException.ThrowIfLessThan(limit, 1);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(limit, DirectoryBrowseLimits.MaximumGroups);

        var uri = BuildQuery("/stations/browse", ("search", search.Trim()),
            ("page", page.ToString(CultureInfo.InvariantCulture)), ("limit", limit.ToString(CultureInfo.InvariantCulture)));
        var result = await ReadStationPageAsync(uri, ct);

        ValidateStationPage(result, page, limit);

        return result with { Stations = ValidateGroups(result.Stations, null) };
    }

    /// <summary>
    /// One bounded exact-identity request, independent of automatic candidate sampling.
    /// </summary>
    public async Task<DirectoryStationPage> LookupAsync(IReadOnlyCollection<(Guid StationId, string PublicKey)> stations,
        CancellationToken ct)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(stations.Count, 1);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(stations.Count, DirectoryBrowseLimits.MaximumLookupStations);

        var requested = new Dictionary<string, (Guid StationId, string PublicKey)>(StringComparer.Ordinal);

        foreach (var station in stations)
        {
            if (!PublicKeyIdentity.TryFingerprint(station.PublicKey, out var fingerprint, out var id) || id != station.StationId ||
                !requested.TryAdd(fingerprint, station))
            {
                throw new ArgumentException("Invalid or repeated station identity.", nameof(stations));
            }
        }

        var uri = BuildQuery("/stations/lookup", ("stations", string.Join(",", requested.Keys)));
        var result = await ReadStationPageAsync(uri, ct);

        ValidateStationPage(result, 1, requested.Count);

        if (result.TotalCount > requested.Count)
        {
            throw new HttpRequestException("Invalid station lookup count.");
        }

        return result with { Stations = ValidateGroups(result.Stations, requested) };
    }

    private async Task<DirectoryStationPage> ReadStationPageAsync(Uri uri, CancellationToken ct)
    {
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(ct);

        deadline.CancelAfter(TimeSpan.FromSeconds(10));

        using var response = await BrowseHttp.GetAsync(uri, HttpCompletionOption.ResponseHeadersRead, deadline.Token);

        response.EnsureSuccessStatusCode();
        await response.Content.LoadIntoBufferAsync(DirectoryBrowseLimits.MaximumResponseBytes, deadline.Token);

        return await ReadAsync(response, NetworkJsonContext.Default.DirectoryStationPage, deadline.Token);
    }

    private static void ValidateStationPage(DirectoryStationPage result, int page, int limit)
    {
        if (result.Stations is null || result.PageNumber != page || result.PageSize != limit || result.TotalCount < 0 ||
            result.Stations.Length != Math.Clamp(result.TotalCount - (page - 1) * limit, 0, limit))
        {
            throw new HttpRequestException("Invalid station group page.");
        }
    }

    private static DirectoryStationGroup[] ValidateGroups(DirectoryStationGroup[] groups,
        Dictionary<string, (Guid StationId, string PublicKey)>? requested)
    {
        var seen = new HashSet<string>(StringComparer.Ordinal);
        var result = new List<DirectoryStationGroup>(groups.Length);

        foreach (var group in groups)
        {
            if (group is null || !DirectoryQuerySyntax.IsStationFingerprint(group.Fingerprint) || !seen.Add(group.Fingerprint) ||
                group.Items is null || group.Items.Length is < 1 or > DirectoryBrowseLimits.MaximumEndpointsPerGroup ||
                (requested is not null && !requested.ContainsKey(group.Fingerprint)))
            {
                throw new HttpRequestException("Invalid station group.");
            }

            var items = group.Items.Where(item => ValidListing(item, group.Fingerprint)).ToArray();

            if (requested is not null)
            {
                var expected = requested[group.Fingerprint];

                items = items.Where(item => item.Announcement.StationId == expected.StationId &&
                    item.Announcement.PublicKey == expected.PublicKey).ToArray();
            }

            if (items.Length != 0)
            {
                result.Add(group with { Items = items });
            }
        }

        return result.ToArray();
    }

    private static bool ValidListing(DirectoryListing? item, string? fingerprint)
        => item is { Owner: { } owner, Announcement: { } announcement } &&
            owner.TryGetKey(out _, out var fp, out _) && owner.Matches(announcement) &&
            (fingerprint is null || fp == fingerprint) && announcement.IsValid();
}
