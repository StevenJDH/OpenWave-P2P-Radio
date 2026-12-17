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

using System.Net;
using OpenWave.Network.Discovery;
using OpenWave.Protocol.Identity;

namespace OpenWave.Network.Directory;

/// <summary>
/// One station lease, one directory, one endpoint ID. The caller owns the signing key.
/// </summary>
public sealed class DirectoryPublisher(DirectoryClient directory, StationIdentity identity) : IDisposable
{
    private readonly Guid _endpointId = Guid.NewGuid();
    private DirectoryRegistrationOwner? _owner;
    private DirectoryChallenge? _nextChallenge;
    private StationAnnouncement? _lastAttempt;
    private readonly SemaphoreSlim _gate = new(1, 1);

    /// <summary>
    /// Successful response to the last operation admitted through the gate, or null for an unacknowledged or skipped operation.
    /// Read after awaiting the operation, without another concurrent caller.
    /// </summary>
    public HttpStatusCode? LastOperationStatusCode { get; private set; }

    public async Task<bool> PublishAsync(StationAnnouncement announcement, Func<bool> active, CancellationToken ct)
    {
        await _gate.WaitAsync(ct);

        try
        {
            LastOperationStatusCode = null;

            if (!active())
            {
                return false;
            }

            var owner = new DirectoryRegistrationOwner(announcement.StationId, announcement.PublicKey,
                identity.PublicKey, _endpointId, announcement.Role);

            if (_owner is not null && _owner != owner)
            {
                throw new InvalidOperationException("A publisher session cannot change its station or role.");
            }

            _owner = owner;

            return await SubmitAsync(announcement, owner, withdraw: false, active, ct);
        }
        finally
        {
            _gate.Release();
        }
    }

    public async Task WithdrawAsync(CancellationToken ct)
    {
        await _gate.WaitAsync(ct);

        try
        {
            LastOperationStatusCode = null;

            if (_lastAttempt is not { } announcement || _owner is not { } owner)
            {
                return;
            }

            await SubmitAsync(announcement, owner, withdraw: true, () => true, ct);
            _lastAttempt = null;
        }
        finally
        {
            _gate.Release();
        }
    }

    /// <summary>
    /// Bounded, best-effort graceful removal. Crashes and failures still use the TTL.
    /// </summary>
    public Task WithdrawBestEffortAsync() => WithdrawBestEffortAsync(null);

    /// <summary>
    /// Reports a failed withdrawal to the caller's diagnostics when supplied.
    /// </summary>
    public async Task WithdrawBestEffortAsync(Action<Exception>? reportFailure)
    {
        using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(3));

        try
        {
            await WithdrawAsync(deadline.Token);
        }
        catch (Exception ex) when (ex is HttpRequestException or OperationCanceledException or ArgumentException or InvalidOperationException or System.Security.Cryptography.CryptographicException or IOException)
        {
            if (reportFailure is not null)
            {
                reportFailure(ex);
            }
            else
            {
                System.Diagnostics.Trace.TraceWarning($"Directory lease withdrawal failed: {ex.Message}");
            }
        }
    }

    public void Dispose() => _gate.Dispose();

    private async Task<bool> SubmitAsync(StationAnnouncement announcement, DirectoryRegistrationOwner owner,
        bool withdraw, Func<bool> active, CancellationToken ct)
    {
        for (var attempt = 0; attempt < 2; attempt++)
        {
            if (!active())
            {
                return false;
            }

            var challenge = _nextChallenge ?? await directory.ChallengeAsync(owner, ct);

            _nextChallenge = null; // Never reuse a possibly consumed token after an uncertain HTTP result.
            ct.ThrowIfCancellationRequested();

            if (!active())
            {
                return false;
            }

            var signed = DirectoryRegistrationSignatures.Sign(announcement, owner, identity, challenge, withdraw);
            // Only a submission can create a lease. A lost response may hide a successful commit.
            if (!withdraw)
            {
                _lastAttempt = announcement;
            }

            var reply = await directory.SubmitAsync(signed, ct);

            if (reply is not { } accepted)
            {
                continue;
            }

            LastOperationStatusCode = accepted.StatusCode;
            _nextChallenge = withdraw ? null : accepted.Reply.NextChallenge;

            return active();
        }

        throw new HttpRequestException("Directory challenge expired or was rejected. Registration will retry.");
    }
}
