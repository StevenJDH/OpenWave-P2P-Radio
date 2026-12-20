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
    private readonly ILogger _server = factory.CreateLogger($"{CategoryPrefix}Server");
    private readonly ILogger _station = factory.CreateLogger($"{CategoryPrefix}Station");
    private readonly ILogger _network = factory.CreateLogger($"{CategoryPrefix}Network");
    private readonly ILogger _limits = factory.CreateLogger($"{CategoryPrefix}Limits");
    private readonly ILogger _directory = factory.CreateLogger($"{CategoryPrefix}Directory");
    private readonly ILogger _refresh = factory.CreateLogger($"{CategoryPrefix}Refresh");
    private readonly ILogger _candidates = factory.CreateLogger($"{CategoryPrefix}Candidates");
    private readonly ILogger _audio = factory.CreateLogger($"{CategoryPrefix}Audio");
    private readonly ILogger _status = factory.CreateLogger($"{CategoryPrefix}Status");
    private readonly ILogger _upstream = factory.CreateLogger($"{CategoryPrefix}Upstream");

    internal void Startup(RelayStartupOptions options, int boundPort, Uri? directory)
    {
        Text(_server, "OpenWave Relay");
        Text(_server, $"Operating mode: {(options.AcceptUplink ? "Reverse uplink" : "Upstream connection")}");
        Field(_station, "Station ID", options.Invite.StationId.ToString("D"));
        Field(_station, "Fallback name", LogText.Quote(options.StationName));
        Text(_station, "Origin metadata: Awaiting signed descriptor");

        if (options.AcceptUplink)
        {
            Text(_network, "Awaiting signed Caster uplink", string.Empty);
        }
        else
        {
            Field(_network, "Upstream endpoint", Endpoint(options.Invite.Host, options.Invite.Port));
        }

        Field(_network, "Listening UDP port", boundPort.ToString(CultureInfo.InvariantCulture));
        Field(_network, "Advertised endpoint", Endpoint(options.Host, boundPort));
        Text(_network, "LAN advertisement: Enabled (requires verified audio)");
        Field(_limits, "Maximum downstream peers", options.MaxChildren.ToString(CultureInfo.InvariantCulture));
        Field(_limits, "Per-peer bandwidth",
            FormattableString.Invariant($"{options.PerPeerBytesPerSecond} bytes/s ({options.PerPeerBytesPerSecond / 1024d:0.##} KiB/s)"));
        DirectoryStartup(options, directory);
        Text(_audio, "Signed packet forwarding - No transcoding");
        Text(_audio, "No audio device required");
    }

    private void DirectoryStartup(RelayStartupOptions options, Uri? directory)
    {
        if (directory is null && !string.IsNullOrWhiteSpace(options.DirectoryUrl))
        {
            Warning(_directory, "Invalid directory URL", " - registration disabled");
        }

        Field(_directory, "Registration", directory is null ? "Disabled" : "Enabled");
        Field(_directory, "Upstream candidate discovery", directory is not null && !options.AcceptUplink ? "Enabled" : "Disabled");

        if (directory is null)
        {
            return;
        }

        // DirectoryClient uses absolute routes. Do not expose credentials, query strings or fragments.
        Field(_directory, "URL", LogText.Escape(directory.GetComponents(UriComponents.SchemeAndServer, UriFormat.UriEscaped)));
        Field(
            _directory,
            "Refresh interval",
            FormattableString.Invariant($"{RelayAdvertisementService.RegistrationInterval.TotalSeconds:0} seconds"));

        if (!options.AcceptUplink)
        {
            Field(_directory, "Candidate lookup intervals", FormattableString.Invariant(
                $"{DirectoryCandidateRefreshService.HealthyInterval.TotalSeconds:0} seconds healthy / {DirectoryCandidateRefreshService.SearchingInterval.TotalSeconds:0} seconds searching (jittered)"));
        }

        Text(_directory, "Registration pending verified audio", string.Empty);
    }

    internal void Ready(string invite)
    {
        // The relay invitation is deliberately shareable. The private publisher key is never printed.
        Field(_station, "Relay invite", LogText.Escape(invite));
        Text(_server, "Ready", $". Press {LogText.ShutdownShortcut} to shut down.");
    }

    internal void Shutdown() => Text(_server, "Shutting down", string.Empty);
    internal void Failure(Exception error)
    {
        Error(_server, LogText.Escape($"{error.GetType().Name}: {error.Message}"));

        if (_server.IsEnabled(LogLevel.Debug))
        {
            Detail(_server, LogText.Escape(error.ToString()));
        }
    }

    internal void Diagnostic(string message) => Detail(_network, LogText.Escape(message));
    internal void NetworkWarning(string message) => Warning(_network, LogText.Escape(message));
    internal void DirectoryWarning(string message) => Warning(_directory, LogText.Escape(message));
    internal void DirectoryWarning(string eventHeading, string detail)
        => Warning(_directory, eventHeading, LogText.Escape(detail));
    internal void CandidateWarning(string eventHeading, string detail)
        => Warning(_candidates, eventHeading, LogText.Escape(detail));
    internal void CandidateDiagnostic(string eventHeading, string detail)
        => Detail(_candidates, eventHeading, LogText.Escape(detail));
    internal void IdentityLoaded(string fingerprint) => Field(_directory, "Publisher fingerprint", fingerprint[..16]);

    internal void Publication(HttpStatusCode? code, StationAnnouncement announcement, string publisherFingerprint)
    {
        if (code == HttpStatusCode.Created)
        {
            Created(_directory, "Registration created", announcement.StationId, LogText.Quote(announcement.Descriptor?.Name ?? announcement.Name),
                publisherFingerprint[..16], Endpoint(announcement.Host, announcement.Port));
        }
        else if (code == HttpStatusCode.OK)
        {
            Refreshed(
                _refresh,
                "Registration refreshed",
                LogText.Quote(announcement.Descriptor?.Name ?? announcement.Name),
                Endpoint(announcement.Host, announcement.Port));
        }
    }

    internal void Withdrawal(HttpStatusCode? code)
    {
        if (code == HttpStatusCode.NoContent)
        {
            Text(_directory, "Registration withdrawn", " - HTTP 204");
        }
    }

    internal void InitialConnectionUnavailable()
        => Warning(_upstream, "No reachable upstream", " - automatic reconnection attempts remain active");

    internal void ParentChanged(string? previous, string? current, bool reverseUplink)
    {
        if (current is not null)
        {
            string operation = previous is null ? "Connected to" : "Parent changed to";

            if (reverseUplink)
            {
                operation = "Connected - authenticated reverse uplink from";
            }

            Connected(_upstream, operation, LogText.Escape(current));
        }
        else if (previous is not null)
        {
            Lost(
                _upstream,
                "Connection lost",
                LogText.Escape(previous),
                reverseUplink ? "Awaiting signed Caster uplink" : "Automatic reconnection attempts remain active");
        }
    }

    internal void VerifiedAudio(string name, bool recast, bool verifiedName, bool resumed)
        => AudioReceived(_station, resumed ? "Verified audio received" : "Station metadata or mode changed",
            LogText.Quote(name), recast ? "RECAST" : "LIVE", verifiedName ? "Verified origin name" : "Unverified fallback name");

    internal void AudioStale() => Warning(_station, "Verified audio unavailable", " - advertisement pauses");

    internal void Counters(PeerStatus status)
        => Status(_status, LogText.Escape(status.Parent ?? "searching"), status.Children, status.AudioPackets,
            status.RejectedPackets, status.Failovers, status.OutboundDroppedPackets, status.OutboundSendErrors);

    private static string Endpoint(string host, int port)
        => $"{LogText.Escape(host)}:{port.ToString(CultureInfo.InvariantCulture)}";

    private static void Text(ILogger logger, string message) => Text(logger, string.Empty, message);

    [LoggerMessage(200, LogLevel.Information, "{EventHeading}{Message}")]
    private static partial void Text(ILogger logger, string eventHeading, string message);

    [LoggerMessage(201, LogLevel.Information, "{Name}: {Value}")]
    private static partial void Field(ILogger logger, string name, string value);
    private static void Detail(ILogger logger, string message) => Detail(logger, string.Empty, message);

    [LoggerMessage(202, LogLevel.Debug, "{EventHeading}{Message}")]
    private static partial void Detail(ILogger logger, string eventHeading, string message);
    private static void Warning(ILogger logger, string message) => Warning(logger, string.Empty, message);

    [LoggerMessage(203, LogLevel.Warning, "{EventHeading}{Message}")]
    private static partial void Warning(ILogger logger, string eventHeading, string message);

    [LoggerMessage(204, LogLevel.Error, "{Message}")]
    private static partial void Error(ILogger logger, string message);

    [LoggerMessage(205, LogLevel.Information, "{EventHeading} - HTTP 201\nStation: {StationName} - Station ID: {StationId}\nPublisher: {Publisher} - Endpoint: {Endpoint}")]
    private static partial void Created(
        ILogger logger,
        string eventHeading,
        Guid stationId,
        string stationName,
        string publisher,
        string endpoint);

    [LoggerMessage(206, LogLevel.Information, "{EventHeading} - HTTP 200\n{StationName} - Endpoint: {Endpoint}")]
    private static partial void Refreshed(ILogger logger, string eventHeading, string stationName, string endpoint);

    [LoggerMessage(207, LogLevel.Information, "{EventHeading} {Parent}")]
    private static partial void Connected(ILogger logger, string eventHeading, string parent);

    [LoggerMessage(208, LogLevel.Warning, "{EventHeading}\nPrevious parent: {Parent} - {NextAction}")]
    private static partial void Lost(ILogger logger, string eventHeading, string parent, string nextAction);

    [LoggerMessage(209, LogLevel.Information, "{EventHeading}\nStation: {StationName} - {Mode} - Metadata: {Metadata}")]
    private static partial void AudioReceived(
        ILogger logger,
        string eventHeading,
        string stationName,
        string mode,
        string metadata);

    [LoggerMessage(210, LogLevel.Information, "Parent={Parent}, children={Children}, frames={Frames}, rejected={Rejected}, failovers={Failovers}, outboundDropped={OutboundDropped}, outboundErrors={OutboundErrors}")]
    private static partial void Status(ILogger logger, string parent, int children, long frames, long rejected,
        long failovers, long outboundDropped, long outboundErrors);
}
