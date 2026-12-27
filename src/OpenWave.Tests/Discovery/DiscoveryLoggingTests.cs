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
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.AspNetCore.Routing.Patterns;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using OpenWave.Discovery.Infrastructure;
using OpenWave.Discovery.Infrastructure.Logging;
using OpenWave.Discovery.Registration;
using OpenWave.Discovery.Stations;
using OpenWave.Network.Directory;
using OpenWave.Network.Discovery;
using OpenWave.Logging;
using OpenWave.Protocol.Identity;
using Xunit;
using static OpenWave.Tests.Discovery.DirectoryRegistrationSecurityTests;

namespace OpenWave.Tests.Discovery;

public sealed partial class DiscoveryLoggingTests
{
    [Fact]
    public void StartupReportsActualLimitsAndBoundAddresses()
    {
        using var provider = new CaptureProvider();
        using var factory = LoggerFactory.Create(builder => builder.SetMinimumLevel(LogLevel.Information).AddProvider(provider));
        var log = new DiscoveryLog(factory, new()
        {
            ClientPerMinute = 321,
            MaxEntries = 17,
            QueryClientPerMinute = 77
        });

        log.Startup("Production", ["http://localhost:5080"], true);

        string output = provider.Output;

        Assert.Contains("INFO [Server] Listening on http://localhost:5080", output, StringComparison.Ordinal);
        Assert.Contains("INFO [Limits] Client: 321 requests/min", output, StringComparison.Ordinal);
        Assert.Contains("Maximum registrations: 17", output, StringComparison.Ordinal);
        Assert.Contains("INFO [Limits] Query client: 77 requests/min", output, StringComparison.Ordinal);
        Assert.Contains("Trusted proxies: explicitly configured (one hop)", output, StringComparison.Ordinal);
        Assert.Contains("Registration lifetime: 42 seconds", output, StringComparison.Ordinal);
        Assert.Contains("Challenge lifetime: 15 seconds", output, StringComparison.Ordinal);
        Assert.Contains($"Ready. Press {LogText.ShutdownShortcut} to shut down.", output, StringComparison.Ordinal);
    }

    [Fact]
    public void RegistrationRefreshChangeAndWithdrawalUseStoredAuthenticatedSnapshots()
    {
        using var origin = StationIdentity.Create();
        using var relay = StationIdentity.Create();
        using var provider = new CaptureProvider();
        using var factory = LoggerFactory.Create(builder => builder.SetMinimumLevel(LogLevel.Information).AddProvider(provider));
        var log = new DiscoveryLog(factory, new());
        var directory = new StationDirectory();
        var owner = Owner(origin, relay);
        var now = DateTimeOffset.UtcNow;
        var listing = Listing(origin) with { Name = "Relay alias" };
        var challenge = Challenge(directory, owner, now);
        var registration = DirectoryRegistrationSignatures.Sign(listing, owner, relay, challenge);
        var created = Submit(directory, log, registration, now, out var reply);

        Assert.Equal(DirectoryRegistrationResult.Created, created.Result);
        Assert.True(created.Authenticated);
        Assert.Null(created.Previous);
        Assert.Equal(listing, created.Current!.Announcement);
        Assert.Contains("Created - RELAY - HTTP 201", provider.Output, StringComparison.Ordinal);
        Assert.Contains("    Station: \"Test station\" - LIVE - Metadata: Verified origin name", provider.Output, StringComparison.Ordinal);
        Assert.Contains("    Advertised name: \"Relay alias\"", provider.Output, StringComparison.Ordinal);
        Assert.Contains(origin.StationId.ToString("D"), provider.Output, StringComparison.Ordinal);
        Assert.Contains(relay.Fingerprint[..16], provider.Output, StringComparison.Ordinal);
        Assert.DoesNotContain(relay.PublicKey, provider.Output, StringComparison.Ordinal);
        Assert.DoesNotContain(challenge.Nonce, provider.Output, StringComparison.Ordinal);

        var fields = provider.Fields(LogEventIds.RegistrationCreated);

        Assert.Equal("Created", fields["EventHeading"]);
        Assert.Equal("RELAY", fields["Role"]);
        Assert.Equal("HTTP 201", fields["Outcome"]);
        Assert.Equal(1.25, Assert.IsType<double>(fields["ElapsedMs"]), 2);
        Assert.Equal(origin.StationId, Assert.IsType<Guid>(fields["StationId"]));
        Assert.Equal(relay.Fingerprint[..16], fields["Publisher"]);
        Assert.Equal(owner.EndpointId.ToString("N")[..8], fields["Lease"]);
        Assert.Equal("\"Test station\"", fields["StationName"]);
        Assert.Equal("Verified origin name", fields["Metadata"]);
        Assert.Equal("LIVE", fields["Mode"]);
        Assert.Contains("Relay alias", Assert.IsType<string>(fields["Changes"]), StringComparison.Ordinal);

        provider.Clear();

        var refresh = DirectoryRegistrationSignatures.Sign(listing, owner, relay, reply!.NextChallenge!);
        var refreshed = Submit(directory, log, refresh, now.AddSeconds(12), out reply);

        Assert.Equal(DirectoryRegistrationResult.Refreshed, refreshed.Result);
        Assert.Contains("INFO [Refresh] Refreshed - RELAY - HTTP 200", provider.Output, StringComparison.Ordinal);
        Assert.Contains(" - Lease: ", provider.Output, StringComparison.Ordinal);
        Assert.DoesNotContain("Metadata:", provider.Output, StringComparison.Ordinal);
        Assert.Equal(2, provider.Output.Split(Environment.NewLine, StringSplitOptions.RemoveEmptyEntries).Length);

        var refreshFields = provider.Fields(LogEventIds.RegistrationRefreshed);

        Assert.Equal("Refreshed", refreshFields["EventHeading"]);
        Assert.Equal(fields["Lease"], refreshFields["Lease"]);
        Assert.Equal("127.0.0.1:43122", refreshFields["Endpoint"]);
        Assert.DoesNotContain("Changes", refreshFields.Keys);

        provider.Clear();

        var changed = listing with { Port = 43210, IsRecast = true };
        var update = DirectoryRegistrationSignatures.Sign(changed, owner, relay, reply!.NextChallenge!);
        var updated = Submit(directory, log, update, now.AddSeconds(24), out reply);

        Assert.Equal(DirectoryRegistrationResult.Refreshed, updated.Result);
        Assert.Equal(listing, updated.Previous!.Announcement);
        Assert.Contains("Refreshed (changed) - RELAY - HTTP 200", provider.Output, StringComparison.Ordinal);
        Assert.Contains("    Endpoint changed: 127.0.0.1:43122 -> 127.0.0.1:43210", provider.Output, StringComparison.Ordinal);
        Assert.Contains("    Broadcast mode (advertised) changed: LIVE -> RECAST", provider.Output, StringComparison.Ordinal);

        var updateFields = provider.Fields(LogEventIds.RegistrationRefreshed);

        Assert.Equal("RECAST", updateFields["Mode"]);
        Assert.Equal("127.0.0.1:43210", updateFields["Endpoint"]);
        Assert.Contains("127.0.0.1:43122 -> 127.0.0.1:43210", Assert.IsType<string>(updateFields["Changes"]),
            StringComparison.Ordinal);

        provider.Clear();

        // The signed withdrawal's submitted endpoint is not the stored endpoint being removed.
        var withdrawal = DirectoryRegistrationSignatures.Sign(listing, owner, relay, reply!.NextChallenge!, true);
        var withdrawn = Submit(directory, log, withdrawal, now.AddSeconds(25), out _);

        Assert.Equal(DirectoryRegistrationResult.Withdrawn, withdrawn.Result);
        Assert.Equal(changed, withdrawn.Previous!.Announcement);
        Assert.Contains("Withdrawn - RELAY - HTTP 204", provider.Output, StringComparison.Ordinal);
        Assert.Contains("Advertised endpoint: 127.0.0.1:43210", provider.Output, StringComparison.Ordinal);
        Assert.Equal(updateFields["Endpoint"], provider.Fields(LogEventIds.RegistrationWithdrawn)["Endpoint"]);
    }

    private static DirectoryOperationDetails Submit(StationDirectory directory, DiscoveryLog log,
        SignedStationRegistration signed, DateTimeOffset now, out DirectoryRegistrationReply? reply)
    {
        var details = new DirectoryOperationDetails();
        var result = directory.Register(signed, out reply, now, details);

        details.Result = result;

        var status = result switch
        {
            DirectoryRegistrationResult.Created => 201,
            DirectoryRegistrationResult.Refreshed => 200,
            DirectoryRegistrationResult.Withdrawn => 204,
            _ => throw new InvalidOperationException("Unexpected registration result in test.")
        };

        log.Complete(details, "POST /stations", $"HTTP {status}", status, 1.25);

        return details;
    }

    [Fact]
    public void ExpirationsAreCapturedOnceEvenWithoutRequests()
    {
        using var origin = StationIdentity.Create();
        using var relay = StationIdentity.Create();
        using var provider = new CaptureProvider();
        using var factory = LoggerFactory.Create(builder => builder.SetMinimumLevel(LogLevel.Information).AddProvider(provider));
        var log = new DiscoveryLog(factory, new());
        var directory = new StationDirectory();
        var now = DateTimeOffset.UtcNow;
        var owner = Owner(origin, relay);
        var listing = Listing(origin);

        var signed = DirectoryRegistrationSignatures.Sign(listing, owner, relay, Challenge(directory, owner, now));

        Submit(directory, log, signed, now, out _);
        provider.Clear();

        var expired = new DirectoryOperationDetails();

        directory.SweepExpired(expired, now.AddSeconds(42));
        Assert.Equal(listing, Assert.Single(expired.Expirations!).Lease.Announcement);
        log.Expirations(expired);
        Assert.Contains("INFO [Expiration] Expired - RELAY", provider.Output, StringComparison.Ordinal);
        Assert.Contains("Reason: No refresh within 42 seconds", provider.Output, StringComparison.Ordinal);
        Assert.Empty(directory.ListPage(clock: now.AddSeconds(42)).Items);

        var fields = provider.Fields(LogEventIds.RegistrationExpired);

        Assert.Equal(origin.StationId, Assert.IsType<Guid>(fields["StationId"]));
        Assert.Equal(owner.EndpointId.ToString("N")[..8], fields["Lease"]);
        Assert.Equal("No refresh within 42 seconds", fields["Reason"]);

        var next = new DirectoryOperationDetails();

        directory.SweepExpired(next, now.AddSeconds(44));
        Assert.Null(next.Expirations);
    }

    [Theory]
    [InlineData(1, false, true)]
    [InlineData(2, true, false)]
    public void GroupedQueryLogsEndpointCountAndStationPagination(int page, bool continuation, bool more)
    {
        using var origin = StationIdentity.Create();
        using var relay = StationIdentity.Create();
        using var provider = new CaptureProvider();
        using var factory = LoggerFactory.Create(builder => builder.AddProvider(provider));
        var log = new DiscoveryLog(factory, new());
        var group = new DirectoryStationGroup(origin.Fingerprint,
            [new(Owner(origin, origin, "caster"), Listing(origin, "caster")), new(Owner(origin, relay), Listing(origin))], false);
        var details = new DirectoryOperationDetails { StationPage = new([group], 2, page, 1) };

        log.Complete(details, "GET /stations/browse", "HTTP 200", 200, 1.5);

        var fields = provider.Fields(LogEventIds.DirectoryQueried);

        Assert.Equal("GET /stations/browse", fields["Scope"]);
        Assert.Equal(1, Assert.IsType<int>(fields["Limit"]));
        Assert.Equal(2, Assert.IsType<int>(fields["Count"]));
        Assert.Equal(continuation, Assert.IsType<bool>(fields["Continuation"]));
        Assert.Equal(more, Assert.IsType<bool>(fields["More"]));
    }

    [Theory]
    [InlineData(false, false, 1, "Client request limit reached (1 requests/min)")]
    [InlineData(false, true, 2, "Global request limit reached (2 requests/min)")]
    [InlineData(true, false, 3, "Query client request limit reached (3 requests/min)")]
    [InlineData(true, true, 4, "Query global request limit reached (4 requests/min)")]
    public void RateLimitWarningsIdentifyTheExhaustedQuota(bool query, bool distinctClients, int allowed, string reason)
    {
        using var provider = new CaptureProvider();
        using var factory = LoggerFactory.Create(builder => builder.AddProvider(provider));
        var limits = new DirectoryLimits
        {
            ClientPerMinute = 1,
            GlobalPerMinute = 2,
            QueryClientPerMinute = 3,
            QueryGlobalPerMinute = 4
        };
        var log = new DiscoveryLog(factory, limits);
        var directory = new StationDirectory(limits);
        var now = DateTimeOffset.UtcNow;
        var details = new DirectoryOperationDetails();

        bool Admit(int index)
        {
            string client = distinctClients ? $"client-{index}" : "same-client";

            return query ? directory.MayQuery(client, details, now) : directory.MayRegister(client, details, now);
        }

        for (var index = 0; index < allowed; index++)
        {
            Assert.True(Admit(index));
        }

        Assert.False(Admit(allowed));
        string route = query ? "GET /stations" : "POST /stations";

        log.Complete(details, route, "HTTP 429", 429, 1);

        var fields = provider.Fields(LogEventIds.RequestRejected, LogLevel.Warning);

        Assert.Equal(route, fields["Route"]);
        Assert.Equal("HTTP 429", fields["Outcome"]);
        Assert.Equal(reason, fields["Reason"]);
        Assert.Empty(Assert.IsType<string>(fields["Identity"]));
    }

    [Fact]
    public void AdmissionReportsSpecificRateAndCapacityReasons()
    {
        var now = DateTimeOffset.UtcNow;
        var limiter = new DirectoryRegistrationRateLimiter(new()
        {
            ClientPerMinute = 1,
            GlobalPerMinute = 2,
            MaxClients = 2,
            PublisherPerMinute = 1,
            MaxPublishers = 1
        });

        Assert.Equal(DirectoryAdmissionRejection.None, limiter.AdmitClient("a", now));
        Assert.Equal(DirectoryAdmissionRejection.ClientRate, limiter.AdmitClient("a", now));
        Assert.Equal(DirectoryAdmissionRejection.None, limiter.AdmitClient("b", now));
        Assert.Equal(DirectoryAdmissionRejection.GlobalRate, limiter.AdmitClient("c", now));
        Assert.Equal(DirectoryAdmissionRejection.None, limiter.AdmitPublisher("a", now));
        Assert.Equal(DirectoryAdmissionRejection.PublisherRate, limiter.AdmitPublisher("a", now));
        Assert.Equal(DirectoryAdmissionRejection.PublisherCapacity, limiter.AdmitPublisher("b", now));

        var bounded = new DirectoryRegistrationRateLimiter(new() { MaxClients = 1 });

        Assert.Equal(DirectoryAdmissionRejection.None, bounded.AdmitClient("a", now));
        Assert.Equal(DirectoryAdmissionRejection.ClientCapacity, bounded.AdmitClient("b", now));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void LeaseAdmissionIdentifiesTheCapacityThatWasReached(bool totalCapacity)
    {
        using var origin = StationIdentity.Create();
        using var relay = StationIdentity.Create();
        var directory = new StationDirectory(limits: new()
        {
            MaxEntries = totalCapacity ? 1 : 2,
            MaxEntriesPerPublisher = 1
        });
        var now = DateTimeOffset.UtcNow;
        var listing = Listing(origin);
        var first = Owner(origin, relay);
        var signed = DirectoryRegistrationSignatures.Sign(listing, first, relay, Challenge(directory, first, now));

        Assert.Equal(DirectoryRegistrationResult.Created, directory.Register(signed, out _, now));

        var second = Owner(origin, relay);
        var next = DirectoryRegistrationSignatures.Sign(listing, second, relay, Challenge(directory, second, now));
        var details = new DirectoryOperationDetails();

        Assert.Equal(DirectoryRegistrationResult.RateLimited, directory.Register(next, out _, now, details));
        Assert.True(details.Authenticated);
        Assert.Equal(totalCapacity ? DirectoryAdmissionRejection.EntryCapacity : DirectoryAdmissionRejection.PublisherEntryCapacity,
            details.Rejection);
        Assert.Null(details.Current);
        Assert.Single(directory.ListPage(clock: now).Items);
    }

    [Fact]
    public void ChallengeAndRejectedProofDoNotClaimAuthenticatedStationActivity()
    {
        using var origin = StationIdentity.Create();
        using var relay = StationIdentity.Create();
        using var provider = new CaptureProvider();
        using var factory = LoggerFactory.Create(builder => builder.SetMinimumLevel(LogLevel.Debug).AddProvider(provider));
        var log = new DiscoveryLog(factory, new());
        var directory = new StationDirectory(limits: new() { MaxChallenges = 1 });
        var owner = Owner(origin, relay);
        var now = DateTimeOffset.UtcNow;
        var issued = new DirectoryOperationDetails();

        issued.Result = directory.IssueChallenge(owner, out var challenge, now, issued);
        Assert.Equal(DirectoryRegistrationResult.ChallengeIssued, issued.Result);
        Assert.False(issued.Authenticated);
        log.Complete(issued, "POST /stations/challenge", "HTTP 200", 200, 1);
        Assert.Contains("DEBUG [Challenge] Issued", provider.Output, StringComparison.Ordinal);
        Assert.Contains("Claimed publisher:", provider.Output, StringComparison.Ordinal);
        Assert.DoesNotContain(challenge!.Nonce, provider.Output, StringComparison.Ordinal);

        var rejected = new DirectoryOperationDetails();

        rejected.Result = directory.IssueChallenge(owner, out _, now, rejected);
        Assert.Equal(DirectoryAdmissionRejection.ChallengeCapacity, rejected.Rejection);
        log.Complete(rejected, "POST /stations/challenge", "HTTP 429", 429, 1);
        Assert.Contains("Outstanding challenge capacity reached", provider.Output, StringComparison.Ordinal);

        var signed = DirectoryRegistrationSignatures.Sign(Listing(origin), owner, relay, challenge);
        var invalid = new DirectoryOperationDetails();

        invalid.Result = directory.Register(signed with { Signature = "invalid" }, out _, now, invalid);
        Assert.Equal(DirectoryRegistrationResult.InvalidSignature, invalid.Result);
        Assert.False(invalid.Authenticated);
        provider.Clear();
        log.Complete(invalid, "POST /stations", "HTTP 401", 401, 1);
        Assert.Contains("Claimed identity:", provider.Output, StringComparison.Ordinal);
        Assert.DoesNotContain("Authenticated identity:", provider.Output, StringComparison.Ordinal);

        var fields = provider.Fields(LogEventIds.RequestRejected, LogLevel.Warning);
        string identity = Assert.IsType<string>(fields["Identity"]);

        Assert.Contains("Claimed identity:", identity, StringComparison.Ordinal);
        Assert.DoesNotContain("Authenticated identity:", identity, StringComparison.Ordinal);
        Assert.DoesNotContain(relay.PublicKey, identity, StringComparison.Ordinal);
        Assert.DoesNotContain(challenge.Nonce, identity, StringComparison.Ordinal);
        Assert.DoesNotContain("Test station", provider.Output, StringComparison.Ordinal);
    }

    [GeneratedRegex(@"^\d{4}-\d{2}-\d{2} \d{2}:\d{2}:\d{2}\.\d{3}Z INFO \[Registration\]",
        RegexOptions.None, matchTimeoutMilliseconds: 1000)]
    private static partial Regex RegistrationLogPrefixRegex();

    [Fact]
    public void ConsoleEscapesUntrustedTextAndIndentsContinuationLines()
    {
        string name = LogText.Quote("Station\r\nWARN [Fake]\u001B[31m\u202E");

        Assert.DoesNotContain('\n', name);
        Assert.DoesNotContain('\r', name);
        Assert.Contains("\\u000D\\u000A", name, StringComparison.Ordinal);
        Assert.Contains("\\u001B", name, StringComparison.Ordinal);
        Assert.Contains("\\u202E", name, StringComparison.Ordinal);

        using var writer = new StringWriter(CultureInfo.InvariantCulture);
        var entry = new LogEntry<string>(LogLevel.Information, "OpenWave.Discovery.Registration", new EventId(1),
            $"Created - CASTER - HTTP 201\nStation: {name}", null, static (state, _) => state);

        new OpenWaveConsoleFormatter(DiscoveryLoggingProfile.Profile, useColors: false).Write(in entry, null, writer);

        string output = writer.ToString();

        Assert.Matches(RegistrationLogPrefixRegex(), output);
        Assert.Equal(2, output.Split(Environment.NewLine, StringSplitOptions.RemoveEmptyEntries).Length);
        Assert.Contains($"{Environment.NewLine}    Station: ", output, StringComparison.Ordinal);
        Assert.DoesNotContain('\u001B', output);
        Assert.DoesNotContain('\u202E', output);
    }

    [Theory]
    [InlineData(LogLevel.Trace, "TRACE", 90)]
    [InlineData(LogLevel.Debug, "DEBUG", 36)]
    [InlineData(LogLevel.Information, "INFO", 32)]
    [InlineData(LogLevel.Warning, "WARN", 33)]
    [InlineData(LogLevel.Error, "ERROR", 31)]
    [InlineData(LogLevel.Critical, "CRITICAL", 91)]
    public void ConsoleColorsSeverityAndCategoryAndPreservesPlainText(LogLevel level, string label, int color)
    {
        using var colored = new StringWriter(CultureInfo.InvariantCulture);
        using var plain = new StringWriter(CultureInfo.InvariantCulture);
        var entry = new LogEntry<string>(level, "OpenWave.Discovery.Registration", new EventId(1),
            $"Event - CASTER\nStation: {LogText.Quote("Name\u001B[31m")}", null,
            static (state, _) => state);

        new OpenWaveConsoleFormatter(DiscoveryLoggingProfile.Profile, useColors: true).Write(in entry, null, colored);
        new OpenWaveConsoleFormatter(DiscoveryLoggingProfile.Profile, useColors: false).Write(in entry, null, plain);

        string start = string.Create(CultureInfo.InvariantCulture, $"\u001B[{color}m");
        const string reset = "\u001B[39m";
        string category = level == LogLevel.Debug ? "\u001B[94m" : "\u001B[36m";

        Assert.Contains($"{start}{label}{reset} {category}[Registration]{reset} Event - CASTER",
            colored.ToString(), StringComparison.Ordinal);
        Assert.Equal(4, colored.ToString().Count(character => character == '\u001B'));
        Assert.Contains($"{label} [Registration] Event - CASTER", plain.ToString(), StringComparison.Ordinal);
        Assert.DoesNotContain('\u001B', plain.ToString());
        Assert.Contains($"{Environment.NewLine}    Station: ", colored.ToString(), StringComparison.Ordinal);
        Assert.Contains("\\u001B[31m", colored.ToString(), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("OpenWave.Discovery.", "Registration", "Created", 36)]
    [InlineData("OpenWave.Discovery.", "Registration", "Refreshed (changed)", 36)]
    [InlineData("OpenWave.Discovery.", "Registration", "Withdrawn", 36)]
    [InlineData("OpenWave.Discovery.", "Registration", "Withdrawn (already absent)", 36)]
    [InlineData("OpenWave.Discovery.", "Refresh", "Refreshed", 93)]
    [InlineData("OpenWave.Discovery.", "Query", "Directory queried", 96)]
    [InlineData("OpenWave.Discovery.", "Expiration", "Expired", 91)]
    [InlineData("OpenWave.Discovery.", "Challenge", "Issued", 34)]
    [InlineData("OpenWave.Discovery.", "Security", "Rejected", 31)]
    [InlineData("OpenWave.Discovery.", "Request", "Request failed", 33)]
    [InlineData("OpenWave.Discovery.", "Health", "GET /health", 94)]
    [InlineData("OpenWave.Relay.", "Server", "Ready", 94)]
    [InlineData("OpenWave.Relay.", "Directory", "Registration created", 36)]
    [InlineData("OpenWave.Relay.", "Refresh", "Registration refreshed", 93)]
    [InlineData("OpenWave.Relay.", "Directory", "Registration withdrawn", 36)]
    [InlineData("OpenWave.Relay.", "Upstream", "Connected - authenticated reverse uplink from", 91)]
    [InlineData("OpenWave.Relay.", "Station", "Verified audio received", 96)]
    [InlineData("OpenWave.Relay.", "Candidates", "Directory candidate lookup completed", 96)]
    [InlineData("OpenWave.Caster.", "Directory", "Registered direct endpoint", 36)]
    [InlineData("OpenWave.Caster.", "Audio", "Track", 94)]
    [InlineData("OpenWave.Caster.", "Network", "Observed STUN mapping", 34)]
    public void KnownEventHeadingsShareOneAccent(string prefix, string category, string heading, int categoryColor)
    {
        using var colored = new StringWriter(CultureInfo.InvariantCulture);
        using var plain = new StringWriter(CultureInfo.InvariantCulture);
        string message = $"{heading} - detail\nStation: {LogText.Quote("Created\u001B[31m")}";
        var entry = HeadingEntry($"{prefix}{category}", heading, message);

        new OpenWaveConsoleFormatter(ProfileForPrefix(prefix), useColors: true).Write(in entry, null, colored);
        new OpenWaveConsoleFormatter(ProfileForPrefix(prefix), useColors: false).Write(in entry, null, plain);

        string output = colored.ToString();

        Assert.Contains($"\u001B[{categoryColor}m[{category}]\u001B[39m \u001B[95m{heading}\u001B[39m - detail",
            output, StringComparison.Ordinal);
        Assert.Equal(6, output.Count(character => character == '\u001B'));
        Assert.Contains($"{Environment.NewLine}    Station: \"Created\\u001B[31m\"", output, StringComparison.Ordinal);
        Assert.DoesNotContain('\u001B', plain.ToString());
        Assert.Contains($"INFO [{category}] {heading} - detail", plain.ToString(), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("OpenWave.Discovery.", "Refresh", "Refreshed")]
    [InlineData("OpenWave.Relay.", "Directory", "Registration created")]
    [InlineData("OpenWave.Caster.", "Audio", "Track")]
    public void TrueColorUsesSoftMagentaForAllApplications(string prefix, string category, string heading)
    {
        using var writer = new StringWriter(CultureInfo.InvariantCulture);
        var entry = HeadingEntry($"{prefix}{category}", heading,
            $"{heading} - detail\nStation: {LogText.Quote("Name\u001B[31m")}");

        new OpenWaveConsoleFormatter(ProfileForPrefix(prefix), useColors: true, useTrueColor: true).Write(
            in entry,
            null,
            writer);

        string output = writer.ToString();

        Assert.Contains($"\u001B[38;2;240;140;250m{heading}\u001B[39m - detail", output, StringComparison.Ordinal);
        Assert.DoesNotContain("\u001B[95m", output, StringComparison.Ordinal);
        Assert.Equal(6, output.Count(character => character == '\u001B'));
        Assert.Contains($"{Environment.NewLine}    Station: \"Name\\u001B[31m\"", output, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void DisablingColorsOverridesTrueColorPreference(bool useTrueColor)
    {
        using var writer = new StringWriter(CultureInfo.InvariantCulture);
        var entry = HeadingEntry("OpenWave.Discovery.Refresh", "Refreshed", "Refreshed - detail");

        new OpenWaveConsoleFormatter(DiscoveryLoggingProfile.Profile, useColors: false, useTrueColor: useTrueColor).Write(
            in entry,
            null,
            writer);
        Assert.DoesNotContain('\u001B', writer.ToString());
        Assert.Contains("INFO [Refresh] Refreshed - detail", writer.ToString(), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("truecolor", null, null, true)]
    [InlineData("24BIT", "xterm-256color", null, true)]
    [InlineData(null, "xterm-direct", null, true)]
    [InlineData(null, "xterm-truecolor", null, true)]
    [InlineData(null, null, "session-id", true)]
    [InlineData(null, "xterm-256color", null, false)]
    [InlineData("256color", "xterm", " ", false)]
    [InlineData(null, null, null, false)]
    public void TrueColorDetectionUsesExplicitCapabilityHints(string? colorTerm, string? terminal,
        string? windowsTerminalSession, bool expected)
        => Assert.Equal(expected, ConsoleColorSupport.HasTrueColorHint(colorTerm, terminal, windowsTerminalSession));

    [Theory]
    [InlineData("OpenWave.Discovery.", "Server", 94)]
    [InlineData("OpenWave.Discovery.", "Limits", 33)]
    [InlineData("OpenWave.Discovery.", "Security", 31)]
    [InlineData("OpenWave.Discovery.", "Registration", 36)]
    [InlineData("OpenWave.Discovery.", "Refresh", 93)]
    [InlineData("OpenWave.Discovery.", "Challenge", 34)]
    [InlineData("OpenWave.Discovery.", "Query", 96)]
    [InlineData("OpenWave.Discovery.", "Health", 94)]
    [InlineData("OpenWave.Discovery.", "Request", 33)]
    [InlineData("OpenWave.Discovery.", "Expiration", 91)]
    [InlineData("OpenWave.Relay.", "Server", 94)]
    [InlineData("OpenWave.Relay.", "Station", 96)]
    [InlineData("OpenWave.Relay.", "Network", 34)]
    [InlineData("OpenWave.Relay.", "Limits", 33)]
    [InlineData("OpenWave.Relay.", "Directory", 36)]
    [InlineData("OpenWave.Relay.", "Refresh", 93)]
    [InlineData("OpenWave.Relay.", "Candidates", 96)]
    [InlineData("OpenWave.Relay.", "Audio", 94)]
    [InlineData("OpenWave.Relay.", "Status", 33)]
    [InlineData("OpenWave.Relay.", "Upstream", 91)]
    [InlineData("OpenWave.Caster.", "Server", 94)]
    [InlineData("OpenWave.Caster.", "Station", 96)]
    [InlineData("OpenWave.Caster.", "Audio", 94)]
    [InlineData("OpenWave.Caster.", "Network", 34)]
    [InlineData("OpenWave.Caster.", "Directory", 36)]
    [InlineData("OpenWave.Caster.", "Status", 33)]
    public void CategoryColorsContrastWithEverySeverity(string prefix, string category, int preferredColor)
    {
        (LogLevel Level, int Color)[] severities =
        [
            (LogLevel.Trace, 90), (LogLevel.Debug, 36), (LogLevel.Information, 32),
            (LogLevel.Warning, 33), (LogLevel.Error, 31), (LogLevel.Critical, 91)
        ];

        foreach (var (level, severityColor) in severities)
        {
            using var writer = new StringWriter(CultureInfo.InvariantCulture);
            var entry = new LogEntry<string>(level, $"{prefix}{category}", new EventId(1),
                "Example event", null, static (state, _) => state);

            new OpenWaveConsoleFormatter(ProfileForPrefix(prefix), useColors: true).Write(in entry, null, writer);

            // Bright ANSI foreground codes are 60 greater than their normal variants.
            var expected = preferredColor % 60 == severityColor % 60 ? 94 : preferredColor;
            string output = writer.ToString();

            Assert.Contains($"\u001B[{expected}m[{category}]\u001B[39m", output, StringComparison.Ordinal);
            Assert.NotEqual(severityColor % 60, expected % 60);
            Assert.DoesNotContain(expected % 60, new[] { 32, 35, 37 });
        }
    }

    [Theory]
    [InlineData("OpenWave.Discovery.Registration", "CreatedElsewhere", 4)]
    [InlineData("OpenWave.Discovery.Unknown", "Created", 2)]
    [InlineData("Microsoft.Hosting.Lifetime", "Created", 2)]
    public void UnknownHeadingsAndExternalCategoriesDoNotReceiveEventColor(string category, string message, int escapes)
    {
        using var writer = new StringWriter(CultureInfo.InvariantCulture);
        var entry = new LogEntry<string>(LogLevel.Information, category, new EventId(1), message,
            null, static (state, _) => state);

        new OpenWaveConsoleFormatter(DiscoveryLoggingProfile.Profile, useColors: true).Write(in entry, null, writer);
        Assert.Equal(escapes, writer.ToString().Count(character => character == '\u001B'));
        Assert.DoesNotContain("\u001B[95m", writer.ToString(), StringComparison.Ordinal);
    }

    private static ConsoleLoggingProfile ProfileForPrefix(string prefix) => prefix switch
    {
        "OpenWave.Discovery." => DiscoveryLoggingProfile.Profile,
        "OpenWave.Relay." => OpenWave.Relay.Infrastructure.Logging.RelayLoggingProfile.Profile,
        "OpenWave.Caster." => OpenWave.Caster.Infrastructure.Logging.CasterLoggingProfile.Profile,
        _ => throw new ArgumentOutOfRangeException(nameof(prefix))
    };

    private static LogEntry<KeyValuePair<string, object?>[]> HeadingEntry(
        string category,
        string heading,
        string message)
        => new(LogLevel.Information, category, new EventId(1),
            [new("EventHeading", heading), new("Message", message)], null, static (state, _) => (string)state[1].Value!);

    [Theory]
    [InlineData("Example.Worker", "Job accepted", "Job accepted - detail", true)]
    [InlineData("Example.Worker", "Job accepted", "Job acceptedElsewhere", false)]
    [InlineData("Example.Worker", "Job accepted", "Unrelated - Job accepted", false)]
    [InlineData("Example.Worker", "Job\naccepted", "Job\naccepted", false)]
    [InlineData("Microsoft.Hosting.Lifetime", "Job accepted", "Job accepted - detail", false)]
    public void ArbitraryApplicationUsesOnlyExplicitStructuredHeadings(
        string category,
        string heading,
        string message,
        bool highlighted)
    {
        var profile = new ConsoleLoggingProfile("Example.", new Dictionary<string, LogColor> { ["Worker"] = LogColor.Cyan });
        var entry = HeadingEntry(category, heading, message);
        using var writer = new StringWriter(CultureInfo.InvariantCulture);

        new OpenWaveConsoleFormatter(profile, useColors: true).Write(in entry, null, writer);
        Assert.Equal(highlighted, writer.ToString().Contains("\u001B[95m", StringComparison.Ordinal));
    }

    [Fact]
    public void HeadingLikeTextWithoutStructuredMarkerRemainsPlain()
    {
        using var writer = new StringWriter(CultureInfo.InvariantCulture);
        var entry = new LogEntry<string>(LogLevel.Information, "OpenWave.Discovery.Registration", new EventId(1),
            "Created - detail", null, static (state, _) => state);

        new OpenWaveConsoleFormatter(DiscoveryLoggingProfile.Profile, useColors: true).Write(in entry, null, writer);
        Assert.DoesNotContain("\u001B[95m", writer.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public void ProfileSnapshotsTheSuppliedColors()
    {
        var colors = new Dictionary<string, LogColor> { ["Worker"] = LogColor.Cyan };
        var profile = new ConsoleLoggingProfile("Example.", colors);

        colors["Worker"] = LogColor.Red;

        using var writer = new StringWriter(CultureInfo.InvariantCulture);
        var entry = HeadingEntry("Example.Worker", "Job accepted", "Job accepted - detail");

        new OpenWaveConsoleFormatter(profile, useColors: true).Write(in entry, null, writer);
        Assert.Contains("\u001B[36m[Worker]\u001B[39m", writer.ToString(), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(false, false, null, null, true)]
    [InlineData(false, false, "", "xterm-256color", true)]
    [InlineData(true, false, null, null, false)]
    [InlineData(false, true, null, null, false)]
    [InlineData(false, false, "1", null, false)]
    [InlineData(false, false, null, "dumb", false)]
    public void ConsoleColorPolicyKeepsNonInteractiveLogsPlain(bool outputRedirected, bool errorRedirected,
        string? noColor, string? terminal, bool expected)
        => Assert.Equal(expected, OpenWaveConsoleFormatter.ShouldUseColors(outputRedirected,
            errorRedirected, noColor, terminal));

    [Theory]
    [InlineData(true, "⌃C")]
    [InlineData(false, "Ctrl+C")]
    public void ShutdownShortcutUsesThePlatformConvention(bool macOS, string expected)
        => Assert.Equal(expected, LogText.GetShutdownShortcut(macOS));

    [Theory]
    [InlineData("OpenWave.Relay.", "OpenWave.Relay.Server", "[Server]")]
    [InlineData("OpenWave.Discovery.", "OpenWave.Discovery.Server", "[Server]")]
    [InlineData("OpenWave.Relay.", "Microsoft.Hosting.Lifetime", "[Microsoft.Hosting.Lifetime]")]
    public void SharedFormatterUsesTheApplicationPrefix(string prefix, string category, string expected)
    {
        using var writer = new StringWriter(CultureInfo.InvariantCulture);
        var entry = new LogEntry<string>(LogLevel.Information, category, new EventId(1), "Test", null,
            static (state, _) => state);

        new OpenWaveConsoleFormatter(ProfileForPrefix(prefix), useColors: false).Write(in entry, null, writer);
        Assert.Contains($"INFO {expected} Test", writer.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public void SimilarRejectionsAreThrottledIndependentlyAndCounted()
    {
        var throttle = new RejectionLogThrottle();
        var now = DateTimeOffset.UtcNow;

        Assert.True(throttle.TryLog(429, DirectoryAdmissionRejection.ClientRate, now, out var suppressed));
        Assert.Equal(0, suppressed);
        Assert.False(throttle.TryLog(429, DirectoryAdmissionRejection.ClientRate, now.AddSeconds(1), out _));
        Assert.False(throttle.TryLog(429, DirectoryAdmissionRejection.ClientRate, now.AddSeconds(2), out _));
        Assert.True(throttle.TryLog(429, DirectoryAdmissionRejection.GlobalRate, now.AddSeconds(2), out _));
        Assert.True(throttle.TryLog(429, DirectoryAdmissionRejection.ClientRate, now.AddSeconds(10), out suppressed));
        Assert.Equal(2, suppressed);
    }

    [Fact]
    public async Task MiddlewareUsesMatchedRouteAndActualResponseStatusWithoutLoggingRawInput()
    {
        using var provider = new CaptureProvider();
        using var factory = LoggerFactory.Create(builder => builder.SetMinimumLevel(LogLevel.Information).AddProvider(provider));
        var log = new DiscoveryLog(factory, new());
        var context = new DefaultHttpContext();

        context.Request.Method = "GET";
        context.Request.QueryString = new QueryString("?after=secret-input");
        context.SetEndpoint(new RouteEndpoint(static _ => Task.CompletedTask, RoutePatternFactory.Parse("/stations"),
            0, EndpointMetadataCollection.Empty, "GET /stations"));
        await DiscoveryRequestLogging.InvokeAsync(context, request =>
        {
            var details = DiscoveryRequestLogging.Details(request);

            details.Page = new([], null);
            details.QueryLimit = 25;
            details.Continuation = true;
            request.Response.StatusCode = 200;

            return Task.CompletedTask;
        }, log);
        Assert.Contains("INFO [Query] Directory queried - HTTP 200", provider.Output, StringComparison.Ordinal);
        Assert.Contains("Listings returned: 0", provider.Output, StringComparison.Ordinal);
        Assert.DoesNotContain("secret-input", provider.Output, StringComparison.Ordinal);
        Assert.Contains("Continuation: True", provider.Output, StringComparison.OrdinalIgnoreCase);
    }

    [Theory]
    [InlineData(true, LogLevel.Debug, "GET /favicon.ico", StatusCodes.Status204NoContent)]
    [InlineData(true, LogLevel.Information, null, StatusCodes.Status204NoContent)]
    [InlineData(false, LogLevel.Debug, "Other request", StatusCodes.Status404NotFound)]
    public async Task BrowserIconRequestUsesDebugLoggingWithoutExposingRawInput(
        bool matched, LogLevel minimumLevel, string? expectedRoute, int status)
    {
        using var provider = new CaptureProvider();
        using var factory = LoggerFactory.Create(builder => builder.SetMinimumLevel(minimumLevel).AddProvider(provider));
        var log = new DiscoveryLog(factory, new());
        var context = new DefaultHttpContext();

        context.Request.Method = "GET";
        context.Request.Path = matched ? "/favicon.ico" : "/unknown-private-path";
        context.Request.QueryString = new QueryString("?private-input=secret");

        if (matched)
        {
            context.SetEndpoint(new RouteEndpoint(static _ => Task.CompletedTask, RoutePatternFactory.Parse("/favicon.ico"),
                0, EndpointMetadataCollection.Empty, "GET /favicon.ico"));
        }

        await DiscoveryRequestLogging.InvokeAsync(context, request =>
        {
            request.Response.StatusCode = status;

            return Task.CompletedTask;
        }, log);

        Assert.Equal(status, context.Response.StatusCode);

        if (expectedRoute is null)
        {
            Assert.Empty(provider.Output);
        }
        else
        {
            Assert.Contains($"DEBUG [Request] {expectedRoute} - HTTP {status}", provider.Output, StringComparison.Ordinal);
        }

        Assert.DoesNotContain("private-input", provider.Output, StringComparison.Ordinal);
        Assert.DoesNotContain("unknown-private-path", provider.Output, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ResponseFailurePreservesTheExceptionWithoutLoggingPrivateDetailsOrSuccess()
    {
        using var provider = new CaptureProvider();
        using var factory = LoggerFactory.Create(builder => builder.SetMinimumLevel(LogLevel.Debug).AddProvider(provider));
        var log = new DiscoveryLog(factory, new());
        var context = new DefaultHttpContext();
        var error = new IOException("private response data");

        context.Request.Method = "GET";
        context.SetEndpoint(new RouteEndpoint(static _ => Task.CompletedTask, RoutePatternFactory.Parse("/stations/browse"),
            0, EndpointMetadataCollection.Empty, "GET /stations/browse"));

        var thrown = await Assert.ThrowsAsync<IOException>(() =>
            DiscoveryRequestLogging.InvokeAsync(context, _ => Task.FromException(error), log));

        Assert.Same(error, thrown);
        Assert.Contains("Request failed - GET /stations/browse - IOException", provider.Output, StringComparison.Ordinal);
        Assert.Contains("Response failed", provider.Output, StringComparison.Ordinal);
        Assert.DoesNotContain("private response data", provider.Output, StringComparison.Ordinal);
        Assert.DoesNotContain("HTTP 200", provider.Output, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ClientCancellationIsRethrownWithoutReportingAServerFailure()
    {
        using var provider = new CaptureProvider();
        using var factory = LoggerFactory.Create(builder => builder.SetMinimumLevel(LogLevel.Debug).AddProvider(provider));
        var log = new DiscoveryLog(factory, new());
        var context = new DefaultHttpContext { RequestAborted = new CancellationToken(canceled: true) };

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            DiscoveryRequestLogging.InvokeAsync(context, request => Task.FromCanceled(request.RequestAborted), log));

        Assert.Contains("Response cancelled", provider.Output, StringComparison.Ordinal);
        Assert.DoesNotContain("Request failed", provider.Output, StringComparison.Ordinal);
        Assert.DoesNotContain("HTTP 200", provider.Output, StringComparison.Ordinal);
    }

    [Fact]
    public void ServerErrorLogsTheMatchedRouteAndActualStatus()
    {
        using var provider = new CaptureProvider();
        using var factory = LoggerFactory.Create(builder => builder.AddProvider(provider));
        var log = new DiscoveryLog(factory, new());

        log.Complete(new DirectoryOperationDetails(), "GET /stations/lookup", "HTTP 503", 503, 1);

        Assert.Contains("Server error - GET /stations/lookup - HTTP 503", provider.Output, StringComparison.Ordinal);
        Assert.DoesNotContain("Directory queried", provider.Output, StringComparison.Ordinal);
    }

    [Fact]
    public void ApplicationLoggersSupplyStructuredHeadingsToTheSharedFormatter()
    {
        using var discovery = new CaptureProvider(DiscoveryLoggingProfile.Profile, useColors: true);
        using var discoveryFactory = LoggerFactory.Create(builder => builder.AddProvider(discovery));
        var discoveryLog = new DiscoveryLog(discoveryFactory, new());

        discoveryLog.Shutdown();
        discoveryLog.Complete(new DirectoryOperationDetails { Page = new([], null), QueryLimit = 25 },
            "GET /stations", "HTTP 200", status: 200, elapsedMs: 1);
        Assert.Contains("\u001B[95mShutting down\u001B[39m", discovery.Output, StringComparison.Ordinal);
        Assert.Contains("\u001B[95mDirectory queried\u001B[39m - HTTP 200", discovery.Output, StringComparison.Ordinal);

        using var relay = new CaptureProvider(OpenWave.Relay.Infrastructure.Logging.RelayLoggingProfile.Profile, useColors: true);
        using var relayFactory = LoggerFactory.Create(builder => builder.AddProvider(relay));

        new OpenWave.Relay.Infrastructure.Logging.RelayLog(relayFactory).Withdrawal(System.Net.HttpStatusCode.NoContent);
        Assert.Contains("\u001B[95mRegistration withdrawn\u001B[39m - HTTP 204", relay.Output, StringComparison.Ordinal);

        using var caster = new CaptureProvider(OpenWave.Caster.Infrastructure.Logging.CasterLoggingProfile.Profile, useColors: true);
        using var casterFactory = LoggerFactory.Create(builder => builder.AddProvider(caster));

        new OpenWave.Caster.Infrastructure.Logging.CasterLog(casterFactory).TrackStarted(1, 2, "Example", null);
        Assert.Contains("\u001B[95mTrack\u001B[39m 1/2: \"Example\"", caster.Output, StringComparison.Ordinal);
    }

    [GeneratedRegex(@"\{(\w+)(?::[^}]+)?\}", RegexOptions.None, matchTimeoutMilliseconds: 1000)]
    private static partial Regex TemplateFieldRegex();

    private sealed record CapturedEvent(int EventId, LogLevel Level, KeyValuePair<string, object?>[] Fields);

    private sealed class CaptureProvider(
        ConsoleLoggingProfile? profile = null,
        bool useColors = false) : ILoggerProvider
    {
        private readonly StringWriter _writer = new(CultureInfo.InvariantCulture);
        private readonly List<CapturedEvent> _events = [];
        internal string Output => _writer.ToString();

        internal void Clear()
        {
            _writer.GetStringBuilder().Clear();
            _events.Clear();
        }

        internal Dictionary<string, object?> Fields(int eventId, LogLevel level = LogLevel.Information)
        {
            var entry = Assert.Single(_events, item => item.EventId == eventId);

            Assert.Equal(level, entry.Level);
            Assert.NotEmpty(entry.Fields);
            Assert.Equal("{OriginalFormat}", entry.Fields[^1].Key);

            // Structured providers consume the template and its arguments independently of console text.
            string template = Assert.IsType<string>(entry.Fields[^1].Value);
            var placeholders = TemplateFieldRegex().Matches(template).Select(match => match.Groups[1].Value);

            Assert.Equal(placeholders, entry.Fields.SkipLast(1).Select(field => field.Key));

            return entry.Fields.ToDictionary(field => field.Key, field => field.Value, StringComparer.Ordinal);
        }

        public ILogger CreateLogger(string categoryName)
            => new CaptureLogger(categoryName, _writer, profile ?? DiscoveryLoggingProfile.Profile, useColors, _events);
        public void Dispose() => _writer.Dispose();
    }

    private sealed class CaptureLogger(
        string category,
        TextWriter writer,
        ConsoleLoggingProfile profile,
        bool useColors,
        List<CapturedEvent> events) : ILogger
    {
        private readonly OpenWaveConsoleFormatter _formatter = new(profile, useColors);
        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;
        public bool IsEnabled(LogLevel logLevel) => logLevel != LogLevel.None;
        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception,
            Func<TState, Exception?, string> formatter)
        {
            if (state is IReadOnlyList<KeyValuePair<string, object?>> fields)
            {
                events.Add(new(eventId.Id, logLevel, [.. fields]));
            }

            var entry = new LogEntry<TState>(logLevel, category, eventId, state, exception, formatter);

            _formatter.Write(in entry, null, writer);
        }
    }
}
