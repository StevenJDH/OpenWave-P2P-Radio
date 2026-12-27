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

using System.Globalization;
using System.Text;
using Microsoft.Extensions.Logging;
using OpenWave.Discovery.Registration;
using OpenWave.Discovery.Stations;
using OpenWave.Logging;

namespace OpenWave.Discovery.Infrastructure.Logging;

/// <summary>
/// Discovery-specific events without logging request payloads, private keys or challenge tokens.
/// </summary>
internal sealed partial class DiscoveryLog
{
    internal const string CategoryPrefix = "OpenWave.Discovery.";

    private const string RequestsPerMinuteSuffix = " requests/min";

    private static readonly CategoryLogEvents Events = new() { Information = Text };

    private readonly CategoryLogger _server;
    private readonly CategoryLogger _limitsLog;
    private readonly CategoryLogger _security;
    private readonly IdentityLog _registration;
    private readonly CategoryLogger _refresh;
    private readonly IdentityLog _challenge;
    private readonly CategoryLogger _query;
    private readonly CategoryLogger _health;
    private readonly CategoryLogger _request;
    private readonly CategoryLogger _expiration;
    private readonly DirectoryLimits _limits;
    private readonly RejectionLogThrottle _throttle = new();

    public DiscoveryLog(ILoggerFactory factory, DirectoryLimits limits)
    {
        _server = Category(factory, "Server");
        _limitsLog = Category(factory, "Limits");
        _security = Category(factory, "Security");
        _registration = new IdentityLog(factory.CreateLogger($"{CategoryPrefix}Registration"));
        _refresh = Category(factory, "Refresh");
        _challenge = new IdentityLog(factory.CreateLogger($"{CategoryPrefix}Challenge"));
        _query = Category(factory, "Query");
        _health = Category(factory, "Health");
        _request = Category(factory, "Request");
        _expiration = Category(factory, "Expiration");
        _limits = limits;
    }

    private static CategoryLogger Category(ILoggerFactory factory, string name) => new(factory.CreateLogger($"{CategoryPrefix}{name}"), Events);

    internal void Startup(string environment, IEnumerable<string> addresses, bool trustedProxies)
    {
        _server.Startup("OpenWave Discovery");
        _server.Information($"Environment: {environment}");

        foreach (var address in addresses)
        {
            _server.Information($"Listening on {address}");
        }

        _security.Information(trustedProxies ? "Trusted proxies: explicitly configured (one hop)" : "Trusted proxies: not configured");

        var limitsLogger = _limitsLog.Logger;

        Limit(limitsLogger, "Client", _limits.ClientPerMinute, RequestsPerMinuteSuffix);
        Limit(limitsLogger, "Publisher", _limits.PublisherPerMinute, " mutations/min");
        Limit(limitsLogger, "Global", _limits.GlobalPerMinute, RequestsPerMinuteSuffix);
        Limit(limitsLogger, "Query client", _limits.QueryClientPerMinute, RequestsPerMinuteSuffix);
        Limit(limitsLogger, "Query global", _limits.QueryGlobalPerMinute, RequestsPerMinuteSuffix);
        Limit(limitsLogger, "Maximum tracked query clients", _limits.MaxQueryClients, string.Empty);
        Limit(limitsLogger, "Maximum registrations", _limits.MaxEntries, string.Empty);
        Limit(limitsLogger, "Maximum challenges", _limits.MaxChallenges, string.Empty);
        Limit(limitsLogger, "Maximum registrations per publisher", _limits.MaxEntriesPerPublisher, string.Empty);
        Limit(limitsLogger, "Maximum tracked clients", _limits.MaxClients, string.Empty);
        Limit(limitsLogger, "Maximum tracked publishers", _limits.MaxPublishers, string.Empty);
        Limit(_server.Logger, "Registration lifetime", (int)StationDirectory.Expiry.TotalSeconds, " seconds");
        Limit(_server.Logger, "Challenge lifetime", (int)StationDirectory.ChallengeLifetime.TotalSeconds, " seconds");

        _server.Ready();
    }

    internal void Shutdown() => _server.Shutdown();

    internal void Expirations(DirectoryOperationDetails details)
    {
        if (!_expiration.IsEnabled(LogLevel.Information) || details.Expirations is not { } expired)
        {
            return;
        }

        foreach (var item in expired)
        {
            var lease = item.Lease;
            var identity = lease.Identity;
            string reason = item.ClockMovedBackwards ? "Server clock moved backwards" :
                $"No refresh within {StationDirectory.Expiry.TotalSeconds:0} seconds";

            Write(_expiration.Logger, LogLevel.Information, new Expired(lease, reason));
            DebugIdentity(_expiration.Logger, identity);
        }
    }

    internal void Complete(
        DirectoryOperationDetails details,
        string route,
        string outcome,
        int? status,
        double elapsedMs)
    {
        Expirations(details);

        switch (details.Result)
        {
            case DirectoryRegistrationResult.Created:
            case DirectoryRegistrationResult.Refreshed:
                Published(details, outcome, elapsedMs);

                return;
            case DirectoryRegistrationResult.Withdrawn:
                Withdrawn(details, outcome, elapsedMs);

                return;
            case DirectoryRegistrationResult.ChallengeIssued:
                if (details.Identity is { } claim)
                {
                    LogChallenge(claim, outcome, elapsedMs);
                }

                return;
        }

        if (status is 400 or 401 or 409 or 429)
        {
            Reject(details, route, outcome, status.Value, elapsedMs);
        }
        else if (status is >= 500)
        {
            ServerError(_request.Logger, "Server error", route, outcome, elapsedMs);
        }
        else if (details.StationPage is not null || details.Page is not null)
        {
            LogQuery(details, route, outcome, elapsedMs);
        }
        else
        {
            var category = route == "GET /health" ? _health : _request;

            Request(category.Logger, route, outcome, elapsedMs);
        }
    }

    private void LogChallenge(DirectoryLogIdentity claim, string outcome, double elapsedMs)
    {
        if (!_challenge.Logger.IsEnabled(LogLevel.Debug))
        {
            return;
        }

        _challenge.Challenge("Issued", Role(claim), outcome, elapsedMs, claim.StationId, Publisher(claim), Lease(claim));
        DebugIdentity(_challenge.Logger, claim);
    }

    private void LogQuery(DirectoryOperationDetails details, string route, string outcome, double elapsedMs)
    {
        if (!_query.IsEnabled(LogLevel.Information))
        {
            return;
        }

        if (details.StationPage is { } stationPage)
        {
            var query = new Queried(outcome, elapsedMs, route, stationPage.PageSize, stationPage.PageNumber > 1,
                stationPage.Stations.Sum(group => group.Items.Length),
                stationPage.TotalCount > (long)stationPage.PageNumber * stationPage.PageSize);

            Write(_query.Logger, LogLevel.Information, query);
        }
        else if (details.Page is { } page)
        {
            var query = new Queried(outcome, elapsedMs, details.QueryStation ?? "all stations", details.QueryLimit,
                details.Continuation, page.Items.Length, page.NextCursor is not null);

            Write(_query.Logger, LogLevel.Information, query);
        }
    }

    private void Published(DirectoryOperationDetails details, string outcome, double elapsedMs)
    {
        if (details.Current is not { } current)
        {
            return;
        }

        var identity = current.Identity;
        var created = details.Result == DirectoryRegistrationResult.Created;
        string changes = details.Previous is { } previous ? Changes(previous, current) : string.Empty;

        if (!created && changes.Length == 0)
        {
            if (!_refresh.IsEnabled(LogLevel.Information))
            {
                return;
            }

            Write(_refresh.Logger, LogLevel.Information, new Refreshed(current, outcome, elapsedMs));
            DebugIdentity(_refresh.Logger, identity);

            return;
        }

        FullLease(created ? DirectoryRegistrationResult.Created : DirectoryRegistrationResult.Refreshed,
            current, outcome, elapsedMs, changes);
    }

    private void Withdrawn(DirectoryOperationDetails details, string outcome, double elapsedMs)
    {
        if (details.Previous is { } previous)
        {
            FullLease(DirectoryRegistrationResult.Withdrawn, previous, outcome, elapsedMs, string.Empty);
        }
        else if (details.Identity is { } identity)
        {
            if (_registration.Logger.IsEnabled(LogLevel.Information))
            {
                _registration.AbsentWithdrawal("Withdrawn (already absent)", Role(identity), outcome, elapsedMs,
                    identity.StationId, Publisher(identity), Lease(identity));
            }

            DebugIdentity(_registration.Logger, identity);
        }
    }

    private void FullLease(
        DirectoryRegistrationResult operation,
        DirectoryLeaseSnapshot lease,
        string outcome,
        double elapsedMs,
        string changes)
    {
        if (!_registration.Logger.IsEnabled(LogLevel.Information))
        {
            return;
        }

        var identity = lease.Identity;
        string announcedName = lease.Announcement.Name;

        if (lease.Announcement.Descriptor is { } descriptor && descriptor.Name != announcedName)
        {
            changes = $"{changes}\nAdvertised name: {LogText.Quote(announcedName)}";
        }

        Write(_registration.Logger, LogLevel.Information, new LeaseEvent(lease, operation, outcome, elapsedMs, changes));
        DebugIdentity(_registration.Logger, identity);
    }

    internal static string Changes(DirectoryLeaseSnapshot previous, DirectoryLeaseSnapshot current)
    {
        StringBuilder? lines = null;

        AddChange(ref lines, "Endpoint", Endpoint(previous), Endpoint(current));
        AddChange(ref lines, "Station name", Name(previous), Name(current));
        AddChange(ref lines, "Broadcast mode (advertised)", Mode(previous), Mode(current));
        AddChange(ref lines, "Metadata", Metadata(previous), Metadata(current));

        if (HasDifferentAdvertisedName(previous) || HasDifferentAdvertisedName(current))
        {
            AddChange(ref lines, "Advertised name", LogText.Quote(previous.Announcement.Name),
                LogText.Quote(current.Announcement.Name));
        }

        return lines?.ToString() ?? string.Empty;
    }

    private static void AddChange(ref StringBuilder? lines, string field, string before, string after)
    {
        if (!string.Equals(before, after, StringComparison.Ordinal))
        {
            lines ??= new StringBuilder();
            lines.Append($"\n{field} changed: {before} -> {after}");
        }
    }

    private static bool HasDifferentAdvertisedName(DirectoryLeaseSnapshot lease)
        => lease.Announcement.Descriptor is { } descriptor && descriptor.Name != lease.Announcement.Name;

    private void Reject(DirectoryOperationDetails details, string route, string outcome, int status, double elapsedMs)
    {
        var level = status == 409 ? LogLevel.Information : LogLevel.Warning;

        if (!_security.IsEnabled(level) || !_throttle.TryLog(status, details.Rejection, DateTimeOffset.UtcNow, out var suppressed))
        {
            return;
        }

        string reason = status switch
        {
            400 => "Invalid request or query",
            401 => "Invalid identity or signature",
            409 => "Challenge expired, invalidated or replayed",
            _ => AdmissionReason(details.Rejection)
        };

        string identityText = string.Empty;

        if (details.Identity is { } identity)
        {
            string label = details.Authenticated ? "Authenticated" : "Claimed";
            identityText = $"\n{label} identity: {Role(identity)} - Station ID: {identity.StationId:D} - Publisher: {Publisher(identity)} - Lease: {Lease(identity)}";
        }

        string repeated = suppressed > 0 ? $"\nSimilar rejections suppressed since previous log: {suppressed}" : string.Empty;

        Write(_security.Logger, level, new Rejected(route, outcome, elapsedMs, reason, identityText, repeated));
    }

    private string AdmissionReason(DirectoryAdmissionRejection reason) => reason switch
    {
        DirectoryAdmissionRejection.ClientRate => $"Client request limit reached ({_limits.ClientPerMinute}{RequestsPerMinuteSuffix})",
        DirectoryAdmissionRejection.GlobalRate => $"Global request limit reached ({_limits.GlobalPerMinute}{RequestsPerMinuteSuffix})",
        DirectoryAdmissionRejection.ClientCapacity => $"Tracked client capacity reached ({_limits.MaxClients})",
        DirectoryAdmissionRejection.QueryClientRate => $"Query client request limit reached ({_limits.QueryClientPerMinute}{RequestsPerMinuteSuffix})",
        DirectoryAdmissionRejection.QueryGlobalRate => $"Query global request limit reached ({_limits.QueryGlobalPerMinute}{RequestsPerMinuteSuffix})",
        DirectoryAdmissionRejection.QueryClientCapacity => $"Tracked query client capacity reached ({_limits.MaxQueryClients})",
        DirectoryAdmissionRejection.BrowseConcurrency => "Concurrent grouped directory read limit reached",
        DirectoryAdmissionRejection.PublisherRate => $"Publisher mutation limit reached ({_limits.PublisherPerMinute} mutations/min)",
        DirectoryAdmissionRejection.PublisherCapacity => $"Tracked publisher capacity reached ({_limits.MaxPublishers})",
        DirectoryAdmissionRejection.ChallengeCapacity => $"Outstanding challenge capacity reached ({_limits.MaxChallenges})",
        DirectoryAdmissionRejection.EntryCapacity => $"Registration capacity reached ({_limits.MaxEntries})",
        DirectoryAdmissionRejection.PublisherEntryCapacity => $"Registrations per publisher capacity reached ({_limits.MaxEntriesPerPublisher})",
        _ => "Admission limit reached"
    };

    internal void Failed(string route, Exception exception) => Failure(_request.Logger, "Request failed", route, exception.GetType().Name);

    private static string Role(DirectoryLogIdentity identity) => identity.Role.ToUpperInvariant();

    private static string Publisher(DirectoryLogIdentity identity) => identity.PublisherFingerprint[..16];

    private static string Lease(DirectoryLogIdentity identity) => identity.EndpointId.ToString("N")[..8];

    private static string Name(DirectoryLeaseSnapshot lease) => LogText.Quote(lease.Announcement.Descriptor?.Name ?? lease.Announcement.Name);

    private static string Mode(DirectoryLeaseSnapshot lease) => lease.Announcement.IsRecast ? "RECAST" : "LIVE";

    private static string Metadata(DirectoryLeaseSnapshot lease) => lease.Announcement.Descriptor is null ? "Unverified" : "Verified origin name";

    private static string Endpoint(DirectoryLeaseSnapshot lease)
        => $"{LogText.Escape(lease.Announcement.Host)}:{lease.Announcement.Port.ToString(CultureInfo.InvariantCulture)}";

    private static void DebugIdentity(ILogger logger, DirectoryLogIdentity identity)
        => Identity(logger, identity.StationId, identity.PublisherFingerprint, identity.EndpointId);

    [LoggerMessage(LogEventIds.Information, LogLevel.Information, "{EventHeading}{Message}")]
    private static partial void Text(ILogger logger, string eventHeading, string message);

    [LoggerMessage(LogEventIds.Field, LogLevel.Information, "{Name}: {Value}{Unit}")]
    private static partial void Limit(ILogger logger, string name, int value, string unit);

    [LoggerMessage(LogEventIds.RequestCompleted, LogLevel.Debug, "{EventHeading} - {Outcome} - {ElapsedMs:F2} ms")]
    private static partial void Request(ILogger logger, string eventHeading, string outcome, double elapsedMs);

    [LoggerMessage(LogEventIds.RequestFailed, LogLevel.Error, "{EventHeading} - {Route} - {ErrorType}")]
    private static partial void Failure(ILogger logger, string eventHeading, string route, string errorType);

    [LoggerMessage(LogEventIds.ServerError, LogLevel.Error, "{EventHeading} - {Route} - {Outcome} - {ElapsedMs:F2} ms")]
    private static partial void ServerError(ILogger logger, string eventHeading, string route, string outcome, double elapsedMs);

    [LoggerMessage(LogEventIds.IdentityDetail, LogLevel.Debug, "Identity detail (ownership only if authenticated above)\nStation ID: {StationId}\nPublisher fingerprint: {PublisherFingerprint} - Endpoint ID: {EndpointId}")]
    private static partial void Identity(ILogger logger, Guid stationId, string publisherFingerprint, Guid endpointId);

    private sealed partial class IdentityLog(ILogger logger)
    {
        internal ILogger Logger => logger;

        [LoggerMessage(LogEventIds.ChallengeIssued, LogLevel.Debug, "{EventHeading} - {Role} - {Outcome} - {ElapsedMs:F2} ms\nStation ID: {StationId}\nClaimed publisher: {Publisher} - Lease: {Lease}")]
        internal partial void Challenge(string eventHeading, string role, string outcome, double elapsedMs,
            Guid stationId, string publisher, string lease);

        [LoggerMessage(LogEventIds.RegistrationWithdrawn, LogLevel.Information, "{EventHeading} - {Role} - {Outcome} - {ElapsedMs:F2} ms\nStation ID: {StationId}\nPublisher: {Publisher} - Lease: {Lease}")]
        internal partial void AbsentWithdrawal(string eventHeading, string role, string outcome, double elapsedMs,
            Guid stationId, string publisher, string lease);
    }
}
