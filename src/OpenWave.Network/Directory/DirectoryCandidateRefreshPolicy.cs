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

using OpenWave.Network.Nodes;

namespace OpenWave.Network.Directory;

/// <summary>
/// Single-worker scheduling for directory queries, independent of UDP retries and leases.
/// </summary>
internal sealed class DirectoryCandidateRefreshPolicy(Func<double>? randomFraction = null)
{
    internal static readonly TimeSpan HealthyInterval = RadioNodeLimits.HealthyCandidateInterval;
    internal static readonly TimeSpan SearchingInterval = RadioNodeLimits.SearchingCandidateInterval;
    internal static readonly TimeSpan MaximumBackoff = RadioNodeLimits.CandidateMaximumBackoff;
    private readonly Func<double> _randomFraction = randomFraction ?? Random.Shared.NextDouble;
    private TimeSpan _nextQuery;
    private bool? _healthy;
    private int _failures;

    // A health transition reschedules normal queries, but must not defeat an
    // existing directory outage backoff. Times are monotonic elapsed times.
    internal bool IsDue(TimeSpan now, bool healthy)
    {
        if (_healthy is { } previous && previous != healthy && _failures == 0)
        {
            _nextQuery = healthy ? now + WithJitter(HealthyInterval) : now;
        }

        _healthy = healthy;

        return now >= _nextQuery;
    }

    internal TimeSpan RecordResult(TimeSpan now, bool healthy, bool success)
    {
        _healthy = healthy;

        var interval = success ? NormalInterval(healthy) : FailureInterval();
        var delay = WithJitter(interval);

        _nextQuery = now + delay;

        return delay;
    }

    private TimeSpan NormalInterval(bool healthy)
    {
        _failures = 0;

        return healthy ? HealthyInterval : SearchingInterval;
    }

    private TimeSpan FailureInterval()
    {
        // 12, 24, 48, 96, 120 seconds. Cap both the exponent and the jitter.
        var seconds = Math.Min(MaximumBackoff.TotalSeconds,
            SearchingInterval.TotalSeconds * (1 << _failures));

        _failures = Math.Min(_failures + 1, 4);

        return TimeSpan.FromSeconds(seconds);
    }

    private TimeSpan WithJitter(TimeSpan interval)
    {
        var low = interval.TotalSeconds * (1 - RadioNodeLimits.RetryJitterFraction);
        var high = Math.Min(MaximumBackoff.TotalSeconds, interval.TotalSeconds * (1 + RadioNodeLimits.RetryJitterFraction));

        // Sample within the bounds rather than clamping the result, so even
        // retries at the ceiling remain spread out across different clients.
        return TimeSpan.FromSeconds(low + (high - low) * Math.Clamp(_randomFraction(), 0, 1));
    }
}
