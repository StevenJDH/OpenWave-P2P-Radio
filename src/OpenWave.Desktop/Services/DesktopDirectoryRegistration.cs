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

using System.Diagnostics;
using System.Security.Cryptography;
using OpenWave.Network.Directory;
using OpenWave.Network.Discovery;
using OpenWave.Protocol.Identity;

namespace OpenWave.Desktop.Services;

internal enum RegistrationVisualState
{
    Disabled, Ready, Pending, Success, Error
}

internal sealed record DirectoryRegistrationStatus(string Text, RegistrationVisualState State)
{
    // The status card samples once per second. Keep a fast failed retry visible
    // for two seconds without delaying publication, withdrawal or the next refresh.
    private static readonly TimeSpan RetryDisplayDuration = TimeSpan.FromSeconds(2);

    internal long? RetryStarted { get; init; }

    internal DirectoryRegistrationStatus ForDisplay(long now, string retryMessage)
    {
        if (State == RegistrationVisualState.Error && RetryStarted is { } started &&
            Stopwatch.GetElapsedTime(started, now) < RetryDisplayDuration)
        {
            return new(retryMessage, RegistrationVisualState.Pending);
        }

        return this;
    }
}

internal sealed record DirectoryRegistrationSnapshot(StationAnnouncement? Announcement, bool UsesStun = false);

/// <summary>
/// One independent publication generation. Only immutable snapshots cross the session boundary.
/// </summary>
internal sealed class DesktopDirectoryRegistration
{
    private readonly DirectoryClient _directory;
    private readonly Uri _url;
    private readonly bool _relay;
    private readonly string _privateEndpointMessage;
    private readonly Func<StationIdentity> _createIdentity;
    private readonly CancellationTokenSource _stop = new();
    private readonly Task _worker;
    private StationIdentity? _identity;
    private DirectoryPublisher? _publisher;
    private DirectoryRegistrationSnapshot _snapshot;
    private DirectoryRegistrationStatus _status;

    internal DesktopDirectoryRegistration(DirectoryClient directory, Uri url, bool relay,
        DirectoryRegistrationSnapshot snapshot, string privateEndpointMessage,
        Func<StationIdentity> createIdentity, StationIdentity? identity = null)
    {
        _directory = directory;
        _url = url;
        _relay = relay;
        _snapshot = snapshot;
        _privateEndpointMessage = privateEndpointMessage;
        _createIdentity = createIdentity;
        _identity = identity;
        _status = PendingStatus();

        // RunAsync must reach its cleanup block even if retirement starts immediately.
        _worker = Task.Run(RunAsync, CancellationToken.None);
    }

    internal DirectoryRegistrationStatus Status
        => Volatile.Read(ref _status).ForDisplay(Stopwatch.GetTimestamp(), RetryMessage());

    internal void Update(DirectoryRegistrationSnapshot snapshot)
        => Volatile.Write(ref _snapshot, snapshot);

    // Called once by the UI owner when retiring this generation. The returned task is
    // intentionally independent of session shutdown. It never uses the audio or peer node.
    internal async Task RetireAsync()
    {
        try
        {
            try
            {
                await _stop.CancelAsync().ConfigureAwait(false);
            }
            catch (Exception error)
            {
                Trace.TraceError($"Directory registration cancellation failed: {error}");
            }

            await _worker.ConfigureAwait(false);
        }
        catch (Exception error)
        {
            Trace.TraceError($"Directory registration retirement failed: {error}");
        }
        finally
        {
            _stop.Dispose();
        }
    }

    private DirectoryRegistrationStatus PendingStatus()
        => new(_relay ? "Waiting for verified station audio or the next registration refresh."
            : "Registering with directory…", RegistrationVisualState.Pending);

    private bool Active(CancellationToken ct)
        => !ct.IsCancellationRequested && Volatile.Read(ref _snapshot).Announcement is not null;

    private void SetStatus(string text, RegistrationVisualState state, long? retryStarted = null)
        => Volatile.Write(ref _status, new DirectoryRegistrationStatus(text, state) { RetryStarted = retryStarted });

    private string RetryMessage()
        => _relay ? "Retrying relay registration with directory…" : "Retrying registration with directory…";

    private long? BeginAttempt()
    {
        var previous = Volatile.Read(ref _status);

        if (previous.State == RegistrationVisualState.Error)
        {
            var started = Stopwatch.GetTimestamp();

            SetStatus(RetryMessage(), RegistrationVisualState.Pending);

            return started;
        }

        // A healthy lease remains green while its routine refresh is in progress.
        if (previous.State != RegistrationVisualState.Success)
        {
            SetStatus(_relay ? "Authenticating relay registration with directory…" : "Registering with directory…",
                RegistrationVisualState.Pending);
        }

        return null;
    }

    private async Task RunAsync()
    {
        var ct = _stop.Token;
        using var timer = new PeriodicTimer(TimeSpan.FromSeconds(1));
        var started = Stopwatch.GetTimestamp();
        var next = TimeSpan.Zero;
        var wasEligible = false;

        try
        {
            do
            {
                ct.ThrowIfCancellationRequested();

                var snapshot = Volatile.Read(ref _snapshot);
                var eligible = snapshot.Announcement is not null;
                var now = Stopwatch.GetElapsedTime(started);

                if (eligible != wasEligible || now >= next)
                {
                    wasEligible = eligible;
                    next = now + RelayAdvertisementService.RegistrationInterval;
                    await RefreshAsync(snapshot, ct);
                }
            }
            while (await timer.WaitForNextTickAsync(ct));
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            // Expected when registration is disabled, replaced or the session stops.
        }
        catch (Exception error)
        {
            Trace.TraceError($"Directory registration worker stopped: {error}");
            SetStatus($"Registration stopped: {error.Message}", RegistrationVisualState.Error);
        }
        finally
        {
            await CleanupAsync();
        }
    }

    private async Task RefreshAsync(DirectoryRegistrationSnapshot snapshot, CancellationToken ct)
    {
        long? retryStarted = null;

        try
        {
            if (snapshot.Announcement is not { } announcement)
            {
                Volatile.Write(ref _status, PendingStatus());
                await WithdrawAsync();

                return;
            }

            retryStarted = BeginAttempt();

            if (!await DirectoryRegistrationPolicy.CanPublishAsync(announcement.Host, _url, ct))
            {
                SetStatus(_privateEndpointMessage, RegistrationVisualState.Ready);
                await WithdrawAsync();

                return;
            }

            ct.ThrowIfCancellationRequested();
            _identity ??= _createIdentity();
            _publisher ??= new DirectoryPublisher(_directory, _identity);

            if (await _publisher.PublishAsync(announcement, () => Active(ct), ct))
            {
                SetStatus(SuccessMessage(snapshot), RegistrationVisualState.Success);
            }
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested)
        {
            SetStatus("Directory request timed out. Registration will retry.", RegistrationVisualState.Pending);
        }
        catch (Exception error) when (error is HttpRequestException or IOException or UnauthorizedAccessException or
            CryptographicException or ArgumentException or InvalidOperationException)
        {
            SetStatus($"{(_relay ? "Relay registration" : "Registration")} failed: {error.Message}",
                RegistrationVisualState.Error, retryStarted);
        }
    }

    private string SuccessMessage(DirectoryRegistrationSnapshot snapshot)
    {
        if (_relay)
        {
            return "Registered as a relay with directory and set to refresh every 12 seconds.";
        }

        return snapshot.UsesStun
            ? "Registered public STUN endpoint with directory and set to refresh every 12 seconds."
            : "Registered with directory and set to refresh every 12 seconds.";
    }

    private Task WithdrawAsync() => _publisher?.WithdrawBestEffortAsync() ?? Task.CompletedTask;

    private async Task CleanupAsync()
    {
        try
        {
            await WithdrawAsync();
        }
        finally
        {
            _publisher?.Dispose();
            _identity?.Dispose();
        }
    }
}
