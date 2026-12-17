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

using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Console;

namespace OpenWave.Logging;

/// <summary>
/// Registers the common console provider without reflection-based formatter binding.
/// </summary>
public static class ConsoleLoggingExtensions
{
    public static ILoggingBuilder AddOpenWaveConsole(this ILoggingBuilder builder, ConsoleLoggingProfile profile)
    {
        builder.ClearProviders();
        builder.AddConsole(options => options.FormatterName = OpenWaveConsoleFormatter.FormatterName);
        // Register an instance: AddConsoleFormatter<TFormatter, TOptions> uses AOT-unsafe binding.
        builder.Services.AddSingleton<ConsoleFormatter>(new OpenWaveConsoleFormatter(profile));

        return builder;
    }

    /// <summary>
    /// Defaults have lower priority than application configuration.
    /// </summary>
    public static void AddOpenWaveLoggingDefaults(this ConfigurationManager configuration)
        => configuration.Sources.Insert(0, new Microsoft.Extensions.Configuration.Memory.MemoryConfigurationSource
        {
            InitialData = new Dictionary<string, string?>
            {
                ["Logging:LogLevel:Default"] = "Information",
                ["Logging:LogLevel:Microsoft"] = "Warning",
                ["Logging:LogLevel:System"] = "Warning"
            }
        });

    /// <summary>
    /// Standalone headless applications can use the normal Logging environment keys.
    /// </summary>
    public static ILoggerFactory CreateConsoleLoggerFactory(ConsoleLoggingProfile profile, IConfiguration configuration)
        => LoggerFactory.Create(builder => builder.AddConfiguration(configuration.GetSection("Logging"))
            .AddOpenWaveConsole(profile));
}
