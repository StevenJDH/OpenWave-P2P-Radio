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

using OpenWave.Discovery.Infrastructure.Logging;
using OpenWave.Network.Directory;
using OpenWave.Network.Nodes;
using OpenWave.Network.Peers;

namespace OpenWave.Discovery.Stations;

public sealed partial class StationDirectory
{
    private sealed record Entry(DirectoryListing Value, string StationFingerprint,
        string PublisherFingerprint, DateTimeOffset Seen);
    private readonly SortedDictionary<string, Entry> _entries = new(StringComparer.Ordinal);
    private readonly Dictionary<string, SortedDictionary<string, Entry>> _byStation = new(StringComparer.Ordinal);
    private readonly Dictionary<string, int> _publisherCounts = new(StringComparer.Ordinal);
    internal static readonly TimeSpan Expiry = TimeSpan.FromSeconds(42);
    private DateTimeOffset _lastCleanup;

    public bool MayRegister(string remote, DateTimeOffset? clock = null)
        => _rateLimiter.AdmitClient(remote, clock ?? DateTimeOffset.UtcNow) == DirectoryAdmissionRejection.None;

    internal bool MayRegister(string remote, DirectoryOperationDetails details, DateTimeOffset? clock = null)
    {
        details.Rejection = _rateLimiter.AdmitClient(remote, clock ?? DateTimeOffset.UtcNow);

        return details.Rejection == DirectoryAdmissionRejection.None;
    }

    internal bool MayQuery(string remote, DirectoryOperationDetails details, DateTimeOffset? clock = null)
    {
        details.Rejection = _rateLimiter.AdmitQuery(remote, clock);

        return details.Rejection == DirectoryAdmissionRejection.None;
    }

    public DirectoryPage ListPage(string? stationFingerprint = null, string? after = null,
        int limit = DirectoryQuerySyntax.MaximumPageSize, DateTimeOffset? clock = null)
        => ListPage(stationFingerprint, after, limit, clock, null);

    internal DirectoryPage ListPage(string? stationFingerprint, string? after, int limit,
        DateTimeOffset? clock, DirectoryOperationDetails? details)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(limit, 1);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(limit, DirectoryQuerySyntax.MaximumPageSize);

        lock (_registrationLock)
        {
            var now = clock ?? DateTimeOffset.UtcNow;

            Cleanup(now, details);

            if (!string.IsNullOrEmpty(stationFingerprint) && !_byStation.ContainsKey(stationFingerprint))
            {
                return new([], null);
            }

            var source = string.IsNullOrEmpty(stationFingerprint) ? _entries : _byStation[stationFingerprint];
            var page = source.Where(entry => !IsExpired(entry.Value, now) &&
                    (string.IsNullOrEmpty(after) || string.CompareOrdinal(entry.Key, after) > 0))
                .Take(limit + 1).ToArray();

            return new(page.Take(limit).Select(entry => entry.Value.Value).ToArray(),
                page.Length > limit ? page[limit - 1].Key : null);
        }
    }

    /// <summary>
    /// A bounded, randomized station-specific candidate sample, not a browsing page.
    /// </summary>
    internal DirectoryPage ListCandidates(string stationFingerprint, int limit, bool relaysOnly,
        DateTimeOffset? clock, DirectoryOperationDetails? details)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(limit, 1);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(limit, RadioNodeLimits.MaximumUpstreamCandidates);

        lock (_registrationLock)
        {
            var now = clock ?? DateTimeOffset.UtcNow;

            Cleanup(now, details);

            if (!_byStation.TryGetValue(stationFingerprint, out var group))
            {
                return new([], null);
            }

            var eligible = group.Values.Where(entry => !IsExpired(entry, now)).Select(entry => entry.Value)
                .Where(item => !relaysOnly || item.Announcement.Role == "relay" && item.Announcement.AvailableSlots != 0)
                .DistinctBy(item => item.Announcement.ToInvite());

            return new(PeerRouteSelection.Sample(eligible, item => item.Announcement, limit), null);
        }
    }

    private static bool IsExpired(Entry entry, DateTimeOffset now)
        => now < entry.Seen || now - entry.Seen >= Expiry;

    private DirectoryAdmissionRejection StorageRejection(string key, string publisher)
    {
        if (_entries.ContainsKey(key))
        {
            return DirectoryAdmissionRejection.None;
        }

        if (_entries.Count >= _limits.MaxEntries)
        {
            return DirectoryAdmissionRejection.EntryCapacity;
        }

        return _publisherCounts.GetValueOrDefault(publisher) >= _limits.MaxEntriesPerPublisher
            ? DirectoryAdmissionRejection.PublisherEntryCapacity : DirectoryAdmissionRejection.None;
    }

    private static DirectoryLeaseSnapshot Snapshot(Entry entry)
        => new(new(entry.Value.Owner.StationId, entry.Value.Owner.Role, entry.PublisherFingerprint,
            entry.Value.Owner.EndpointId), entry.Value.Announcement);

    private void Expire(string key, Entry entry, DateTimeOffset now, DirectoryOperationDetails? details)
    {
        Remove(key);

        if (details is not null)
        {
            details.AddExpiration(Snapshot(entry), now < entry.Seen);
        }
    }

    private void RemoveExpiredLease(string key, DateTimeOffset now, DirectoryOperationDetails? details)
    {
        // The global cleanup is throttled. An expired target is not an active lease.
        if (_entries.TryGetValue(key, out var entry) && IsExpired(entry, now))
        {
            Expire(key, entry, now, details);
        }
    }

    private DirectoryRegistrationResult Store(string key, DirectoryListing listing, string station,
        string publisher, DateTimeOffset now)
    {
        var created = !_entries.ContainsKey(key);

        if (created)
        {
            _publisherCounts[publisher] = _publisherCounts.GetValueOrDefault(publisher) + 1;
        }

        var entry = new Entry(listing, station, publisher, now);

        _entries[key] = entry;

        if (!_byStation.TryGetValue(station, out var group))
        {
            _byStation.Add(station, group = new(StringComparer.Ordinal));
        }

        group[key] = entry;

        return created ? DirectoryRegistrationResult.Created : DirectoryRegistrationResult.Refreshed;
    }

    private void Remove(string key)
    {
        if (!_entries.Remove(key, out var entry))
        {
            return;
        }

        var group = _byStation[entry.StationFingerprint];

        group.Remove(key);

        if (group.Count == 0)
        {
            _byStation.Remove(entry.StationFingerprint);
        }

        var count = _publisherCounts[entry.PublisherFingerprint] - 1;

        if (count == 0)
        {
            _publisherCounts.Remove(entry.PublisherFingerprint);
        }
        else
        {
            _publisherCounts[entry.PublisherFingerprint] = count;
        }
    }

    // Clean up even when nobody browses the directory and serialize cleanup with writes to
    // avoid removing an entry that was refreshed between inspection and deletion.
    internal void SweepExpired(DirectoryOperationDetails details, DateTimeOffset? clock = null)
    {
        lock (_registrationLock)
        {
            Cleanup(clock ?? DateTimeOffset.UtcNow, details);
        }
    }

    private void Cleanup(DateTimeOffset now, DirectoryOperationDetails? details)
    {
        if (now >= _lastCleanup && now - _lastCleanup < TimeSpan.FromSeconds(2))
        {
            return;
        }

        _lastCleanup = now;

        foreach (var (key, entry) in _entries.Where(item => IsExpired(item.Value, now)).ToArray())
        {
            Expire(key, entry, now, details);
        }

        RemoveExpiredChallenges(now);
    }
}
