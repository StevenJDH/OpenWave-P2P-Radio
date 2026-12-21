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

using System.Security.Cryptography;
using OpenWave.Discovery.Infrastructure;
using OpenWave.Discovery.Registration;
using OpenWave.Network.Directory;
using OpenWave.Protocol;

namespace OpenWave.Discovery.Stations;

public enum DirectoryRegistrationResult
{
    ChallengeIssued, Created, Refreshed, Withdrawn, InvalidSignature, Replay, RateLimited
}

public sealed partial class StationDirectory
{
    private sealed record PendingChallenge(DirectoryRegistrationOwner Owner, string Key,
        DateTimeOffset Issued);
    private readonly Dictionary<string, PendingChallenge> _challenges = new(StringComparer.Ordinal);
    private readonly Dictionary<string, HashSet<string>> _challengesByOwner = new(StringComparer.Ordinal);
    private readonly Lock _registrationLock = new();
    private readonly Guid _instance = Guid.NewGuid();
    private readonly DirectoryLimits _limits;
    private readonly DirectoryRegistrationRateLimiter _rateLimiter;
    internal static readonly TimeSpan ChallengeLifetime = TimeSpan.FromSeconds(15);

    public StationDirectory(DirectoryLimits? limits = null)
    {
        _limits = limits ?? new();
        _rateLimiter = new(_limits);
    }

    public DirectoryRegistrationResult IssueChallenge(DirectoryRegistrationOwner? owner,
        out DirectoryChallenge? challenge, DateTimeOffset? clock = null)
        => IssueChallenge(owner, out challenge, clock, null);

    internal DirectoryRegistrationResult IssueChallenge(DirectoryRegistrationOwner? owner,
        out DirectoryChallenge? challenge, DateTimeOffset? clock, DirectoryOperationDetails? details)
    {
        challenge = null;

        if (owner is null || !owner.TryGetKey(out var key, out _, out var publisher))
        {
            return DirectoryRegistrationResult.InvalidSignature;
        }

        details?.SetIdentity(owner, publisher);

        lock (_registrationLock)
        {
            var now = clock ?? DateTimeOffset.UtcNow;

            Cleanup(now, details);

            if (_challenges.Count >= _limits.MaxChallenges)
            {
                return Reject(DirectoryAdmissionRejection.ChallengeCapacity, details);
            }

            challenge = CreateChallenge(owner, key, now);

            return DirectoryRegistrationResult.ChallengeIssued;
        }
    }

    public DirectoryRegistrationResult Register(SignedStationRegistration? registration,
        out DirectoryRegistrationReply? reply, DateTimeOffset? clock = null)
        => Register(registration, out reply, clock, null);

    internal DirectoryRegistrationResult Register(SignedStationRegistration? registration,
        out DirectoryRegistrationReply? reply, DateTimeOffset? clock, DirectoryOperationDetails? details)
    {
        reply = null;

        if (registration?.Owner is not { } owner || registration.Challenge is not { } challenge ||
            !challenge.IsValid() || !owner.TryGetKey(out var key, out var station, out var publisher))
        {
            return DirectoryRegistrationResult.InvalidSignature;
        }

        details?.SetIdentity(owner, publisher);

        // Cheap challenge lookup before verifying the more expensive payload signature.
        lock (_registrationLock)
        {
            var now = clock ?? DateTimeOffset.UtcNow;

            Cleanup(now, details);

            if (!MatchesChallenge(challenge, owner, now))
            {
                return DirectoryRegistrationResult.Replay;
            }
        }

        if (!DirectoryRegistrationSignatures.Verify(registration))
        {
            return DirectoryRegistrationResult.InvalidSignature;
        }

        if (details is not null)
        {
            details.Authenticated = true;
        }

        lock (_registrationLock)
        {
            // Recheck the token after crypto. Only one concurrent submit can win.
            var now = clock ?? DateTimeOffset.UtcNow;

            if (!MatchesChallenge(challenge, owner, now))
            {
                return DirectoryRegistrationResult.Replay;
            }

            var rejection = _rateLimiter.AdmitPublisher(publisher, now);

            if (rejection != DirectoryAdmissionRejection.None)
            {
                return Reject(rejection, details);
            }

            Cleanup(now, details);

            return CommitRegistration(registration, key, station, publisher, now, out reply, details);
        }
    }

    // Called only while holding the registration lock, after signature and admission checks.
    private DirectoryRegistrationResult CommitRegistration(SignedStationRegistration registration,
        string key, string station, string publisher, DateTimeOffset now, out DirectoryRegistrationReply? reply,
        DirectoryOperationDetails? details)
    {
        reply = null;
        RemoveExpiredLease(key, now, details);

        if (!registration.Withdraw)
        {
            var rejection = StorageRejection(key, publisher);

            if (rejection != DirectoryAdmissionRejection.None)
            {
                return Reject(rejection, details);
            }
        }

        if (details is not null && _entries.TryGetValue(key, out var previous))
        {
            details.Previous = Snapshot(previous);
        }

        // All older challenges for this lease become unusable after an accepted write.
        // This also prevents a delayed refresh from resurrecting a withdrawn entry.
        InvalidateChallenges(key);

        if (registration.Withdraw)
        {
            Remove(key);

            return DirectoryRegistrationResult.Withdrawn;
        }

        var result = Store(key, new(registration.Owner, registration.Announcement), station, publisher, now);

        if (details is not null)
        {
            details.Current = Snapshot(_entries[key]);
        }

        reply = new(CreateChallenge(registration.Owner, key, now));

        return result;
    }

    private static DirectoryRegistrationResult Reject(
        DirectoryAdmissionRejection rejection,
        DirectoryOperationDetails? details)
    {
        if (details is not null)
        {
            details.Rejection = rejection;
        }

        return DirectoryRegistrationResult.RateLimited;
    }

    private bool MatchesChallenge(DirectoryChallenge challenge, DirectoryRegistrationOwner owner, DateTimeOffset now)
        => challenge.DirectoryInstance == _instance && _challenges.TryGetValue(challenge.Nonce, out var pending) &&
            pending.Owner == owner && !ChallengeExpired(pending, now);

    private static bool ChallengeExpired(PendingChallenge pending, DateTimeOffset now)
        => now < pending.Issued || now - pending.Issued >= ChallengeLifetime;

    private DirectoryChallenge CreateChallenge(DirectoryRegistrationOwner owner, string key, DateTimeOffset now)
    {
        string nonce;

        do
        {
            nonce = Base64Url.Encode(RandomNumberGenerator.GetBytes(32));
        }
        while (_challenges.ContainsKey(nonce));
        _challenges.Add(nonce, new(owner, key, now));

        if (!_challengesByOwner.TryGetValue(key, out var tokens))
        {
            tokens = new(StringComparer.Ordinal);
            _challengesByOwner.Add(key, tokens);
        }

        tokens.Add(nonce);

        return new(_instance, nonce);
    }

    private void InvalidateChallenges(string key)
    {
        if (!_challengesByOwner.Remove(key, out var tokens))
        {
            return;
        }

        foreach (var token in tokens)
        {
            _challenges.Remove(token);
        }
    }

    private void RemoveExpiredChallenges(DateTimeOffset now)
    {
        foreach (var (nonce, pending) in _challenges.Where(item => ChallengeExpired(item.Value, now)).ToArray())
        {
            _challenges.Remove(nonce);

            var tokens = _challengesByOwner[pending.Key];

            tokens.Remove(nonce);

            if (tokens.Count == 0)
            {
                _challengesByOwner.Remove(pending.Key);
            }
        }
    }
}
