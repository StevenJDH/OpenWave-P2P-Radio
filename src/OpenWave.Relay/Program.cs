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

using System.Reflection;
using System.Diagnostics;
using Microsoft.Extensions.Configuration;
using OpenWave.Logging;
using OpenWave.Network.Directory;
using OpenWave.Network.Discovery;
using OpenWave.Network.Nodes;
using OpenWave.Persistence;
using System.Security.Cryptography;
using OpenWave.Protocol.Identity;
using OpenWave.Relay.Configuration;
using OpenWave.Relay.Infrastructure.Logging;

namespace OpenWave.Relay;

internal static class Program
{
    private static async Task<int> Main(string[] args)
    {
        if (!Console.IsOutputRedirected)
        {
            try
            {
                Console.Title = Assembly.GetExecutingAssembly()
                    .GetCustomAttribute<AssemblyProductAttribute>()!.Product;
            }
            catch (IOException)
            {
                // Detached or incompatible terminal.
            }
            catch (PlatformNotSupportedException)
            {
                // Unsupported host.
            }
        }

        using var configuration = new ConfigurationManager();

        configuration.AddOpenWaveLoggingDefaults();
        configuration.AddEnvironmentVariables();

        using var loggerFactory = ConsoleLoggingExtensions.CreateConsoleLoggerFactory(RelayLoggingProfile.Profile, configuration);
        var log = new RelayLog(loggerFactory);

        RelayStartupOptions? options;

        try
        {
            if (!RelayStartupOptions.TryParse(args, out options))
            {
                PrintUsage();

                return 2;
            }
        }
        catch (Exception error)
        {
            log.Failure(error);

            return 1;
        }

        using var stop = new CancellationTokenSource();
        Console.CancelKeyPress += (_, eventArgs) =>
        {
            eventArgs.Cancel = true;
            stop.Cancel();
        };

        try
        {
            await RunAsync(options!, log, stop.Token);

            return 0;
        }
        catch (OperationCanceledException) when (stop.IsCancellationRequested)
        {
            return 0;
        }
        catch (Exception error)
        {
            log.Failure(error);

            return 1;
        }
    }

    internal static async Task RunAsync(RelayStartupOptions options, RelayLog log, CancellationToken ct)
    {
        var invite = options.Invite;
        var directory = CreateDirectory(options.DirectoryUrl);
        await using var node = new RadioNode(invite, options.Port, options.MaxChildren,
            maxOutboundBytesPerSecond: options.PerPeerBytesPerSecond,
            acceptReverseUplink: options.AcceptUplink);

        node.Diagnostic += log.Diagnostic;

        var recast = 0;

        node.AudioReceived += frame => Volatile.Write(ref recast, frame.IsRecast ? 1 : 0);
        node.Start();

        var directoryUrl = directory is null ? null : new Uri(options.DirectoryUrl!, UriKind.Absolute);

        log.Startup(options, node.Port, directoryUrl);

        var candidates = CreateCandidateDiscovery(node, directory, options, log);

        if (!options.AcceptUplink)
        {
            try
            {
                await node.ExcludeOwnAdvertisedEndpointAsync(options.Host, node.Port, ct);
            }
            catch (Exception ex) when (ex is System.Net.Sockets.SocketException or ArgumentException)
            {
                log.NetworkWarning($"Could not resolve advertised relay endpoint: {ex.Message}");
            }

            if (candidates is not null)
            {
                await candidates.RefreshInitialAsync(ct);
            }

            await node.JoinAsync(invite, ct);

            if (!node.Status.Connected)
            {
                log.InitialConnectionUnavailable();
            }
        }

        StationAnnouncement GetAnnouncement()
        {
            var descriptor = node.CurrentStationDescriptor;

            return new(invite.StationId, descriptor?.Name ?? options.StationName, options.Host, node.Port,
                invite.PublicKey, Volatile.Read(ref recast) != 0, "relay")
            {
                Descriptor = descriptor,
                AvailableSlots = node.AvailableDownstreamSlots
            };
        }

        using var lifetime = CancellationTokenSource.CreateLinkedTokenSource(ct);
        var lan = LanDiscovery.AdvertiseAsync(GetAnnouncement, lifetime.Token, () => node.HasRecentVerifiedAudio);
        var directoryTask = directory is null ? Task.CompletedTask :
            AnnounceDirectoryAsync(node, directory, options, GetAnnouncement,
                directoryUrl!, log, lifetime.Token);
        var candidateTask = candidates?.RunAsync(lifetime.Token) ?? Task.CompletedTask;

        log.Ready(GetAnnouncement().ToInvite().ToUri().ToString());

        try
        {
            await MonitorAsync(node, options.AcceptUplink, GetAnnouncement, log, lifetime.Token);
        }
        finally
        {
            log.Shutdown();
            await lifetime.CancelAsync();

            try
            {
                await Task.WhenAll(lan, directoryTask, candidateTask);
            }
            catch (OperationCanceledException) when (lifetime.IsCancellationRequested)
            {
                // Expected cancellation during Relay shutdown.
            }
        }
    }

    private static async Task MonitorAsync(RadioNode node, bool reverseUplink,
        Func<StationAnnouncement> announcement, RelayLog log, CancellationToken ct)
    {
        var monitor = new RelayStatusMonitor(log, reverseUplink);
        using var clock = new PeriodicTimer(TimeSpan.FromSeconds(1));
        var lastCounters = Stopwatch.GetTimestamp();

        do
        {
            var status = node.Status;

            monitor.Observe(status, node.HasRecentVerifiedAudio, announcement());

            if (Stopwatch.GetElapsedTime(lastCounters) >= TimeSpan.FromSeconds(10))
            {
                log.Counters(status);
                lastCounters = Stopwatch.GetTimestamp();
            }
        }
        while (await clock.WaitForNextTickAsync(ct));
    }

    private static void ReportDirectoryEligibility(bool canPublish, string advertisedHost, RelayLog log)
    {
        if (!canPublish)
        {
            log.DirectoryWarning("Relay registration skipped", ": --host is not publicly routable and the directory could not be confirmed local.");
        }
        else if (!DirectoryRegistrationPolicy.IsPublicHost(advertisedHost))
        {
            log.DirectoryWarning("Relay publishing private", " --host for LAN listeners only. For internet listeners, specify the public DNS/IP with --host, even when --directory uses http://127.0.0.1:5080.");
        }
    }

    private sealed record DirectoryPublishingContext(DirectoryPublisher Publisher, Uri DirectoryUrl, string Fingerprint);

    private static async Task AnnounceDirectoryAsync(RadioNode node, DirectoryClient directory,
        RelayStartupOptions options, Func<StationAnnouncement> announcement,
        Uri directoryUrl, RelayLog log, CancellationToken ct)
    {
        StationIdentity? identity = null;
        DirectoryPublishingContext? publishingContext = null;
        bool? previousEligibility = null;
        using var clock = new PeriodicTimer(RelayAdvertisementService.RegistrationInterval);

        try
        {
            do
            {
                try
                {
                    if (node.HasRecentVerifiedAudio && publishingContext is null)
                    {
                        identity = StationIdentityStore.ForRelay(options.IdentityPath, headless: true).LoadOrCreate();
                        publishingContext = new DirectoryPublishingContext(
                            new DirectoryPublisher(directory, identity), directoryUrl, identity.Fingerprint);
                        log.IdentityLoaded(identity.Fingerprint);
                    }

                    if (publishingContext is not null)
                    {
                        previousEligibility = await RefreshRelayRegistrationAsync(node, publishingContext, announcement(),
                            previousEligibility, log, ct);
                    }
                }
                catch (Exception ex) when (ex is HttpRequestException or IOException or UnauthorizedAccessException or
                    CryptographicException or ArgumentException or InvalidOperationException)
                {
                    log.DirectoryWarning("Directory registration unavailable", $": {ex.Message}");
                }
                catch (OperationCanceledException) when (!ct.IsCancellationRequested)
                {
                    log.DirectoryWarning("Directory request timed out", ". Will retry.");
                }
            }
            while (await clock.WaitForNextTickAsync(ct));
        }
        finally
        {
            if (publishingContext is not null)
            {
                await WithdrawRelayAsync(publishingContext.Publisher, log);
                publishingContext.Publisher.Dispose();
            }

            identity?.Dispose();
        }
    }

    private static async Task<bool?> RefreshRelayRegistrationAsync(RadioNode node, DirectoryPublishingContext publishingContext,
        StationAnnouncement announcement, bool? previousEligibility, RelayLog log, CancellationToken ct)
    {
        var publisher = publishingContext.Publisher;

        if (!node.HasRecentVerifiedAudio)
        {
            await WithdrawRelayAsync(publisher, log);

            return previousEligibility;
        }

        var eligible = await DirectoryRegistrationPolicy.CanPublishAsync(announcement.Host, publishingContext.DirectoryUrl, ct);

        if (previousEligibility != eligible)
        {
            ReportDirectoryEligibility(eligible, announcement.Host, log);
        }

        if (!eligible)
        {
            await WithdrawRelayAsync(publisher, log);

            return eligible;
        }

        await RelayAdvertisementService.TryAnnounceAsync(publisher, announcement,
            () => node.HasRecentVerifiedAudio && !ct.IsCancellationRequested, ct);
        log.Publication(publisher.LastOperationStatusCode, announcement, publishingContext.Fingerprint);

        return eligible;
    }

    private static async Task WithdrawRelayAsync(DirectoryPublisher publisher, RelayLog log)
    {
        var failed = false;

        await publisher.WithdrawBestEffortAsync(error =>
        {
            failed = true;
            log.DirectoryWarning("Directory lease withdrawal failed", $": {error.Message}");
        });

        if (!failed)
        {
            log.Withdrawal(publisher.LastOperationStatusCode);
        }
    }

    private static DirectoryCandidateRefreshService? CreateCandidateDiscovery(RadioNode node,
        DirectoryClient? directory, RelayStartupOptions options, RelayLog log)
        => directory is null || options.AcceptUplink ? null :
            new DirectoryCandidateRefreshService(node, directory, options.Invite,
                log.CandidateWarning, log.CandidateDiagnostic);

    private static DirectoryClient? CreateDirectory(string? value)
    {
        if (!Uri.TryCreate(value, UriKind.Absolute, out var uri))
        {
            return null;
        }

        if (uri.Scheme != Uri.UriSchemeHttps && !(uri.Scheme == Uri.UriSchemeHttp && uri.IsLoopback))
        {
            throw new ArgumentException("Directory must use HTTPS except on localhost.");
        }

        return new DirectoryClient(new HttpClient { Timeout = TimeSpan.FromSeconds(5) }, uri);
    }

    private static void PrintUsage()
    {
        string executable = Path.GetFileName(Environment.ProcessPath ?? Environment.GetCommandLineArgs()[0]);

        Console.WriteLine($"{executable} --invite '<openwave://join/...>' [--port 43122] [--host 192.168.1.8] [--max-children 5] [--peer-bytes-per-second 65536] [--directory https://directory.example] [--identity-path /path/to/identity.txt] [--accept-uplink]");
    }
}
