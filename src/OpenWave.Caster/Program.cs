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

using System.Runtime.InteropServices;
using Microsoft.Extensions.Configuration;
using OpenWave.Caster.Configuration;
using OpenWave.Caster.Infrastructure.Logging;
using OpenWave.Caster.Services;
using OpenWave.Logging;
using OpenWave.Persistence.Infrastructure;

namespace OpenWave.Caster;

internal static class Program
{
    private static async Task<int> Main(string[] args)
    {
        var metadata = ApplicationMetadata.FromAssembly(typeof(Program).Assembly);

        if (args is ["--version"])
        {
            Console.WriteLine($"{metadata.Product} {metadata.Version}");

            return 0;
        }

        if (args.Length == 0 || args is ["--help"] or ["-h"])
        {
            PrintUsage(metadata.ExecutableName);

            return args.Length == 0 ? 2 : 0;
        }

        SetConsoleTitle(metadata.Product);

        using var configuration = new ConfigurationManager();

        configuration.AddOpenWaveLoggingDefaults();
        configuration.AddEnvironmentVariables();

        using var loggerFactory = ConsoleLoggingExtensions.CreateConsoleLoggerFactory(CasterLoggingProfile.Profile, configuration);
        var log = new CasterLog(loggerFactory);

        CasterStartupOptions options;

        try
        {
            options = CasterStartupOptions.Parse(args);
        }
        catch (ArgumentException error)
        {
            log.Failure(error);
            PrintUsage(metadata.ExecutableName);

            return 2;
        }

        using var stop = new CancellationTokenSource();
#pragma warning disable IDE0039 // Use local function
        ConsoleCancelEventHandler cancel = (_, eventArgs) =>
        {
            eventArgs.Cancel = true;
            stop.Cancel();
        };
#pragma warning restore IDE0039 // Use local function
        Console.CancelKeyPress += cancel;

        // Docker stop sends SIGTERM on Linux. Cancel the session before exiting so its
        // FFmpeg process, UDP sockets and directory lease are cleaned up in order.
        using var termination = OperatingSystem.IsWindows() ? null :
            PosixSignalRegistration.Create(PosixSignal.SIGTERM, context =>
            {
                context.Cancel = true;
                stop.Cancel();
            });

        try
        {
            log.Startup(metadata.Product, metadata.Version);
            await new CasterSession(options, log).RunAsync(stop.Token);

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
        finally
        {
            Console.CancelKeyPress -= cancel;
        }
    }

    private static void SetConsoleTitle(string product)
    {
        if (Console.IsOutputRedirected)
        {
            return;
        }

        try
        {
            Console.Title = product;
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

    private static void PrintUsage(string executable)
    {
        Console.WriteLine($"{executable} --source <file|folder|m3u> [--name <station>] [--shuffle] [--repeat]");
        Console.WriteLine("  [--host <IPv4|hostname>] [--port 43120] [--advertised-port <port>]");
        Console.WriteLine("  [--max-children 3] [--peer-bytes-per-second 65536]");
        Console.WriteLine("  [--directory <HTTPS URL>] [--identity-path <path>]");
        Console.WriteLine("  [--uplink-host <host>] [--uplink-port 43122]");
        Console.WriteLine("  [--stun-host <host>] [--stun-port 3478] [--stun-advertise]");
        Console.WriteLine("  --help | --version");
    }
}
