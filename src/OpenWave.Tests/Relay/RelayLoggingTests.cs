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
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using OpenWave.Logging;
using OpenWave.Network.Directory;
using OpenWave.Network.Nodes;
using OpenWave.Protocol.Identity;
using OpenWave.Relay.Configuration;
using OpenWave.Relay.Infrastructure.Logging;
using OpenWave.Tests.Discovery;
using OpenWave.Tests.Network;
using Xunit;

namespace OpenWave.Tests.Relay;

public sealed class RelayLoggingTests
{
    [Theory]
    [InlineData(false, true)]
    [InlineData(true, true)]
    [InlineData(false, false)]
    public void StartupReportsEffectiveOptionsAndRedactsDirectoryCredentials(bool reverse, bool directoryEnabled)
    {
        using var identity = StationIdentity.Create();
        using var provider = new CaptureProvider();
        using var factory = LoggerFactory.Create(builder => builder.AddProvider(provider));
        var log = new RelayLog(factory);
        var options = new RelayStartupOptions
        {
            Invite = identity.CreateInvite("127.0.0.1", 43120),
            Port = 0,
            MaxChildren = 7,
            PerPeerBytesPerSecond = 8192,
            Host = "relay.example.com",
            StationName = "Example",
            AcceptUplink = reverse,
            DirectoryUrl = directoryEnabled ? "https://user:secret@directory.example/?token=hidden" : null
        };

        log.Startup(options, 43125, directoryEnabled ? new Uri(options.DirectoryUrl!) : null);
        Assert.Contains("INFO [Network] Listening UDP port: 43125", provider.Output, StringComparison.Ordinal);
        Assert.Contains("Maximum downstream peers: 7", provider.Output, StringComparison.Ordinal);
        Assert.Contains("8192 bytes/s (8 KiB/s)", provider.Output, StringComparison.Ordinal);
        Assert.Contains(
            reverse ? "Awaiting signed Caster uplink" : "Upstream endpoint: 127.0.0.1:43120",
            provider.Output,
            StringComparison.Ordinal);
        Assert.Contains(
            "Upstream candidate discovery: " + (directoryEnabled && !reverse ? "Enabled" : "Disabled"),
            provider.Output,
            StringComparison.Ordinal);
        Assert.DoesNotContain("secret", provider.Output, StringComparison.Ordinal);
        Assert.DoesNotContain("hidden", provider.Output, StringComparison.Ordinal);
        log.Ready("openwave://join/example");
        Assert.Contains($"Ready. Press {LogText.ShutdownShortcut} to shut down.", provider.Output, StringComparison.Ordinal);
    }

    [Fact]
    public void PeriodicCountersRemainOneLineAndAcknowledgementsUseActualStatus()
    {
        using var identity = StationIdentity.Create();
        using var provider = new CaptureProvider();
        using var factory = LoggerFactory.Create(builder => builder.AddProvider(provider));
        var log = new RelayLog(factory);

        log.Counters(new PeerStatus(true, "127.0.0.1:43120", 0, 1, 248, 0, 0));
        Assert.Contains(
            "INFO [Status] Parent=127.0.0.1:43120, children=0, frames=248, rejected=0, failovers=0, outboundDropped=0, outboundErrors=0",
            provider.Output,
            StringComparison.Ordinal);
        Assert.Single(provider.Output.Split(Environment.NewLine, StringSplitOptions.RemoveEmptyEntries));

        var listing = DirectoryRegistrationSecurityTests.Listing(identity);

        log.Publication(HttpStatusCode.Created, listing, identity.Fingerprint);
        log.Publication(HttpStatusCode.OK, listing, identity.Fingerprint);
        log.Withdrawal(null);
        Assert.DoesNotContain("withdrawn", provider.Output, StringComparison.OrdinalIgnoreCase);
        log.Withdrawal(HttpStatusCode.NoContent);
        Assert.Contains("Registration created - HTTP 201", provider.Output, StringComparison.Ordinal);
        Assert.Contains("Registration refreshed - HTTP 200", provider.Output, StringComparison.Ordinal);
        Assert.Contains("Registration withdrawn - HTTP 204", provider.Output, StringComparison.Ordinal);
    }

    [Fact]
    public void StandaloneLoggerFactoryHonorsCategoryFilters()
    {
        using var configuration = new ConfigurationManager();

        configuration.AddOpenWaveLoggingDefaults();
        configuration["Logging:LogLevel:OpenWave.Relay.Status"] = "Warning";
        configuration["Logging:LogLevel:OpenWave.Relay.Network"] = "Debug";

        using var factory = ConsoleLoggingExtensions.CreateConsoleLoggerFactory(RelayLoggingProfile.Profile, configuration);

        Assert.False(factory.CreateLogger("OpenWave.Relay.Status").IsEnabled(LogLevel.Information));
        Assert.True(factory.CreateLogger("OpenWave.Relay.Status").IsEnabled(LogLevel.Warning));
        Assert.True(factory.CreateLogger("OpenWave.Relay.Network").IsEnabled(LogLevel.Debug));
        Assert.True(factory.CreateLogger("OpenWave.Relay.Server").IsEnabled(LogLevel.Information));
    }

    [Theory]
    [InlineData(false, "Automatic reconnection attempts remain active")]
    [InlineData(true, "Awaiting signed Caster uplink")]
    public void StatusMonitorReportsTransitionsWithoutRepeatingStableState(bool reverse, string nextAction)
    {
        using var identity = StationIdentity.Create();
        using var provider = new CaptureProvider();
        using var factory = LoggerFactory.Create(builder => builder.AddProvider(provider));
        var monitor = new RelayStatusMonitor(new RelayLog(factory), reverse);
        var listing = DirectoryRegistrationSecurityTests.Listing(identity);
        var waiting = new PeerStatus(false, null, 0, 0, 0, 0, 0);
        var connected = new PeerStatus(true, "127.0.0.1:43120", 0, 1, 10, 0, 0);

        monitor.Observe(waiting, false, listing);
        Assert.Empty(provider.Output);
        monitor.Observe(connected, true, listing);

        string connectionMessage = reverse
            ? "Connected - authenticated reverse uplink from 127.0.0.1:43120"
            : "Connected to 127.0.0.1:43120";

        Assert.Contains("INFO [Upstream] " + connectionMessage + Environment.NewLine,
            provider.Output, StringComparison.Ordinal);
        Assert.Contains("INFO [Station] Verified audio received", provider.Output, StringComparison.Ordinal);

        string initial = provider.Output;

        monitor.Observe(connected, true, listing);
        Assert.Equal(initial, provider.Output);
        monitor.Observe(connected, true, listing with { IsRecast = true });
        Assert.Contains("Station metadata or mode changed", provider.Output, StringComparison.Ordinal);
        Assert.Contains(" - RECAST - ", provider.Output, StringComparison.Ordinal);
        monitor.Observe(waiting, false, listing);
        Assert.Contains("WARN [Upstream] Connection lost", provider.Output, StringComparison.Ordinal);
        Assert.Contains(nextAction, provider.Output, StringComparison.Ordinal);
        Assert.Contains("Verified audio unavailable", provider.Output, StringComparison.Ordinal);

        string lost = provider.Output;

        monitor.Observe(waiting, false, listing);
        Assert.Equal(lost, provider.Output);
        monitor.Observe(connected, true, listing);
        Assert.Contains("INFO [Upstream] " + connectionMessage + Environment.NewLine,
            provider.Output[lost.Length..], StringComparison.Ordinal);
    }

    [Fact]
    public void NormalParentChangeReportsNewEndpointOnOneLine()
    {
        using var provider = new CaptureProvider();
        using var factory = LoggerFactory.Create(builder => builder.AddProvider(provider));

        new RelayLog(factory).ParentChanged("127.0.0.1:43120", "192.168.1.20:43122", false);
        Assert.Contains("INFO [Upstream] Parent changed to 192.168.1.20:43122" + Environment.NewLine,
            provider.Output, StringComparison.Ordinal);
        Assert.Single(provider.Output.Split(Environment.NewLine, StringSplitOptions.RemoveEmptyEntries));
    }

    [Fact]
    public async Task PublisherReportsAcknowledgedStatusesAndClearsSkippedOperations()
    {
        using var origin = StationIdentity.Create();
        using var relay = StationIdentity.Create();
        using var handler = new DirectoryTestHandler();
        using var http = new HttpClient(handler);
        using var publisher = new DirectoryPublisher(new DirectoryClient(http, new Uri("http://localhost")), relay);
        var ct = TestContext.Current.CancellationToken;
        var listing = DirectoryRegistrationSecurityTests.Listing(origin);

        Assert.True(await publisher.PublishAsync(listing, () => true, ct));
        Assert.Equal<HttpStatusCode?>(HttpStatusCode.Created, publisher.LastOperationStatusCode);
        Assert.True(await publisher.PublishAsync(listing, () => true, ct));
        Assert.Equal<HttpStatusCode?>(HttpStatusCode.OK, publisher.LastOperationStatusCode);
        handler.Directory = new OpenWave.Discovery.Stations.StationDirectory();
        Assert.True(await publisher.PublishAsync(listing, () => true, ct));
        Assert.Equal<HttpStatusCode?>(HttpStatusCode.Created, publisher.LastOperationStatusCode);
        Assert.False(await publisher.PublishAsync(listing, () => false, ct));
        Assert.Null(publisher.LastOperationStatusCode);
        await publisher.WithdrawAsync(ct);
        Assert.Equal<HttpStatusCode?>(HttpStatusCode.NoContent, publisher.LastOperationStatusCode);
        await publisher.WithdrawAsync(ct);
        Assert.Null(publisher.LastOperationStatusCode);
    }

    private sealed class CaptureProvider : ILoggerProvider
    {
        private readonly StringWriter _writer = new(CultureInfo.InvariantCulture);
        internal string Output => _writer.ToString();
        public ILogger CreateLogger(string categoryName) => new CaptureLogger(categoryName, _writer);
        public void Dispose() => _writer.Dispose();
    }

    private sealed class CaptureLogger(string category, TextWriter writer) : ILogger
    {
        private readonly OpenWaveConsoleFormatter _formatter = new(RelayLoggingProfile.Profile, useColors: false);
        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;
        public bool IsEnabled(LogLevel logLevel) => logLevel != LogLevel.None;
        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception,
            Func<TState, Exception?, string> formatter)
        {
            var entry = new LogEntry<TState>(logLevel, category, eventId, state, exception, formatter);

            _formatter.Write(in entry, null, writer);
        }
    }
}
