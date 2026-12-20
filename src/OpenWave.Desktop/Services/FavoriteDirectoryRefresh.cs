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

using OpenWave.Desktop.Models;
using OpenWave.Network.Directory;
using OpenWave.Network.Discovery;

namespace OpenWave.Desktop.Services;

internal sealed record FavoriteDirectoryMatch(string? OriginalDirectory, string DirectoryUrl,
    StationAnnouncement[] Announcements);

internal sealed record FavoriteDirectoryResult(
    IReadOnlyDictionary<(Guid StationId, string PublicKey), FavoriteDirectoryMatch> Matches, int Failures);

/// <summary>
/// Manual, identity-scoped directory discovery without UDP probes or periodic lookups.
/// </summary>
internal static class FavoriteDirectoryRefresh
{
    internal delegate Task<IReadOnlyList<StationAnnouncement>> Lookup(string url,
        (Guid StationId, string PublicKey)[] identities, CancellationToken ct);

    internal static bool HasSource(FavoriteStation station, string? fallback)
        => !string.IsNullOrWhiteSpace(station.DirectoryUrl) || !string.IsNullOrWhiteSpace(fallback);

    internal static bool CanAssociate(string? text)
        => text is { Length: > 0 and <= 512 } && Uri.TryCreate(text, UriKind.Absolute, out var uri) &&
            (uri.Scheme == Uri.UriSchemeHttps || uri.Scheme == Uri.UriSchemeHttp && uri.IsLoopback);

    // DirectoryClient resolves /stations/lookup against the base URL. Compare that
    // effective destination rather than spelling, trailing slash or unused base path.
    private static string SourceKey(string? text)
    {
        string value = text?.Trim() ?? string.Empty;

        return CanAssociate(value) ? new Uri(new Uri(value, UriKind.Absolute), "/stations/lookup").AbsoluteUri : value;
    }

    internal static string? ResolveKnownDirectory((Guid StationId, string PublicKey) identity,
        (Guid StationId, string PublicKey)? activeIdentity, string? activeDirectory,
        IReadOnlyDictionary<(Guid StationId, string PublicKey), string> browsedSources)
    {
        // The original join source takes precedence over a later browse or URL edit.
        if (activeIdentity == identity && CanAssociate(activeDirectory))
        {
            return activeDirectory;
        }

        string? source = browsedSources.GetValueOrDefault(identity);

        return CanAssociate(source) ? source : null;
    }

    private static (Guid StationId, string PublicKey) Identity(FavoriteStation station)
        => (station.StationId, station.PublicKey);

    internal static async Task<FavoriteDirectoryResult> ReadAsync(IReadOnlyCollection<FavoriteStation> favorites,
        string? fallback, Lookup lookup, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();

        var matches = new Dictionary<(Guid, string), FavoriteDirectoryMatch>();
        var failures = 0;
        var preferred = favorites.Where(station => !string.IsNullOrWhiteSpace(station.DirectoryUrl))
            .GroupBy(station => SourceKey(station.DirectoryUrl), StringComparer.Ordinal);

        foreach (var source in preferred)
        {
            failures += await ReadSourceAsync(source.First().DirectoryUrl.Trim(), source, lookup, matches, ct);
        }

        if (!string.IsNullOrWhiteSpace(fallback))
        {
            string url = fallback.Trim();
            string key = SourceKey(url);
            var unresolved = favorites.Where(station => !matches.ContainsKey(Identity(station)) &&
                !string.Equals(SourceKey(station.DirectoryUrl), key, StringComparison.Ordinal));

            failures += await ReadSourceAsync(url, unresolved, lookup, matches, ct);
        }

        return new(matches, failures);
    }

    private static async Task<int> ReadSourceAsync(string url, IEnumerable<FavoriteStation> stations, Lookup lookup,
        Dictionary<(Guid, string), FavoriteDirectoryMatch> matches, CancellationToken ct)
    {
        var failures = 0;

        foreach (var batch in stations.Chunk(DirectoryBrowseLimits.MaximumLookupStations))
        {
            failures += await ReadBatchAsync(url, batch, lookup, matches, ct);
        }

        return failures;
    }

    private static async Task<int> ReadBatchAsync(string url, FavoriteStation[] batch, Lookup lookup,
        Dictionary<(Guid, string), FavoriteDirectoryMatch> matches, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();

        try
        {
            if (!CanAssociate(url))
            {
                throw new HttpRequestException("Invalid favorite discovery directory.");
            }

            var announcements = await lookup(url, batch.Select(Identity).Distinct().ToArray(), ct);

            ct.ThrowIfCancellationRequested();
            RecordMatches(url, batch, announcements, matches);

            return 0;
        }
        catch (Exception ex) when (!ct.IsCancellationRequested &&
            ex is (HttpRequestException or OperationCanceledException or System.Text.Json.JsonException or ArgumentException))
        {
            System.Diagnostics.Trace.TraceWarning($"Favorite directory lookup failed: {ex.GetType().Name}");

            return 1;
        }
    }

    private static void RecordMatches(string url, FavoriteStation[] batch, IReadOnlyList<StationAnnouncement> announcements,
        Dictionary<(Guid, string), FavoriteDirectoryMatch> matches)
    {
        // DirectoryClient already validates every returned listing. Keep the exact
        // identity boundary here too, and record only the source actually queried.
        var byIdentity = announcements.ToLookup(item => (item.StationId, item.PublicKey));

        foreach (var station in batch)
        {
            var identity = Identity(station);
            var matching = byIdentity[identity].ToArray();

            if (matching.Length > 0)
            {
                matches.TryAdd(identity, new(station.DirectoryUrl, url, matching));
            }
        }
    }

    internal static bool TryLearnAssociation(FavoriteStation station, FavoriteDirectoryMatch match)
    {
        // A manual edit made while the lookup was in flight wins over its old result.
        if (!string.Equals(station.DirectoryUrl, match.OriginalDirectory, StringComparison.Ordinal) ||
            !CanAssociate(match.DirectoryUrl) ||
            string.Equals(SourceKey(station.DirectoryUrl), SourceKey(match.DirectoryUrl), StringComparison.Ordinal) ||
            !match.Announcements.Any(item => item.StationId == station.StationId && item.PublicKey == station.PublicKey))
        {
            return false;
        }

        station.DirectoryUrl = match.DirectoryUrl;

        return true;
    }

    internal static string CompletionText(
        int listed,
        int total,
        int associations,
        int failures,
        int withoutSource,
        bool lanFailed)
    {
        var parts = new List<string> { $"Refresh complete: {listed} listed, {total - listed} unverified" };

        if (associations > 0)
        {
            parts.Add($"{associations} directory association(s) updated");
        }

        if (failures > 0)
        {
            parts.Add($"{failures} directory request(s) failed");
        }

        if (withoutSource > 0)
        {
            parts.Add($"{withoutSource} favorite(s) without a directory source");
        }

        if (lanFailed)
        {
            parts.Add("LAN scan unavailable");
        }

        return $"{string.Join("; ", parts)}.";
    }
}
