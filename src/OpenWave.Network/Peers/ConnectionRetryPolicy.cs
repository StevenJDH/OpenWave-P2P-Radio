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

namespace OpenWave.Network.Peers;

/// <summary>
/// Thread-safe retry scheduling shared by ordinary upstream JOINs and reverse uplinks.
/// Delays are measured after a completed attempt/round, not between UDP packets.
/// </summary>
internal sealed class ConnectionRetryPolicy(Func<double>? randomFraction = null)
{
    private static readonly TimeSpan FastRecovery = RadioNodeLimits.RetryFastRecovery;
    private static readonly TimeSpan FastRetry = RadioNodeLimits.RetryFastInterval;
    private static readonly TimeSpan MaximumRetry = RadioNodeLimits.RetryMaximumInterval;
    private readonly object _gate = new();
    private readonly Func<double> _randomFraction = randomFraction ?? Random.Shared.NextDouble;
    private DateTimeOffset? _outageStarted;
    private DateTimeOffset _nextAttempt = DateTimeOffset.MinValue;
    private int _slowRounds;
    private long _candidateVersion;

    public long CandidateVersion
    {
        get
        {
            lock (_gate)
            {
                return _candidateVersion;
            }
        }
    }

    public bool IsDue(DateTimeOffset now)
    {
        lock (_gate)
        {
            return now >= _nextAttempt;
        }
    }

    public bool IsSlowRecovery(DateTimeOffset now)
    {
        lock (_gate)
        {
            return _outageStarted is { } start && now - start >= FastRecovery;
        }
    }

    public void BeginOutage(DateTimeOffset now)
    {
        lock (_gate)
        {
            _outageStarted = now;
            _slowRounds = 0;
            _nextAttempt = now;
        }
    }

    public void Connected()
    {
        lock (_gate)
        {
            _outageStarted = null;
            _slowRounds = 0;
            _nextAttempt = DateTimeOffset.MinValue;
        }
    }

    public void NewCandidate()
    {
        lock (_gate)
        {
            _candidateVersion++;
            _nextAttempt = DateTimeOffset.MinValue;
        }
    }

    /// <summary>
    /// Schedule the next attempt. A candidate arriving during the previous attempt
    /// overrides the delay, so an in-flight round cannot hide a new route.
    /// </summary>
    public TimeSpan RecordFailure(DateTimeOffset now, long observedCandidateVersion)
    {
        lock (_gate)
        {
            _outageStarted ??= now;

            var interval = NextInterval(now);
            var factor = 1 - RadioNodeLimits.RetryJitterFraction + 2 * RadioNodeLimits.RetryJitterFraction * Math.Clamp(
                _randomFraction(),
                0,
                1);
            var delay = TimeSpan.FromSeconds(Math.Min(MaximumRetry.TotalSeconds,
                interval.TotalSeconds * factor));

            _nextAttempt = observedCandidateVersion == _candidateVersion
                ? now + delay : now;

            return _nextAttempt - now;
        }
    }

    private TimeSpan NextInterval(DateTimeOffset now)
    {
        if (now - _outageStarted!.Value < FastRecovery)
        {
            return FastRetry;
        }

        // 4, 8, 16, 30 seconds (then 30). Cap the shift to avoid overflow.
        var seconds = Math.Min(MaximumRetry.TotalSeconds, RadioNodeLimits.RetrySlowInitialSeconds * (1 << Math.Min(_slowRounds, 3)));

        if (_slowRounds < 3)
        {
            _slowRounds++;
        }

        return TimeSpan.FromSeconds(seconds);
    }
}
