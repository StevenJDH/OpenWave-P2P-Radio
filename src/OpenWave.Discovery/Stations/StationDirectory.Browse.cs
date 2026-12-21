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

using OpenWave.Discovery.Infrastructure;
using OpenWave.Discovery.Registration;
using OpenWave.Network.Directory;

namespace OpenWave.Discovery.Stations;

public sealed partial class StationDirectory
{
    // Bound expensive interactive scans separately from cheap station-specific sampling.
    private int _activeGroupedReads;

    private sealed record BrowseGroup(string Fingerprint, string Name, Guid StationId,
        DirectoryListing[] Items, DirectoryListing? DescriptorSource, DirectoryListing? Match);

    internal DirectoryStationPage? Browse(string search, int page, int limit, DateTimeOffset? clock,
        DirectoryOperationDetails? details, CancellationToken ct = default)
    {
        if (!TryEnterGroupedRead(details))
        {
            return null;
        }

        try
        {
            var matching = CaptureBrowseGroups(null, clock, details, ct)
                .Select(group => PrepareGroup(group.Key, group.Value, search, ct)).OfType<BrowseGroup>()
                .OrderBy(group => group.Name, StringComparer.OrdinalIgnoreCase).ThenBy(group => group.StationId)
                .ThenBy(group => group.Items[0].Announcement.PublicKey, StringComparer.Ordinal).ToArray();

            ct.ThrowIfCancellationRequested();

            var items = matching.Skip((page - 1) * limit).Take(limit).Select(ToStationGroup).ToArray();

            return new(items, matching.Length, page, limit);
        }
        finally
        {
            Interlocked.Decrement(ref _activeGroupedReads);
        }
    }

    internal DirectoryStationPage? Lookup(string[] fingerprints, DateTimeOffset? clock,
        DirectoryOperationDetails? details, CancellationToken ct = default)
    {
        if (!TryEnterGroupedRead(details))
        {
            return null;
        }

        try
        {
            var groups = CaptureBrowseGroups(fingerprints, clock, details, ct)
                .Select(group => PrepareGroup(group.Key, group.Value, string.Empty, ct)).OfType<BrowseGroup>()
                .Select(ToStationGroup).ToArray();

            return new(groups, groups.Length, 1, fingerprints.Length);
        }
        finally
        {
            Interlocked.Decrement(ref _activeGroupedReads);
        }
    }

    private bool TryEnterGroupedRead(DirectoryOperationDetails? details)
    {
        if (Interlocked.Increment(ref _activeGroupedReads) <= DirectoryBrowseLimits.MaximumConcurrentGroupedReads)
        {
            return true;
        }

        Interlocked.Decrement(ref _activeGroupedReads);

        if (details is not null)
        {
            details.Rejection = DirectoryAdmissionRejection.BrowseConcurrency;
        }

        return false;
    }

    // Copy immutable admitted listings under the lock. Matching, ordering and shaping
    // the response must not block lease registration or candidate sampling.
    private KeyValuePair<string, DirectoryListing[]>[] CaptureBrowseGroups(string[]? fingerprints,
        DateTimeOffset? clock, DirectoryOperationDetails? details, CancellationToken ct)
    {
        lock (_registrationLock)
        {
            var now = clock ?? DateTimeOffset.UtcNow;

            Cleanup(now, details);

            var keys = fingerprints is null ? _byStation.Keys.AsEnumerable() : fingerprints;
            var result = new List<KeyValuePair<string, DirectoryListing[]>>();

            foreach (var key in keys)
            {
                ct.ThrowIfCancellationRequested();

                if (!_byStation.TryGetValue(key, out var group))
                {
                    continue;
                }

                var items = group.Values.Where(entry => !IsExpired(entry, now)).Select(entry => entry.Value).ToArray();

                if (items.Length != 0)
                {
                    result.Add(new(key, items));
                }
            }

            return result.ToArray();
        }
    }

    private static BrowseGroup? PrepareGroup(
        string fingerprint,
        DirectoryListing[] items,
        string search,
        CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();

        // The directory has already verified registration and origin descriptors.
        // Match the catalog's latest descriptor and Caster-first fallback name rules.
        var anchor = items.FirstOrDefault(item => item.Announcement.Role == "caster") ?? items[0];
        var descriptor = items.Where(item => item.Announcement.Descriptor is not null)
            .MaxBy(item => item.Announcement.Descriptor!.Revision);

        // The anchor is emitted first. Make equal-revision selection consistent with
        // the client's first-observed descriptor rule even for conflicting metadata.
        if (anchor.Announcement.Descriptor is { } anchorDescriptor &&
            anchorDescriptor.Revision == descriptor?.Announcement.Descriptor?.Revision)
        {
            descriptor = anchor;
        }

        string name = descriptor?.Announcement.Descriptor?.Name ?? UnverifiedName(anchor.Announcement.Name);
        var identityMatches = StationSearch.MatchesIdentity(name, anchor.Announcement.StationId, search);
        var match = identityMatches ? null :
            items.FirstOrDefault(item => StationSearch.MatchesEndpoint(item.Announcement, search));

        if (match is null && !identityMatches)
        {
            return null;
        }

        return new(fingerprint, name, anchor.Announcement.StationId, items, descriptor, match);
    }

    private static string UnverifiedName(string name)
        => name.EndsWith(" (unverified)", StringComparison.Ordinal) ? name : $"{name} (unverified)";

    private static DirectoryStationGroup ToStationGroup(BrowseGroup group)
    {
        var anchor = group.Items.FirstOrDefault(item => item.Announcement.Role == "caster") ?? group.Items[0];
        // Preserve the name anchor, newest signed metadata and an address matching the
        // filter even when a station has many leases. Prefer distinct Caster routes.
        var preferred = new[] { anchor, group.DescriptorSource, group.Match }.OfType<DirectoryListing>();
        var remainder = group.Items.OrderByDescending(item => item.Announcement.Role == "caster")
            .DistinctBy(item => $"{item.Announcement.Host}:{item.Announcement.Port}", StringComparer.OrdinalIgnoreCase);
        var items = preferred.Concat(remainder).Distinct().Take(DirectoryBrowseLimits.MaximumEndpointsPerGroup + 1).ToArray();

        return new(group.Fingerprint, items.Take(DirectoryBrowseLimits.MaximumEndpointsPerGroup).ToArray(),
            items.Length > DirectoryBrowseLimits.MaximumEndpointsPerGroup);
    }
}
