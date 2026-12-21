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
using OpenWave.Caster.Infrastructure.Logging;
using OpenWave.Discovery.Infrastructure;
using OpenWave.Discovery.Infrastructure.Logging;
using OpenWave.Discovery.Stations;
using OpenWave.Logging;
using OpenWave.Network.Discovery;
using OpenWave.Network.Nodes;
using OpenWave.Protocol.Identity;
using OpenWave.Relay.Configuration;
using OpenWave.Relay.Infrastructure.Logging;
using Xunit;

namespace OpenWave.Tests.Logging;

public sealed class CategoryLoggerTests
{
    [Fact]
    public void CasterKeepsHeadingsSeparateAndEscapesUntrustedDetails()
    {
        using var provider = new CaptureProvider();
        using var factory = LoggerFactory.Create(builder => builder.AddProvider(provider));
        var log = new CasterLog(factory);

        log.DirectoryWarning("Registration failed", ": first\nsecond\u001B");

        var entry = Assert.Single(provider.Entries);

        Assert.Equal("OpenWave.Caster.Directory", entry.Category);
        Assert.Equal(LogLevel.Warning, entry.Level);
        Assert.Equal(LogEventIds.Warning, entry.Event.Id);
        Assert.Equal("Warn", entry.Event.Name);
        Assert.Equal("Registration failed", entry.Fields["EventHeading"]);
        Assert.Equal(": first\\u000Asecond\\u001B", entry.Fields["Message"]);
    }

    [Fact]
    public void HeadlessApplicationsShareStartupAndReadyIds()
    {
        using var provider = new CaptureProvider();
        using var factory = LoggerFactory.Create(builder => builder.AddProvider(provider));
        var caster = new CasterLog(factory);
        var relay = new RelayLog(factory);
        var discovery = new DiscoveryLog(factory, new());
        var invite = new StationInvite(Guid.NewGuid(), "host.example", 43120, "key");

        caster.Startup("OpenWave Caster", new Version(1, 0));
        caster.Invite(invite.ToUri());
        caster.Ready();
        relay.Startup(new RelayStartupOptions { Invite = invite }, 43122, null);
        relay.Ready(invite.ToUri().ToString());
        discovery.Startup("Production", [], false);

        var servers = new[] { "OpenWave.Caster.Server", "OpenWave.Relay.Server", "OpenWave.Discovery.Server" };

        Assert.Equal(servers, provider.Entries.Where(entry => entry.Event.Id == LogEventIds.Startup).Select(entry => entry.Category));
        Assert.Equal(servers, provider.Entries.Where(entry => entry.Event.Id == LogEventIds.Ready).Select(entry => entry.Category));
        Assert.Equal(2, provider.Entries.Count(entry => entry.Event.Id == LogEventIds.StationInvite));
    }

    [Fact]
    public void HeadlessApplicationsShareShutdownIdAndKeepTheirServerCategories()
    {
        using var provider = new CaptureProvider();
        using var factory = LoggerFactory.Create(builder => builder.AddProvider(provider));

        new CasterLog(factory).Shutdown();
        new RelayLog(factory).Shutdown();
        new DiscoveryLog(factory, new()).Shutdown();

        Assert.Equal(3, provider.Entries.Count);
        Assert.Equal("OpenWave.Caster.Server", provider.Entries[0].Category);
        Assert.Equal("OpenWave.Relay.Server", provider.Entries[1].Category);
        Assert.Equal("OpenWave.Discovery.Server", provider.Entries[2].Category);
        Assert.All(provider.Entries, entry =>
        {
            Assert.Equal(LogEventIds.Shutdown, entry.Event.Id);
            Assert.Equal("Shutting down", entry.Fields["EventHeading"]);
        });
    }

    [Fact]
    public void PublishersAndDiscoveryAgreeOnRegistrationEventIds()
    {
        using var provider = new CaptureProvider();
        using var factory = LoggerFactory.Create(builder => builder.AddProvider(provider));
        var caster = new CasterLog(factory);
        var relay = new RelayLog(factory);
        var discovery = new DiscoveryLog(factory, new());
        var identity = new DirectoryLogIdentity(Guid.NewGuid(), "relay", new string('a', 64), Guid.NewGuid());
        var station = new StationAnnouncement(identity.StationId, "Station", "host.example", 43122, "key", true, "relay");
        var lease = new DirectoryLeaseSnapshot(identity, station);

        caster.Publication(HttpStatusCode.Created, station.Host, station.Port);
        relay.Publication(HttpStatusCode.Created, station, identity.PublisherFingerprint);
        discovery.Complete(new() { Current = lease, Result = DirectoryRegistrationResult.Created },
            "POST /stations", "HTTP 201", 201, 1);

        Assert.Equal(3, provider.Entries.Count);
        Assert.All(provider.Entries, entry => Assert.Equal(LogEventIds.RegistrationCreated, entry.Event.Id));
        provider.Entries.Clear();

        caster.Publication(HttpStatusCode.OK, station.Host, station.Port);
        relay.Publication(HttpStatusCode.OK, station, identity.PublisherFingerprint);

        foreach (var previous in new[] { lease, lease with { Announcement = station with { Name = "Previous" } } })
        {
            discovery.Complete(new() { Previous = previous, Current = lease, Result = DirectoryRegistrationResult.Refreshed },
                "POST /stations", "HTTP 200", 200, 1);
        }

        Assert.Equal(4, provider.Entries.Count);
        Assert.All(provider.Entries, entry => Assert.Equal(LogEventIds.RegistrationRefreshed, entry.Event.Id));
        provider.Entries.Clear();

        relay.Withdrawal(HttpStatusCode.NoContent);
        discovery.Complete(new() { Previous = lease, Result = DirectoryRegistrationResult.Withdrawn },
            "DELETE /stations", "HTTP 204", 204, 1);

        Assert.Equal(2, provider.Entries.Count);
        Assert.All(provider.Entries, entry => Assert.Equal(LogEventIds.RegistrationWithdrawn, entry.Event.Id));
    }

    [Fact]
    public void CasterKeepsTrackAndPlaylistFieldsSeparateAndEscapesMetadata()
    {
        using var provider = new CaptureProvider();
        using var factory = LoggerFactory.Create(builder => builder.AddProvider(provider));
        var caster = new CasterLog(factory);

        caster.PlaylistDetails(3, true, false);
        caster.TrackStarted(1, 3, "Title\n", "Artist\u001B");

        var playlist = provider.Entries[0];
        var track = provider.Entries[1];

        Assert.Equal(LogEventIds.Playlist, playlist.Event.Id);
        Assert.Equal(3, playlist.Fields["Count"]);
        Assert.True(Assert.IsType<bool>(playlist.Fields["Shuffle"]));
        Assert.False(Assert.IsType<bool>(playlist.Fields["Repeat"]));
        Assert.Equal(LogEventIds.Track, track.Event.Id);
        Assert.Equal("OpenWave.Caster.Audio", track.Category);
        Assert.Equal("Track", track.Fields["EventHeading"]);
        Assert.Equal(1, track.Fields["Position"]);
        Assert.Equal(3, track.Fields["Total"]);
        Assert.Equal("\"Title\\u000A\"", track.Fields["Title"]);
        Assert.Equal("\"Artist\\u001B\"", track.Fields["Artist"]);
    }

    [Theory]
    [InlineData(false, false, "disabled")]
    [InlineData(true, false, "connecting/retrying")]
    [InlineData(true, true, "connected")]
    public void CasterReportsTypedCountersAndUplinkState(bool enabled, bool connected, string expected)
    {
        using var provider = new CaptureProvider();
        using var factory = LoggerFactory.Create(builder => builder.AddProvider(provider));
        var status = new PeerStatus(false, null, 2, 0, 0, 0, 0)
        {
            AvailableDownstreamSlots = 3,
            AggregateDroppedPackets = 4,
            OriginatedPackets = 120,
            OutboundDroppedPackets = 5,
            OutboundSendErrors = 6
        };

        new CasterLog(factory).Counters(status, enabled, connected);

        var entry = Assert.Single(provider.Entries);

        Assert.Equal("OpenWave.Caster.Status", entry.Category);
        Assert.Equal(LogEventIds.Status, entry.Event.Id);
        Assert.Equal(2, entry.Fields["Children"]);
        Assert.Equal(3, entry.Fields["AvailableSlots"]);
        Assert.Equal(4L, entry.Fields["AggregateDrops"]);
        Assert.Equal(120L, entry.Fields["OriginatedFrames"]);
        Assert.Equal(5L, entry.Fields["OutboundDropped"]);
        Assert.Equal(6L, entry.Fields["OutboundErrors"]);
        Assert.Equal(expected, entry.Fields["ReverseUplink"]);
    }

    [Fact]
    public void DiscoveryQueryKeepsTypedPaginationFields()
    {
        using var provider = new CaptureProvider();
        using var factory = LoggerFactory.Create(builder => builder.AddProvider(provider));
        var log = new DiscoveryLog(factory, new());
        var details = new DirectoryOperationDetails
        {
            Page = new([], "next"),
            QueryLimit = 25,
            Continuation = true
        };

        log.Complete(details, "GET /stations", "HTTP 200", 200, 1.25);

        var entry = Assert.Single(provider.Entries);

        Assert.Equal("OpenWave.Discovery.Query", entry.Category);
        Assert.Equal(107, entry.Event.Id);
        Assert.Equal("Queried", entry.Event.Name);
        Assert.Equal("Directory queried", entry.Fields["EventHeading"]);
        Assert.Equal(1.25, entry.Fields["ElapsedMs"]);
        Assert.Equal(25, entry.Fields["Limit"]);
        Assert.Equal(0, entry.Fields["Count"]);
        Assert.True(Assert.IsType<bool>(entry.Fields["Continuation"]));
        Assert.True(Assert.IsType<bool>(entry.Fields["More"]));
    }

    [Fact]
    public void RelayStatusKeepsSeparateOutboundCounters()
    {
        using var provider = new CaptureProvider();
        using var factory = LoggerFactory.Create(builder => builder.AddProvider(provider));
        var log = new RelayLog(factory);
        var status = new PeerStatus(false, null, 2, 1, 150, 3, 1)
        {
            OutboundDroppedPackets = 4,
            OutboundSendErrors = 5
        };

        log.Counters(status);

        var entry = Assert.Single(provider.Entries);

        Assert.Equal("OpenWave.Relay.Status", entry.Category);
        Assert.Equal(210, entry.Event.Id);
        Assert.Equal("Status", entry.Event.Name);
        Assert.Equal("searching", entry.Fields["Parent"]);
        Assert.Equal(150L, entry.Fields["Frames"]);
        Assert.Equal(4L, entry.Fields["OutboundDropped"]);
        Assert.Equal(5L, entry.Fields["OutboundErrors"]);
    }

    [Fact]
    public void OnlyTheCategoryWithDebugEnabledLogsExceptionDetails()
    {
        using var provider = new CaptureProvider();
        using var factory = LoggerFactory.Create(builder => builder
            .AddProvider(provider)
            .AddFilter("OpenWave.Relay.Server", LogLevel.Debug));
        var error = new InvalidOperationException("first\nsecond");

        new CasterLog(factory).Failure(error);
        new RelayLog(factory).Failure(error);

        Assert.Equal(3, provider.Entries.Count);
        Assert.Equal("InvalidOperationException: first\\u000Asecond", provider.Entries[0].Fields["Message"]);
        Assert.Equal(LogEventIds.Error, provider.Entries[0].Event.Id);
        Assert.Equal(LogEventIds.Error, provider.Entries[1].Event.Id);
        Assert.Equal(LogLevel.Error, provider.Entries[1].Level);
        Assert.Equal(LogEventIds.Debug, provider.Entries[2].Event.Id);
        Assert.Equal(LogLevel.Debug, provider.Entries[2].Level);
        Assert.Equal("OpenWave.Relay.Server", provider.Entries[2].Category);
        Assert.Equal("System.InvalidOperationException: first\\u000Asecond", provider.Entries[2].Fields["Message"]);
    }

    private sealed record Entry(string Category, LogLevel Level, EventId Event, Dictionary<string, object?> Fields);

    private sealed class CaptureProvider : ILoggerProvider
    {
        internal List<Entry> Entries { get; } = [];

        public ILogger CreateLogger(string categoryName) => new CaptureLogger(categoryName, Entries);

        public void Dispose() { }
    }

    private sealed class CaptureLogger(string category, List<Entry> entries) : ILogger
    {
        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => logLevel != LogLevel.None;

        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception,
            Func<TState, Exception?, string> formatter)
        {
            var fields = Assert.IsAssignableFrom<IEnumerable<KeyValuePair<string, object?>>>(state);

            entries.Add(new Entry(category, logLevel, eventId, fields.ToDictionary()));
        }
    }
}
