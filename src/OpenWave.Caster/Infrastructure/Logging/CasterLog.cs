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
using Microsoft.Extensions.Logging;
using OpenWave.Logging;
using OpenWave.Network.Directory;
using OpenWave.Network.Nodes;

namespace OpenWave.Caster.Infrastructure.Logging;

/// <summary>
/// Console presentation for the headless Caster that never logs private signing keys.
/// </summary>
internal sealed partial class CasterLog(ILoggerFactory factory)
{
    internal const string CategoryPrefix = "OpenWave.Caster.";

    private const string RegistrationMessage = "{EventHeading} {Endpoint}, with a refresh every {RefreshSeconds:0} seconds.";

    private readonly CategoryLogger _server = new(factory.CreateLogger($"{CategoryPrefix}Server"));
    private readonly CategoryLogger _station = new(factory.CreateLogger($"{CategoryPrefix}Station"));
    private readonly CategoryLogger _audio = new(factory.CreateLogger($"{CategoryPrefix}Audio"));
    private readonly CategoryLogger _network = new(factory.CreateLogger($"{CategoryPrefix}Network"));
    private readonly CategoryLogger _directory = new(factory.CreateLogger($"{CategoryPrefix}Directory"));
    private readonly StatusLog _status = new(factory.CreateLogger($"{CategoryPrefix}Status"));

    internal void Startup(string product, Version version) => Started(_server.Logger, LogText.Escape(product), version);

    internal void Ready() => _server.Ready();

    internal void Shutdown() => _server.Shutdown();

    internal void Track(string message) => _audio.Information(message);

    internal void AudioWarning(string message) => _audio.Warning(message);

    internal void NetworkWarning(string eventHeading, string detail) => _network.Warning(eventHeading, detail);

    internal void Diagnostic(string message) => _network.Debug(message);

    internal void Diagnostic(string eventHeading, string detail) => _network.Debug(eventHeading, detail);

    internal void DirectoryWarning(string message) => _directory.Warning(message);

    internal void DirectoryWarning(string eventHeading, string detail) => _directory.Warning(eventHeading, detail);

    internal void Failure(Exception error) => _server.Failure(error);

    internal void StationDetails(string name, Guid stationId) => Station(_station.Logger, LogText.Quote(name), stationId);

    internal void NetworkLimits(int port, int maxChildren, int peerBytesPerSecond) => Network(_network.Logger, port, maxChildren, peerBytesPerSecond);

    internal void Invite(Uri invite) => StationInvite(_station.Logger, LogText.Escape(invite.ToString()));

    internal void UpdatedInvite(Uri invite) => UpdatedStationInvite(_station.Logger, "Updated station invite", LogText.Escape(invite.ToString()));

    internal void PlaylistDetails(int count, bool shuffle, bool repeat) => Playlist(_audio.Logger, count, shuffle, repeat);

    internal void TrackStarted(int position, int total, string title, string? artist)
    {
        if (!_audio.IsEnabled(LogLevel.Information))
        {
            return;
        }

        string separator = artist is null ? string.Empty : " - ";
        string artistName = artist is null ? string.Empty : LogText.Quote(artist);

        Playing(_audio.Logger, "Track", position, total, LogText.Quote(title), separator, artistName);
    }

    internal void StandbyStarted(string reason) => Standby(_audio.Logger, "Standby", LogText.Escape(reason));

    internal void ObservedMapping(IPEndPoint mapping)
    {
        if (_network.IsEnabled(LogLevel.Debug))
        {
            StunMapping(_network.Logger, "Observed STUN mapping", mapping.ToString());
        }
    }

    internal void Publication(HttpStatusCode? code, string host, int port)
    {
        if (!_directory.IsEnabled(LogLevel.Information))
        {
            return;
        }

        const string heading = "Registered direct endpoint";
        string endpoint = $"{LogText.Escape(host)}:{port}";
        double seconds = RelayAdvertisementService.RegistrationInterval.TotalSeconds;

        if (code == HttpStatusCode.OK)
        {
            Refreshed(_directory.Logger, heading, endpoint, seconds);
        }
        else
        {
            Created(_directory.Logger, heading, endpoint, seconds);
        }
    }

    internal void Counters(PeerStatus status, bool uplinkEnabled, bool connected) => _status.Counters(status, uplinkEnabled, connected);

    [LoggerMessage(LogEventIds.Startup, LogLevel.Information, "{Product} {Version} - RECAST")]
    private static partial void Started(ILogger logger, string product, Version version);

    [LoggerMessage(LogEventIds.Station, LogLevel.Information, "Station: {StationName} ({StationId:D})")]
    private static partial void Station(ILogger logger, string stationName, Guid stationId);

    [LoggerMessage(LogEventIds.Network, LogLevel.Information, "Listening UDP port: {Port}, downstream limit: {MaxChildren}, and per-peer limit: {PeerBytesPerSecond} bytes/s")]
    private static partial void Network(ILogger logger, int port, int maxChildren, int peerBytesPerSecond);

    [LoggerMessage(LogEventIds.StationInvite, LogLevel.Information, "Station invite: {Invite}")]
    private static partial void StationInvite(ILogger logger, string invite);

    [LoggerMessage(LogEventIds.UpdatedStationInvite, LogLevel.Information, "{EventHeading}: {Invite}")]
    private static partial void UpdatedStationInvite(ILogger logger, string eventHeading, string invite);

    [LoggerMessage(LogEventIds.Playlist, LogLevel.Information, "Playlist: {Count} track(s), with shuffle: {Shuffle}. Repeat: {Repeat}")]
    private static partial void Playlist(ILogger logger, int count, bool shuffle, bool repeat);

    [LoggerMessage(LogEventIds.Track, LogLevel.Information, "{EventHeading} {Position}/{Total}: {Title}{Separator}{Artist}")]
    private static partial void Playing(ILogger logger, string eventHeading, int position, int total, string title, string separator, string artist);

    [LoggerMessage(LogEventIds.Standby, LogLevel.Information, "{EventHeading} — {Reason}")]
    private static partial void Standby(ILogger logger, string eventHeading, string reason);

    [LoggerMessage(LogEventIds.StunMapping, LogLevel.Debug, "{EventHeading}: {Mapping}, but direct reachability is not verified.")]
    private static partial void StunMapping(ILogger logger, string eventHeading, string mapping);

    [LoggerMessage(LogEventIds.RegistrationCreated, LogLevel.Information, RegistrationMessage)]
    private static partial void Created(ILogger logger, string eventHeading, string endpoint, double refreshSeconds);

    [LoggerMessage(LogEventIds.RegistrationRefreshed, LogLevel.Information, RegistrationMessage)]
    private static partial void Refreshed(ILogger logger, string eventHeading, string endpoint, double refreshSeconds);

    private sealed partial class StatusLog(ILogger logger)
    {
        internal void Counters(PeerStatus status, bool uplinkEnabled, bool connected)
        {
            if (!logger.IsEnabled(LogLevel.Information))
            {
                return;
            }

            string uplink = "disabled";

            if (uplinkEnabled)
            {
                uplink = connected ? "connected" : "connecting/retrying";
            }

            Status(status.Children, status.AvailableDownstreamSlots, status.AggregateDroppedPackets,
                status.OriginatedPackets, status.OutboundDroppedPackets, status.OutboundSendErrors, uplink);
        }

        [LoggerMessage(LogEventIds.Status, LogLevel.Information, "Downstream peers: {Children}, available slots: {AvailableSlots}, aggregate drops: {AggregateDrops}, originated frames: {OriginatedFrames}, outbound dropped: {OutboundDropped}, send errors: {OutboundErrors}, and reverse uplink: {ReverseUplink}")]
        private partial void Status(int children, int availableSlots, long aggregateDrops, long originatedFrames,
            long outboundDropped, long outboundErrors, string reverseUplink);
    }
}
