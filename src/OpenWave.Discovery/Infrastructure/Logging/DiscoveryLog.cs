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

    private readonly ILogger _server;
    private readonly ILogger _limitsLog;
    private readonly ILogger _security;
    private readonly ILogger _registration;
    private readonly ILogger _refresh;
    private readonly ILogger _challenge;
    private readonly ILogger _query;
    private readonly ILogger _health;
    private readonly ILogger _request;
    private readonly ILogger _expiration;
    private readonly DirectoryLimits _limits;
    private readonly RejectionLogThrottle _throttle = new();

    public DiscoveryLog(ILoggerFactory factory, DirectoryLimits limits)
    {
        _server = Category(factory, "Server");
        _limitsLog = Category(factory, "Limits");
        _security = Category(factory, "Security");
        _registration = Category(factory, "Registration");
        _refresh = Category(factory, "Refresh");
        _challenge = Category(factory, "Challenge");
        _query = Category(factory, "Query");
        _health = Category(factory, "Health");
        _request = Category(factory, "Request");
        _expiration = Category(factory, "Expiration");
        _limits = limits;
    }

    private static ILogger Category(ILoggerFactory factory, string name)
        => factory.CreateLogger($"{CategoryPrefix}{name}");

    internal void Startup(string environment, IEnumerable<string> addresses, bool trustedProxies)
    {
        Text(_server, "OpenWave Discovery");
        Text(_server, $"Environment: {LogText.Escape(environment)}");

        foreach (var address in addresses)
        {
            Text(_server, $"Listening on {LogText.Escape(address)}");
        }

        Text(_security, trustedProxies ? "Trusted proxies: explicitly configured (one hop)" : "Trusted proxies: not configured");
        Limit(_limitsLog, "Client", _limits.ClientPerMinute, " requests/min");
        Limit(_limitsLog, "Publisher", _limits.PublisherPerMinute, " mutations/min");
        Limit(_limitsLog, "Global", _limits.GlobalPerMinute, " requests/min");
        Limit(_limitsLog, "Query client", _limits.QueryClientPerMinute, " requests/min");
        Limit(_limitsLog, "Query global", _limits.QueryGlobalPerMinute, " requests/min");
        Limit(_limitsLog, "Maximum tracked query clients", _limits.MaxQueryClients, string.Empty);
        Limit(_limitsLog, "Maximum registrations", _limits.MaxEntries, string.Empty);
        Limit(_limitsLog, "Maximum challenges", _limits.MaxChallenges, string.Empty);
        Limit(_limitsLog, "Maximum registrations per publisher", _limits.MaxEntriesPerPublisher, string.Empty);
        Limit(_limitsLog, "Maximum tracked clients", _limits.MaxClients, string.Empty);
        Limit(_limitsLog, "Maximum tracked publishers", _limits.MaxPublishers, string.Empty);
        Limit(_server, "Registration lifetime", (int)StationDirectory.Expiry.TotalSeconds, " seconds");
        Limit(_server, "Challenge lifetime", (int)StationDirectory.ChallengeLifetime.TotalSeconds, " seconds");
        Text(_server, "Ready", $". Press {LogText.ShutdownShortcut} to shut down.");
    }

    internal void Shutdown() => Text(_server, "Shutting down", string.Empty);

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

            Expired(_expiration, "Expired", Role(identity), Name(lease), Mode(lease), Metadata(lease), identity.StationId,
                Publisher(identity), Lease(identity), Endpoint(lease), reason);
            DebugIdentity(_expiration, identity);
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
                    Challenge(_challenge, "Issued", Role(claim), outcome, elapsedMs, claim.StationId, Publisher(claim), Lease(claim));
                    DebugIdentity(_challenge, claim);
                }

                return;
        }

        if (status is 400 or 401 or 409 or 429)
        {
            Reject(details, route, outcome, status.Value, elapsedMs);
        }
        else if (status is >= 500)
        {
            ServerError(_request, "Server error", route, outcome, elapsedMs);
        }
        else if (details.StationPage is { } stationPage)
        {
            Queried(_query, "Directory queried", outcome, elapsedMs, route, stationPage.PageSize,
                stationPage.PageNumber > 1, stationPage.Stations.Sum(group => group.Items.Length),
                stationPage.TotalCount > (long)stationPage.PageNumber * stationPage.PageSize);
        }
        else if (details.Page is { } page)
        {
            Queried(_query, "Directory queried", outcome, elapsedMs, details.QueryStation ?? "all stations", details.QueryLimit,
                details.Continuation, page.Items.Length, page.NextCursor is not null);
        }
        else
        {
            Request(route == "GET /health" ? _health : _request, route, outcome, elapsedMs);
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

            Refreshed(_refresh, "Refreshed", Role(identity), outcome, elapsedMs, Name(current), identity.StationId,
                Lease(identity), Endpoint(current));
            DebugIdentity(_refresh, identity);

            return;
        }

        FullLease(created ? "Created" : "Refreshed (changed)", current, outcome, elapsedMs, changes);
    }

    private void Withdrawn(DirectoryOperationDetails details, string outcome, double elapsedMs)
    {
        if (details.Previous is { } previous)
        {
            FullLease("Withdrawn", previous, outcome, elapsedMs, string.Empty);
        }
        else if (details.Identity is { } identity)
        {
            AbsentWithdrawal(_registration, "Withdrawn (already absent)", Role(identity), outcome, elapsedMs, identity.StationId,
                Publisher(identity), Lease(identity));
            DebugIdentity(_registration, identity);
        }
    }

    private void FullLease(
        string operation,
        DirectoryLeaseSnapshot lease,
        string outcome,
        double elapsedMs,
        string changes)
    {
        if (!_registration.IsEnabled(LogLevel.Information))
        {
            return;
        }

        var identity = lease.Identity;
        string announcedName = lease.Announcement.Name;

        if (lease.Announcement.Descriptor is { } descriptor && descriptor.Name != announcedName)
        {
            changes += $"\nAdvertised name: {LogText.Quote(announcedName)}";
        }

        LeaseEvent(_registration, operation, Role(identity), outcome, elapsedMs, Name(lease), Mode(lease), Metadata(lease),
            identity.StationId, Publisher(identity), Lease(identity), Endpoint(lease), changes);
        DebugIdentity(_registration, identity);
    }

    internal static string Changes(DirectoryLeaseSnapshot previous, DirectoryLeaseSnapshot current)
    {
        var lines = new List<string>(5);

        AddChange(lines, "Endpoint", Endpoint(previous), Endpoint(current));
        AddChange(lines, "Station name", Name(previous), Name(current));
        AddChange(lines, "Broadcast mode (advertised)", Mode(previous), Mode(current));
        AddChange(lines, "Metadata", Metadata(previous), Metadata(current));

        if (HasDifferentAdvertisedName(previous) || HasDifferentAdvertisedName(current))
        {
            AddChange(lines, "Advertised name", LogText.Quote(previous.Announcement.Name),
                LogText.Quote(current.Announcement.Name));
        }

        return string.Concat(lines);
    }

    private static bool HasDifferentAdvertisedName(DirectoryLeaseSnapshot lease)
        => lease.Announcement.Descriptor is { } descriptor && descriptor.Name != lease.Announcement.Name;

    private static void AddChange(List<string> lines, string field, string previous, string current)
    {
        if (!string.Equals(previous, current, StringComparison.Ordinal))
        {
            lines.Add($"\n{field} changed: {previous} -> {current}");
        }
    }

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
        string identityText = details.Identity is { } identity
            ? $"\n{(details.Authenticated ? "Authenticated" : "Claimed")} identity: {Role(identity)} - Station ID: {identity.StationId:D} - Publisher: {Publisher(identity)} - Lease: {Lease(identity)}"
            : string.Empty;
        string repeated = suppressed > 0 ? $"\nSimilar rejections suppressed since previous log: {suppressed}" : string.Empty;

        Rejected(_security, level, "Rejected", route, outcome, elapsedMs, reason, identityText, repeated);
    }

    private string AdmissionReason(DirectoryAdmissionRejection reason) => reason switch
    {
        DirectoryAdmissionRejection.ClientRate => $"Client request limit reached ({_limits.ClientPerMinute} requests/min)",
        DirectoryAdmissionRejection.GlobalRate => $"Global request limit reached ({_limits.GlobalPerMinute} requests/min)",
        DirectoryAdmissionRejection.ClientCapacity => $"Tracked client capacity reached ({_limits.MaxClients})",
        DirectoryAdmissionRejection.QueryClientRate => $"Query client request limit reached ({_limits.QueryClientPerMinute} requests/min)",
        DirectoryAdmissionRejection.QueryGlobalRate => $"Query global request limit reached ({_limits.QueryGlobalPerMinute} requests/min)",
        DirectoryAdmissionRejection.QueryClientCapacity => $"Tracked query client capacity reached ({_limits.MaxQueryClients})",
        DirectoryAdmissionRejection.BrowseConcurrency => "Concurrent grouped directory read limit reached",
        DirectoryAdmissionRejection.PublisherRate => $"Publisher mutation limit reached ({_limits.PublisherPerMinute} mutations/min)",
        DirectoryAdmissionRejection.PublisherCapacity => $"Tracked publisher capacity reached ({_limits.MaxPublishers})",
        DirectoryAdmissionRejection.ChallengeCapacity => $"Outstanding challenge capacity reached ({_limits.MaxChallenges})",
        DirectoryAdmissionRejection.EntryCapacity => $"Registration capacity reached ({_limits.MaxEntries})",
        DirectoryAdmissionRejection.PublisherEntryCapacity => $"Registrations per publisher capacity reached ({_limits.MaxEntriesPerPublisher})",
        _ => "Admission limit reached"
    };

    internal void Failed(string route, Exception exception)
        => Failure(_request, "Request failed", route, exception.GetType().Name);

    private static string Role(DirectoryLogIdentity identity) => identity.Role.ToUpperInvariant();
    private static string Publisher(DirectoryLogIdentity identity) => identity.PublisherFingerprint[..16];
    private static string Lease(DirectoryLogIdentity identity) => identity.EndpointId.ToString("N")[..8];
    private static string Name(DirectoryLeaseSnapshot lease)
        => LogText.Quote(lease.Announcement.Descriptor?.Name ?? lease.Announcement.Name);
    private static string Mode(DirectoryLeaseSnapshot lease) => lease.Announcement.IsRecast ? "RECAST" : "LIVE";
    private static string Metadata(DirectoryLeaseSnapshot lease) => lease.Announcement.Descriptor is null ? "Unverified" : "Verified origin name";
    private static string Endpoint(DirectoryLeaseSnapshot lease)
        => $"{LogText.Escape(lease.Announcement.Host)}:{lease.Announcement.Port.ToString(CultureInfo.InvariantCulture)}";

    private static void DebugIdentity(ILogger logger, DirectoryLogIdentity identity)
        => Identity(logger, identity.StationId, identity.PublisherFingerprint, identity.EndpointId);

    private static void Text(ILogger logger, string message) => Text(logger, string.Empty, message);

    [LoggerMessage(100, LogLevel.Information, "{EventHeading}{Message}")]
    private static partial void Text(ILogger logger, string eventHeading, string message);

    [LoggerMessage(101, LogLevel.Information, "{Name}: {Value}{Unit}")]
    private static partial void Limit(ILogger logger, string name, int value, string unit);

    [LoggerMessage(102, LogLevel.Debug, "{EventHeading} - {Role} - {Outcome} - {ElapsedMs:F2} ms\nStation ID: {StationId}\nClaimed publisher: {Publisher} - Lease: {Lease}")]
    private static partial void Challenge(
        ILogger logger,
        string eventHeading,
        string role,
        string outcome,
        double elapsedMs,
        Guid stationId,
        string publisher,
        string lease);

    [LoggerMessage(103, LogLevel.Information, "{EventHeading} - {Role} - {Outcome} - {ElapsedMs:F2} ms\nStation: {StationName} - {Mode} - Metadata: {Metadata}\nStation ID: {StationId}\nPublisher: {Publisher} - Lease: {Lease}\nAdvertised endpoint: {Endpoint}{Changes}")]
    private static partial void LeaseEvent(ILogger logger, string eventHeading, string role, string outcome, double elapsedMs,
        string stationName, string mode, string metadata, Guid stationId, string publisher, string lease, string endpoint, string changes);

    [LoggerMessage(104, LogLevel.Information, "{EventHeading} - {Role} - {Outcome} - {ElapsedMs:F2} ms\n{StationName} - Station ID: {StationId} - Lease: {Lease} - {Endpoint}")]
    private static partial void Refreshed(ILogger logger, string eventHeading, string role, string outcome, double elapsedMs, string stationName,
        Guid stationId, string lease, string endpoint);

    [LoggerMessage(105, LogLevel.Information, "{EventHeading} - {Role} - {Outcome} - {ElapsedMs:F2} ms\nStation ID: {StationId}\nPublisher: {Publisher} - Lease: {Lease}")]
    private static partial void AbsentWithdrawal(
        ILogger logger,
        string eventHeading,
        string role,
        string outcome,
        double elapsedMs,
        Guid stationId,
        string publisher,
        string lease);

    [LoggerMessage(106, LogLevel.Information, "{EventHeading} - {Role}\nStation: {StationName} - {Mode} - Metadata: {Metadata}\nStation ID: {StationId}\nPublisher: {Publisher} - Lease: {Lease}\nAdvertised endpoint: {Endpoint}\nReason: {Reason}")]
    private static partial void Expired(ILogger logger, string eventHeading, string role, string stationName, string mode, string metadata,
        Guid stationId, string publisher, string lease, string endpoint, string reason);

    [LoggerMessage(107, LogLevel.Information, "{EventHeading} - {Outcome} - {ElapsedMs:F2} ms\nScope: {Scope} - Limit: {Limit} - Continuation: {Continuation}\nListings returned: {Count} - More results: {More}")]
    private static partial void Queried(
        ILogger logger,
        string eventHeading,
        string outcome,
        double elapsedMs,
        string scope,
        int limit,
        bool continuation,
        int count,
        bool more);

    [LoggerMessage(EventId = 108, Message = "{EventHeading} - {Route} - {Outcome} - {ElapsedMs:F2} ms\nReason: {Reason}{Identity}{Repeated}")]
    private static partial void Rejected(
        ILogger logger,
        LogLevel level,
        string eventHeading,
        string route,
        string outcome,
        double elapsedMs,
        string reason,
        string identity,
        string repeated);

    [LoggerMessage(109, LogLevel.Debug, "{EventHeading} - {Outcome} - {ElapsedMs:F2} ms")]
    private static partial void Request(ILogger logger, string eventHeading, string outcome, double elapsedMs);

    [LoggerMessage(110, LogLevel.Error, "{EventHeading} - {Route} - {ErrorType}")]
    private static partial void Failure(ILogger logger, string eventHeading, string route, string errorType);

    [LoggerMessage(112, LogLevel.Error, "{EventHeading} - {Route} - {Outcome} - {ElapsedMs:F2} ms")]
    private static partial void ServerError(
        ILogger logger,
        string eventHeading,
        string route,
        string outcome,
        double elapsedMs);

    [LoggerMessage(111, LogLevel.Debug, "Identity detail (ownership only if authenticated above)\nStation ID: {StationId}\nPublisher fingerprint: {PublisherFingerprint} - Endpoint ID: {EndpointId}")]
    private static partial void Identity(ILogger logger, Guid stationId, string publisherFingerprint, Guid endpointId);
}
