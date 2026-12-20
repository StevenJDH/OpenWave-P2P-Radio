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

namespace OpenWave.Discovery.Registration;

/// <summary>
/// Operator-tunable admission and memory bounds. No shared station refresh quota.
/// </summary>
public sealed record DirectoryLimits
{
    public int ClientPerMinute { get; init; } = 120;
    public int PublisherPerMinute { get; init; } = 120;
    public int GlobalPerMinute { get; init; } = 12000;
    public int QueryClientPerMinute { get; init; } = 120;
    public int QueryGlobalPerMinute { get; init; } = 12000;
    public int MaxQueryClients { get; init; } = 20000;
    public int MaxClients { get; init; } = 20000;
    public int MaxPublishers { get; init; } = 20000;
    public int MaxEntries { get; init; } = 10000;
    public int MaxChallenges { get; init; } = 20000;
    public int MaxEntriesPerPublisher { get; init; } = 64;

    public static DirectoryLimits FromEnvironment() => new()
    {
        ClientPerMinute = Read("CLIENT_PER_MINUTE", 120),
        PublisherPerMinute = Read("PUBLISHER_PER_MINUTE", 120),
        GlobalPerMinute = Read("GLOBAL_PER_MINUTE", 12000),
        QueryClientPerMinute = Read("QUERY_CLIENT_PER_MINUTE", 120),
        QueryGlobalPerMinute = Read("QUERY_GLOBAL_PER_MINUTE", 12000),
        MaxQueryClients = Read("MAX_QUERY_CLIENTS", 20000),
        MaxClients = Read("MAX_CLIENTS", 20000),
        MaxPublishers = Read("MAX_PUBLISHERS", 20000),
        MaxEntries = Read("MAX_ENTRIES", 10000),
        MaxChallenges = Read("MAX_CHALLENGES", 20000),
        MaxEntriesPerPublisher = Read("MAX_ENTRIES_PER_PUBLISHER", 64)
    };

    private static int Read(string name, int fallback)
    {
        string variable = $"OPENWAVE_DISCOVERY_{name}";
        string? text = Environment.GetEnvironmentVariable(variable);

        if (text is null)
        {
            return fallback;
        }

        if (int.TryParse(text, out var value) && value is >= 1 and <= 1000000)
        {
            return value;
        }

        throw new ArgumentException($"{variable} must be an integer from 1 to 1000000.");
    }
}

/// <summary>
/// Bounded admission control before crypto, with publisher quotas enforced after authentication.
/// </summary>
internal sealed class DirectoryRegistrationRateLimiter(DirectoryLimits limits)
{
    private static readonly TimeSpan Window = TimeSpan.FromMinutes(1);
    private static readonly TimeSpan CleanupInterval = TimeSpan.FromSeconds(15);

    private readonly record struct Bucket(DateTimeOffset Started, int Count);
    private readonly Dictionary<string, Bucket> _clients = new(StringComparer.Ordinal);
    private readonly Dictionary<string, Bucket> _publishers = new(StringComparer.Ordinal);
    private readonly object _gate = new();
    private Bucket _global;
    private DateTimeOffset _lastCleanup;
    // Query traffic must never consume registration quota or tracked-client slots.
    private readonly object _queryGate = new();
    private readonly Dictionary<string, Bucket> _queryClients = new(StringComparer.Ordinal);
    private Bucket _queryGlobal;
    private DateTimeOffset _lastQueryCleanup;

    internal DirectoryAdmissionRejection AdmitClient(string client, DateTimeOffset now)
    {
        lock (_gate)
        {
            Cleanup(now);

            var global = IsExpired(_global, now) ? new Bucket(now, 0) : _global;

            if (global.Count >= limits.GlobalPerMinute)
            {
                return DirectoryAdmissionRejection.GlobalRate;
            }

            var rejection = Consume(_clients, client, now, limits.ClientPerMinute, limits.MaxClients,
                DirectoryAdmissionRejection.ClientRate, DirectoryAdmissionRejection.ClientCapacity);

            if (rejection != DirectoryAdmissionRejection.None)
            {
                return rejection;
            }

            _global = global with { Count = global.Count + 1 };

            return DirectoryAdmissionRejection.None;
        }
    }

    internal DirectoryAdmissionRejection AdmitQuery(string client, DateTimeOffset? clock = null)
    {
        lock (_queryGate)
        {
            var now = clock ?? DateTimeOffset.UtcNow;

            CleanupQueries(now);

            var global = IsExpired(_queryGlobal, now) ? new Bucket(now, 0) : _queryGlobal;

            if (global.Count >= limits.QueryGlobalPerMinute)
            {
                return DirectoryAdmissionRejection.QueryGlobalRate;
            }

            var rejection = Consume(_queryClients, client, now, limits.QueryClientPerMinute, limits.MaxQueryClients,
                DirectoryAdmissionRejection.QueryClientRate, DirectoryAdmissionRejection.QueryClientCapacity);

            if (rejection != DirectoryAdmissionRejection.None)
            {
                return rejection;
            }

            _queryGlobal = global with { Count = global.Count + 1 };

            return DirectoryAdmissionRejection.None;
        }
    }

    private void CleanupQueries(DateTimeOffset now)
    {
        if (_lastQueryCleanup != default && now >= _lastQueryCleanup && now - _lastQueryCleanup < CleanupInterval)
        {
            return;
        }

        _lastQueryCleanup = now;

        foreach (var key in _queryClients.Where(entry => IsExpired(entry.Value, now))
            .Select(entry => entry.Key).ToArray())
        {
            _queryClients.Remove(key);
        }
    }

    internal DirectoryAdmissionRejection AdmitPublisher(string publisher, DateTimeOffset now)
    {
        lock (_gate)
        {
            Cleanup(now);

            return Consume(_publishers, publisher, now, limits.PublisherPerMinute, limits.MaxPublishers,
                DirectoryAdmissionRejection.PublisherRate, DirectoryAdmissionRejection.PublisherCapacity);
        }
    }

    private static DirectoryAdmissionRejection Consume<TKey>(Dictionary<TKey, Bucket> buckets, TKey key,
        DateTimeOffset now, int limit, int maximumEntries, DirectoryAdmissionRejection rateRejection,
        DirectoryAdmissionRejection capacityRejection) where TKey : notnull
    {
        if (buckets.TryGetValue(key, out var previous))
        {
            var current = IsExpired(previous, now) ? new Bucket(now, 0) : previous;

            if (current.Count >= limit)
            {
                return rateRejection;
            }

            buckets[key] = current with { Count = current.Count + 1 };

            return DirectoryAdmissionRejection.None;
        }

        // A flood of unique keys cannot grow the in-memory tables indefinitely.
        if (buckets.Count >= maximumEntries)
        {
            return capacityRejection;
        }

        buckets.Add(key, new Bucket(now, 1));

        return DirectoryAdmissionRejection.None;
    }

    private static bool IsExpired(Bucket bucket, DateTimeOffset now)
        => now < bucket.Started || now - bucket.Started >= Window;

    private void Cleanup(DateTimeOffset now)
    {
        if (_lastCleanup != default && now >= _lastCleanup &&
            now - _lastCleanup < CleanupInterval)
        {
            return;
        }

        _lastCleanup = now;

        foreach (var key in _clients.Where(entry => IsExpired(entry.Value, now))
            .Select(entry => entry.Key).ToArray())
        {
            _clients.Remove(key);
        }

        foreach (var key in _publishers.Where(entry => IsExpired(entry.Value, now))
            .Select(entry => entry.Key).ToArray())
        {
            _publishers.Remove(key);
        }
    }
}
