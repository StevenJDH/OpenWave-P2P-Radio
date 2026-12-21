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


// Ignore Spelling: Cooldown

using System.Net;
using OpenWave.Network.Nodes;

namespace OpenWave.Network.Peers;

/// <summary>
/// Bounds candidates, priority and cooldown state together. Explicit invitations and
/// retained alternatives survive for the session, but dynamically learned routes expire.
/// The current parent and primary invitation are protected from capacity eviction.
/// </summary>
internal sealed class UpstreamCandidateCache(TimeProvider? timeProvider = null)
{
    private sealed record Entry(IPEndPoint Endpoint, int Priority, long Seen, bool Retained)
    {
        public long? CooldownStarted { get; init; }
        public TimeSpan Cooldown { get; init; }
        public bool DirectoryRanked { get; init; }
        public int? AvailableSlots { get; init; }
    }

    private readonly TimeProvider _clock = timeProvider ?? TimeProvider.System;
    private readonly Lock _gate = new();
    private readonly Dictionary<string, Entry> _entries = new(StringComparer.Ordinal);
    private string? _parent;

    internal bool Add(IPEndPoint endpoint, int priority = int.MaxValue, bool retain = false)
    {
        lock (_gate)
        {
            var now = _clock.GetTimestamp();

            Prune(now);

            return AddCore(endpoint, priority, now, retain || priority == 0, force: false);
        }
    }

    // Manual searches contribute ordinary learned routes, not ranked directory referrals.
    internal bool AddDiscovered(IPEndPoint endpoint)
    {
        lock (_gate)
        {
            var now = _clock.GetTimestamp();

            Prune(now);

            if (_entries.TryGetValue(endpoint.ToString(), out var existing) && existing.DirectoryRanked)
            {
                return false; // Do not renew sample freshness from an unrelated manual browse.
            }

            return AddCore(endpoint, int.MaxValue, now, retain: false, force: false);
        }
    }

    // DNS recovery cannot renew directory referrals or create another retained primary.
    internal bool AddDnsResolved(IPEndPoint endpoint, int priority)
    {
        lock (_gate)
        {
            var now = _clock.GetTimestamp();

            Prune(now);

            if (_entries.TryGetValue(endpoint.ToString(), out var existing) &&
                (existing.DirectoryRanked || existing.Retained))
            {
                return false;
            }

            return AddCore(endpoint, priority, now, retain: false, force: priority == 0);
        }
    }

    private bool AddCore(
        IPEndPoint endpoint,
        int priority,
        long now,
        bool retain,
        bool force,
        bool directoryRanked = false,
        int? availableSlots = null)
    {
        string key = endpoint.ToString();

        if (_entries.TryGetValue(key, out var existing))
        {
            _entries[key] = existing with
            {
                Priority = UpdatedPriority(existing, priority, retain, directoryRanked),
                Seen = now,
                Retained = existing.Retained || retain,
                DirectoryRanked = directoryRanked || existing.DirectoryRanked,
                AvailableSlots = directoryRanked ? availableSlots : existing.AvailableSlots
            };

            return false;
        }

        if (_entries.Count >= RadioNodeLimits.MaximumUpstreamCandidates && !MakeRoom(priority, force, directoryRanked))
        {
            return false;
        }

        _entries.Add(key, new Entry(endpoint, priority, now, retain)
        {
            DirectoryRanked = directoryRanked,
            AvailableSlots = availableSlots
        });

        return true;
    }

    private bool MakeRoom(int priority, bool force, bool directoryRanked)
    {
        // Never evict the explicit primary or the active parent. Prefer removing the
        // lowest-priority, least-recently-observed route. A new accepted parent can
        // always be retained even if it was evicted while its JOIN was in flight.
        var victim = _entries.Where(item => item.Key != _parent &&
                (item.Value.Priority != 0 || !item.Value.Retained) &&
                (!directoryRanked || !item.Value.Retained))
            .OrderByDescending(item => item.Value.Priority)
            .ThenBy(item => item.Value.Seen)
            .ThenBy(item => item.Key, StringComparer.Ordinal).FirstOrDefault();

        // Do not churn the same full set on each directory refresh. Equally ranked
        // learned routes can enter when an existing route expires.
        if (victim.Key is null || (!force && victim.Value.Priority <= priority))
        {
            return false;
        }

        return _entries.Remove(victim.Key);
    }

    /// <summary>
    /// Refresh ranked routes without losing the explicit primary, current parent or cooldowns.
    /// </summary>
    internal bool RefreshDirectory(IReadOnlyList<(IPEndPoint Endpoint, int? AvailableSlots)> endpoints)
    {
        lock (_gate)
        {
            var now = _clock.GetTimestamp();

            Prune(now);

            // Omitted routes remain eligible until TTL expiry, but fresh sampled routes
            // may displace them. Retained invitations keep their explicit priorities.
            foreach (var key in _entries.Keys.ToArray())
            {
                var entry = _entries[key];

                if (entry.DirectoryRanked)
                {
                    _entries[key] = entry with
                    {
                        Priority = entry.Retained ? entry.Priority : int.MaxValue,
                        DirectoryRanked = false,
                        AvailableSlots = null
                    };
                }
            }

            var added = false;

            for (var i = 0; i < Math.Min(endpoints.Count, RadioNodeLimits.MaximumUpstreamCandidates); i++)
            {
                added |= AddCore(endpoints[i].Endpoint, i + 1, now, retain: false, force: false,
                    directoryRanked: true, availableSlots: endpoints[i].AvailableSlots);
            }

            return added;
        }
    }

    private static int UpdatedPriority(Entry entry, int priority, bool retain, bool directoryRanked)
    {
        if (directoryRanked)
        {
            return entry.Retained ? entry.Priority : priority;
        }

        return entry.DirectoryRanked && !retain ? entry.Priority : Math.Min(priority, entry.Priority);
    }

    internal IPEndPoint[] ReferralSnapshot()
    {
        lock (_gate)
        {
            var now = _clock.GetTimestamp();

            Prune(now);

            return _entries.Values.Where(entry => entry.DirectoryRanked && entry.AvailableSlots != 0 &&
                    !InCooldown(entry, now) && _clock.GetElapsedTime(entry.Seen, now) < RadioNodeLimits.ReferralFreshness)
                .OrderBy(entry => entry.Priority).Select(entry => entry.Endpoint).ToArray();
        }
    }

    internal void SetParent(IPEndPoint? endpoint)
    {
        lock (_gate)
        {
            var now = _clock.GetTimestamp();

            if (_parent is not null && _entries.TryGetValue(_parent, out var previous))
            {
                _entries[_parent] = previous with { Seen = now };
            }

            _parent = endpoint?.ToString();

            if (endpoint is not null)
            {
                AddCore(endpoint, int.MaxValue, now, retain: false, force: true);
            }
        }
    }

    internal void Remove(string key)
    {
        lock (_gate)
        {
            _entries.Remove(key);
        }
    }

    internal void CoolDown(IPEndPoint endpoint, TimeSpan duration)
    {
        lock (_gate)
        {
            string key = endpoint.ToString();

            if (_entries.TryGetValue(key, out var entry))
            {
                _entries[key] = entry with { CooldownStarted = _clock.GetTimestamp(), Cooldown = duration };
            }
        }
    }

    internal bool Contains(IPEndPoint endpoint)
    {
        lock (_gate)
        {
            string key = endpoint.ToString();

            if (!_entries.TryGetValue(key, out var entry))
            {
                return false;
            }

            if (!Expired(key, entry, _clock.GetTimestamp()))
            {
                return true;
            }

            _entries.Remove(key);

            return false;
        }
    }

    internal IPEndPoint[] OrderedSnapshot()
    {
        lock (_gate)
        {
            var now = _clock.GetTimestamp();

            Prune(now);

            return _entries.OrderBy(item => InCooldown(item.Value, now))
                .ThenBy(item => item.Value.Priority).ThenBy(item => item.Key, StringComparer.Ordinal)
                .Select(item => item.Value.Endpoint).ToArray();
        }
    }

    internal void Sweep()
    {
        lock (_gate)
        {
            Prune(_clock.GetTimestamp());
        }
    }

    private bool Expired(string key, Entry entry, long now)
        => key != _parent && !entry.Retained &&
            _clock.GetElapsedTime(entry.Seen, now) >= RadioNodeLimits.LearnedCandidateLifetime;

    private bool InCooldown(Entry entry, long now)
        => entry.CooldownStarted is { } started && _clock.GetElapsedTime(started, now) < entry.Cooldown;

    private void Prune(long now)
    {
        foreach (var key in _entries.Where(item => Expired(item.Key, item.Value, now))
            .Select(item => item.Key).ToArray())
        {
            _entries.Remove(key);
        }
    }
}
