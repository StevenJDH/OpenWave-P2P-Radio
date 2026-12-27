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

using System.Collections;
using System.Globalization;
using Microsoft.Extensions.Logging;
using OpenWave.Discovery.Stations;
using OpenWave.Logging;
using LogField = System.Collections.Generic.KeyValuePair<string, object?>;

namespace OpenWave.Discovery.Infrastructure.Logging;

internal sealed partial class DiscoveryLog
{
    private static class FieldKeys
    {
        internal const string EventHeading = "EventHeading";
        internal const string Outcome = "Outcome";
        internal const string ElapsedMs = "ElapsedMs";
        internal const string Reason = "Reason";
        internal const string OriginalFormat = "{OriginalFormat}";

        internal const string StationRole = "Role";
        internal const string StationName = "StationName";
        internal const string BroadcastMode = "Mode";
        internal const string MetadataStatus = "Metadata";
        internal const string StationId = "StationId";
        internal const string PublisherFingerprint = "Publisher";
        internal const string LeaseId = "Lease";
        internal const string AdvertisedEndpoint = "Endpoint";
        internal const string LeaseChanges = "Changes";

        internal const string Scope = "Scope";
        internal const string QueryLimit = "Limit";
        internal const string Continuation = "Continuation";
        internal const string Count = "Count";
        internal const string More = "More";

        internal const string Route = "Route";
        internal const string RejectionIdentity = "Identity";
        internal const string Repeated = "Repeated";
    }

    // Keep large events strongly typed until a provider requests individual fields.
    private static void Write<TEvent>(ILogger logger, LogLevel level, TEvent entry) where TEvent : struct, ILogEvent
        => logger.Log(level, entry.Id, entry, null, static (state, _) => state.ToString()!);

    private interface ILogEvent : IReadOnlyList<LogField>
    {
        EventId Id { get; }

        IEnumerator<LogField> IEnumerable<LogField>.GetEnumerator()
        {
            for (var index = 0; index < Count; index++)
            {
                yield return this[index];
            }
        }

        IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
    }

    private readonly struct LeaseEvent(DirectoryLeaseSnapshot lease, DirectoryRegistrationResult operation, string outcome, double elapsedMs, string changes) : ILogEvent
    {
        private const string Template = "{EventHeading} - {Role} - {Outcome} - {ElapsedMs:F2} ms\nStation: {StationName} - {Mode} - Metadata: {Metadata}\nStation ID: {StationId}\nPublisher: {Publisher} - Lease: {Lease}\nAdvertised endpoint: {Endpoint}{Changes}";
        private readonly string _role = Role(lease.Identity);
        private readonly string _stationName = Name(lease);
        private readonly string _mode = Mode(lease);
        private readonly string _metadata = Metadata(lease);
        private readonly Guid _stationId = lease.Identity.StationId;
        private readonly string _publisher = Publisher(lease.Identity);
        private readonly string _lease = Lease(lease.Identity);
        private readonly string _endpoint = Endpoint(lease);

        private readonly (int Id, string Heading) _operation = operation switch
        {
            DirectoryRegistrationResult.Created => (LogEventIds.RegistrationCreated, "Created"),
            DirectoryRegistrationResult.Refreshed => (LogEventIds.RegistrationRefreshed, "Refreshed (changed)"),
            DirectoryRegistrationResult.Withdrawn => (LogEventIds.RegistrationWithdrawn, "Withdrawn"),
            _ => throw new ArgumentOutOfRangeException(nameof(operation))
        };

        public EventId Id => new(_operation.Id, nameof(LeaseEvent));
        public int Count => 13;

        public LogField this[int index] => index switch
        {
            0 => new(FieldKeys.EventHeading, _operation.Heading),
            1 => new(FieldKeys.StationRole, _role),
            2 => new(FieldKeys.Outcome, outcome),
            3 => new(FieldKeys.ElapsedMs, elapsedMs),
            4 => new(FieldKeys.StationName, _stationName),
            5 => new(FieldKeys.BroadcastMode, _mode),
            6 => new(FieldKeys.MetadataStatus, _metadata),
            7 => new(FieldKeys.StationId, _stationId),
            8 => new(FieldKeys.PublisherFingerprint, _publisher),
            9 => new(FieldKeys.LeaseId, _lease),
            10 => new(FieldKeys.AdvertisedEndpoint, _endpoint),
            11 => new(FieldKeys.LeaseChanges, changes),
            12 => new(FieldKeys.OriginalFormat, Template),
            _ => throw new ArgumentOutOfRangeException(nameof(index))
        };

        public override string ToString()
            => string.Create(CultureInfo.InvariantCulture, $"{_operation.Heading} - {_role} - {outcome} - {elapsedMs:F2} ms\nStation: {_stationName} - {_mode} - Metadata: {_metadata}\nStation ID: {_stationId}\nPublisher: {_publisher} - Lease: {_lease}\nAdvertised endpoint: {_endpoint}{changes}");
    }

    private readonly struct Refreshed(DirectoryLeaseSnapshot lease, string outcome, double elapsedMs) : ILogEvent
    {
        private const string EventHeading = "Refreshed";
        private const string Template = "{EventHeading} - {Role} - {Outcome} - {ElapsedMs:F2} ms\n{StationName} - Station ID: {StationId} - Lease: {Lease} - {Endpoint}";
        private readonly string _role = Role(lease.Identity);
        private readonly string _stationName = Name(lease);
        private readonly Guid _stationId = lease.Identity.StationId;
        private readonly string _lease = Lease(lease.Identity);
        private readonly string _endpoint = Endpoint(lease);

        public EventId Id => new(LogEventIds.RegistrationRefreshed, nameof(Refreshed));
        public int Count => 9;

        public LogField this[int index] => index switch
        {
            0 => new(FieldKeys.EventHeading, EventHeading),
            1 => new(FieldKeys.StationRole, _role),
            2 => new(FieldKeys.Outcome, outcome),
            3 => new(FieldKeys.ElapsedMs, elapsedMs),
            4 => new(FieldKeys.StationName, _stationName),
            5 => new(FieldKeys.StationId, _stationId),
            6 => new(FieldKeys.LeaseId, _lease),
            7 => new(FieldKeys.AdvertisedEndpoint, _endpoint),
            8 => new(FieldKeys.OriginalFormat, Template),
            _ => throw new ArgumentOutOfRangeException(nameof(index))
        };

        public override string ToString()
            => string.Create(CultureInfo.InvariantCulture, $"{EventHeading} - {_role} - {outcome} - {elapsedMs:F2} ms\n{_stationName} - Station ID: {_stationId} - Lease: {_lease} - {_endpoint}");
    }

    private readonly struct Expired(DirectoryLeaseSnapshot lease, string reason) : ILogEvent
    {
        private const string EventHeading = "Expired";
        private const string Template = "{EventHeading} - {Role}\nStation: {StationName} - {Mode} - Metadata: {Metadata}\nStation ID: {StationId}\nPublisher: {Publisher} - Lease: {Lease}\nAdvertised endpoint: {Endpoint}\nReason: {Reason}";
        private readonly string _role = Role(lease.Identity);
        private readonly string _stationName = Name(lease);
        private readonly string _mode = Mode(lease);
        private readonly string _metadata = Metadata(lease);
        private readonly Guid _stationId = lease.Identity.StationId;
        private readonly string _publisher = Publisher(lease.Identity);
        private readonly string _lease = Lease(lease.Identity);
        private readonly string _endpoint = Endpoint(lease);

        public EventId Id => new(LogEventIds.RegistrationExpired, nameof(Expired));
        public int Count => 11;

        public LogField this[int index] => index switch
        {
            0 => new(FieldKeys.EventHeading, EventHeading),
            1 => new(FieldKeys.StationRole, _role),
            2 => new(FieldKeys.StationName, _stationName),
            3 => new(FieldKeys.BroadcastMode, _mode),
            4 => new(FieldKeys.MetadataStatus, _metadata),
            5 => new(FieldKeys.StationId, _stationId),
            6 => new(FieldKeys.PublisherFingerprint, _publisher),
            7 => new(FieldKeys.LeaseId, _lease),
            8 => new(FieldKeys.AdvertisedEndpoint, _endpoint),
            9 => new(FieldKeys.Reason, reason),
            10 => new(FieldKeys.OriginalFormat, Template),
            _ => throw new ArgumentOutOfRangeException(nameof(index))
        };

        public override string ToString()
            => string.Create(CultureInfo.InvariantCulture, $"{EventHeading} - {_role}\nStation: {_stationName} - {_mode} - Metadata: {_metadata}\nStation ID: {_stationId}\nPublisher: {_publisher} - Lease: {_lease}\nAdvertised endpoint: {_endpoint}\nReason: {reason}");
    }

    private readonly struct Queried(string outcome, double elapsedMs, string scope, int limit, bool continuation, int count, bool more) : ILogEvent
    {
        private const string EventHeading = "Directory queried";
        private const string Template = "{EventHeading} - {Outcome} - {ElapsedMs:F2} ms\nScope: {Scope} - Limit: {Limit} - Continuation: {Continuation}\nListings returned: {Count} - More results: {More}";

        public EventId Id => new(LogEventIds.DirectoryQueried, nameof(Queried));
        public int Count => 9;

        public LogField this[int index] => index switch
        {
            0 => new(FieldKeys.EventHeading, EventHeading),
            1 => new(FieldKeys.Outcome, outcome),
            2 => new(FieldKeys.ElapsedMs, elapsedMs),
            3 => new(FieldKeys.Scope, scope),
            4 => new(FieldKeys.QueryLimit, limit),
            5 => new(FieldKeys.Continuation, continuation),
            6 => new(FieldKeys.Count, count),
            7 => new(FieldKeys.More, more),
            8 => new(FieldKeys.OriginalFormat, Template),
            _ => throw new ArgumentOutOfRangeException(nameof(index))
        };

        public override string ToString()
            => string.Create(CultureInfo.InvariantCulture, $"{EventHeading} - {outcome} - {elapsedMs:F2} ms\nScope: {scope} - Limit: {limit} - Continuation: {continuation}\nListings returned: {count} - More results: {more}");
    }

    private readonly struct Rejected(string route, string outcome, double elapsedMs, string reason, string identity, string repeated) : ILogEvent
    {
        private const string EventHeading = "Rejected";
        private const string Template = "{EventHeading} - {Route} - {Outcome} - {ElapsedMs:F2} ms\nReason: {Reason}{Identity}{Repeated}";

        public EventId Id => new(LogEventIds.RequestRejected, nameof(Rejected));
        public int Count => 8;

        public LogField this[int index] => index switch
        {
            0 => new(FieldKeys.EventHeading, EventHeading),
            1 => new(FieldKeys.Route, route),
            2 => new(FieldKeys.Outcome, outcome),
            3 => new(FieldKeys.ElapsedMs, elapsedMs),
            4 => new(FieldKeys.Reason, reason),
            5 => new(FieldKeys.RejectionIdentity, identity),
            6 => new(FieldKeys.Repeated, repeated),
            7 => new(FieldKeys.OriginalFormat, Template),
            _ => throw new ArgumentOutOfRangeException(nameof(index))
        };

        public override string ToString()
            => string.Create(CultureInfo.InvariantCulture, $"{EventHeading} - {route} - {outcome} - {elapsedMs:F2} ms\nReason: {reason}{identity}{repeated}");
    }
}
