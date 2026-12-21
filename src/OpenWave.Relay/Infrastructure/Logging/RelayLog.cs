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
using System.Net;
using Microsoft.Extensions.Logging;
using OpenWave.Logging;
using OpenWave.Network.Directory;
using OpenWave.Network.Discovery;
using OpenWave.Network.Nodes;
using OpenWave.Relay.Configuration;

namespace OpenWave.Relay.Infrastructure.Logging;

/// <summary>
/// Headless Relay presentation, separate from the network and directory protocols.
/// </summary>
internal sealed partial class RelayLog(ILoggerFactory factory)
{
    internal const string CategoryPrefix = "OpenWave.Relay.";

    private static readonly CategoryLogEvents Events = new()
    {
        Information = Text,
        Debug = Detail,
        Warning = Warning,
        ErrorMessage = Error
    };

    private readonly CategoryLogger _server = Category(factory, "Server");
    private readonly CategoryLogger _station = Category(factory, "Station");
    private readonly CategoryLogger _network = Category(factory, "Network");
    private readonly CategoryLogger _limits = Category(factory, "Limits");
    private readonly CategoryLogger _directory = Category(factory, "Directory");
    private readonly CategoryLogger _refresh = Category(factory, "Refresh");
    private readonly CategoryLogger _candidates = Category(factory, "Candidates");
    private readonly CategoryLogger _audio = Category(factory, "Audio");
    private readonly StatusLog _status = new(factory.CreateLogger($"{CategoryPrefix}Status"));
    private readonly CategoryLogger _upstream = Category(factory, "Upstream");

    private static CategoryLogger Category(ILoggerFactory factory, string name) => new(factory.CreateLogger($"{CategoryPrefix}{name}"), Events);

    internal void Startup(RelayStartupOptions options, int boundPort, Uri? directory)
    {
        _server.Startup("OpenWave Relay");
        _server.Information($"Operating mode: {(options.AcceptUplink ? "Reverse uplink" : "Upstream connection")}");
        Field(_station.Logger, "Station ID", options.Invite.StationId.ToString("D"));
        Field(_station.Logger, "Fallback name", LogText.Quote(options.StationName));
        _station.Information("Origin metadata: Awaiting signed descriptor");

        if (options.AcceptUplink)
        {
            _network.Information("Awaiting signed Caster uplink", string.Empty);
        }
        else
        {
            Field(_network.Logger, "Upstream endpoint", Endpoint(options.Invite.Host, options.Invite.Port));
        }

        Field(_network.Logger, "Listening UDP port", boundPort.ToString(CultureInfo.InvariantCulture));
        Field(_network.Logger, "Advertised endpoint", Endpoint(options.Host, boundPort));
        _network.Information("LAN advertisement: Enabled (requires verified audio)");
        Field(_limits.Logger, "Maximum downstream peers", options.MaxChildren.ToString(CultureInfo.InvariantCulture));
        Field(_limits.Logger, "Per-peer bandwidth",
            string.Create(CultureInfo.InvariantCulture, $"{options.PerPeerBytesPerSecond} bytes/s ({options.PerPeerBytesPerSecond / 1024d:0.##} KiB/s)"));
        DirectoryStartup(options, directory);
        _audio.Information("Signed packet forwarding - No transcoding");
        _audio.Information("No audio device required");
    }

    private void DirectoryStartup(RelayStartupOptions options, Uri? directory)
    {
        if (directory is null && !string.IsNullOrWhiteSpace(options.DirectoryUrl))
        {
            _directory.Warning("Invalid directory URL", " - registration disabled");
        }

        Field(_directory.Logger, "Registration", directory is null ? "Disabled" : "Enabled");
        Field(_directory.Logger, "Upstream candidate discovery", directory is not null && !options.AcceptUplink ? "Enabled" : "Disabled");

        if (directory is null)
        {
            return;
        }

        // DirectoryClient uses absolute routes. Do not expose credentials, query strings or fragments.
        Field(_directory.Logger, "URL", LogText.Escape(directory.GetComponents(UriComponents.SchemeAndServer, UriFormat.UriEscaped)));
        Field(_directory.Logger, "Refresh interval",
            string.Create(CultureInfo.InvariantCulture, $"{RelayAdvertisementService.RegistrationInterval.TotalSeconds:0} seconds"));

        if (!options.AcceptUplink)
        {
            Field(_directory.Logger, "Candidate lookup intervals", string.Create(CultureInfo.InvariantCulture,
                $"{DirectoryCandidateRefreshService.HealthyInterval.TotalSeconds:0} seconds healthy / {DirectoryCandidateRefreshService.SearchingInterval.TotalSeconds:0} seconds searching (jittered)"));
        }

        _directory.Information("Registration pending verified audio", string.Empty);
    }

    internal void Ready(string invite)
    {
        // The relay invitation is deliberately shareable. The private publisher key is never printed.
        StationInvite(_station.Logger, LogText.Escape(invite));
        _server.Ready();
    }

    internal void Shutdown() => _server.Shutdown();

    internal void Failure(Exception error) => _server.Failure(error);

    internal void Diagnostic(string message) => _network.Debug(message);

    internal void NetworkWarning(string message) => _network.Warning(message);

    internal void DirectoryWarning(string message) => _directory.Warning(message);

    internal void DirectoryWarning(string eventHeading, string detail) => _directory.Warning(eventHeading, detail);

    internal void CandidateWarning(string eventHeading, string detail) => _candidates.Warning(eventHeading, detail);

    internal void CandidateDiagnostic(string eventHeading, string detail) => _candidates.Debug(eventHeading, detail);

    internal void IdentityLoaded(string fingerprint) => Field(_directory.Logger, "Publisher fingerprint", fingerprint[..16]);

    internal void Publication(HttpStatusCode? code, StationAnnouncement announcement, string publisherFingerprint)
    {
        if (code == HttpStatusCode.Created)
        {
            Created(_directory.Logger, "Registration created", announcement.StationId, LogText.Quote(announcement.Descriptor?.Name ?? announcement.Name),
                publisherFingerprint[..16], Endpoint(announcement.Host, announcement.Port));
        }
        else if (code == HttpStatusCode.OK)
        {
            Refreshed(_refresh.Logger, "Registration refreshed", LogText.Quote(announcement.Descriptor?.Name ?? announcement.Name),
                Endpoint(announcement.Host, announcement.Port));
        }
    }

    internal void Withdrawal(HttpStatusCode? code)
    {
        if (code == HttpStatusCode.NoContent)
        {
            Withdrawn(_directory.Logger, "Registration withdrawn");
        }
    }

    internal void InitialConnectionUnavailable() => _upstream.Warning("No reachable upstream", " - automatic reconnection attempts remain active");

    internal void ParentChanged(string? previous, string? current, bool reverseUplink)
    {
        if (current is not null)
        {
            string operation = previous is null ? "Connected to" : "Parent changed to";

            if (reverseUplink)
            {
                operation = "Connected - authenticated reverse uplink from";
            }

            Connected(_upstream.Logger, operation, LogText.Escape(current));
        }
        else if (previous is not null)
        {
            Lost(_upstream.Logger, "Connection lost", LogText.Escape(previous),
                reverseUplink ? "Awaiting signed Caster uplink" : "Automatic reconnection attempts remain active");
        }
    }

    internal void VerifiedAudio(string name, bool recast, bool verifiedName, bool resumed)
        => AudioReceived(_station.Logger, resumed ? "Verified audio received" : "Station metadata or mode changed",
            LogText.Quote(name), recast ? "RECAST" : "LIVE", verifiedName ? "Verified origin name" : "Unverified fallback name");

    internal void AudioStale() => _station.Warning("Verified audio unavailable", " - advertisement pauses");

    internal void Counters(PeerStatus status) => _status.Counters(status);

    private static string Endpoint(string host, int port) => $"{LogText.Escape(host)}:{port.ToString(CultureInfo.InvariantCulture)}";

    [LoggerMessage(LogEventIds.Information, LogLevel.Information, "{EventHeading}{Message}")]
    private static partial void Text(ILogger logger, string eventHeading, string message);

    [LoggerMessage(LogEventIds.Field, LogLevel.Information, "{Name}: {Value}")]
    private static partial void Field(ILogger logger, string name, string value);

    [LoggerMessage(LogEventIds.Debug, LogLevel.Debug, "{EventHeading}{Message}")]
    private static partial void Detail(ILogger logger, string eventHeading, string message);

    [LoggerMessage(LogEventIds.Warning, LogLevel.Warning, "{EventHeading}{Message}")]
    private static partial void Warning(ILogger logger, string eventHeading, string message);

    [LoggerMessage(LogEventIds.Error, LogLevel.Error, "{Message}")]
    private static partial void Error(ILogger logger, string message);

    [LoggerMessage(LogEventIds.StationInvite, LogLevel.Information, "Relay invite: {Invite}")]
    private static partial void StationInvite(ILogger logger, string invite);

    [LoggerMessage(LogEventIds.RegistrationCreated, LogLevel.Information, "{EventHeading} - HTTP 201\nStation: {StationName} - Station ID: {StationId}\nPublisher: {Publisher} - Endpoint: {Endpoint}")]
    private static partial void Created(ILogger logger, string eventHeading, Guid stationId, string stationName, string publisher, string endpoint);

    [LoggerMessage(LogEventIds.RegistrationRefreshed, LogLevel.Information, "{EventHeading} - HTTP 200\n{StationName} - Endpoint: {Endpoint}")]
    private static partial void Refreshed(ILogger logger, string eventHeading, string stationName, string endpoint);

    [LoggerMessage(LogEventIds.RegistrationWithdrawn, LogLevel.Information, "{EventHeading} - HTTP 204")]
    private static partial void Withdrawn(ILogger logger, string eventHeading);

    [LoggerMessage(LogEventIds.UpstreamConnected, LogLevel.Information, "{EventHeading} {Parent}")]
    private static partial void Connected(ILogger logger, string eventHeading, string parent);

    [LoggerMessage(LogEventIds.UpstreamLost, LogLevel.Warning, "{EventHeading}\nPrevious parent: {Parent} - {NextAction}")]
    private static partial void Lost(ILogger logger, string eventHeading, string parent, string nextAction);

    [LoggerMessage(LogEventIds.AudioReceived, LogLevel.Information, "{EventHeading}\nStation: {StationName} - {Mode} - Metadata: {Metadata}")]
    private static partial void AudioReceived(ILogger logger, string eventHeading, string stationName, string mode, string metadata);

    private sealed partial class StatusLog(ILogger logger)
    {
        internal void Counters(PeerStatus status)
        {
            if (!logger.IsEnabled(LogLevel.Information))
            {
                return;
            }

            Status(LogText.Escape(status.Parent ?? "searching"), status.Children, status.AudioPackets,
                status.RejectedPackets, status.Failovers, status.OutboundDroppedPackets, status.OutboundSendErrors);
        }

        [LoggerMessage(LogEventIds.Status, LogLevel.Information, "Parent={Parent}, children={Children}, frames={Frames}, rejected={Rejected}, failovers={Failovers}, outboundDropped={OutboundDropped}, outboundErrors={OutboundErrors}")]
        private partial void Status(string parent, int children, long frames, long rejected,
            long failovers, long outboundDropped, long outboundErrors);
    }
}
