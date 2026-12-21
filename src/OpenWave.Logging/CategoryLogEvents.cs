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

using Microsoft.Extensions.Logging;

namespace OpenWave.Logging;

/// <summary>
/// Applications can supply their own source-generated methods to preserve event IDs and names.
/// </summary>
public sealed partial class CategoryLogEvents
{
    public Action<ILogger, string, string> Information { get; init; } = Info;
    public Action<ILogger, string, string> Warning { get; init; } = Warn;
    public Action<ILogger, string, string> Debug { get; init; } = Detail;
    public Action<ILogger, string> ErrorMessage { get; init; } = Error;

    [LoggerMessage(LogEventIds.Startup, LogLevel.Information, "{Product}")]
    internal static partial void Started(ILogger logger, string product);

    [LoggerMessage(LogEventIds.Ready, LogLevel.Information, "{EventHeading}. Press {Shortcut} to shut down.")]
    internal static partial void Ready(ILogger logger, string eventHeading, string shortcut);

    [LoggerMessage(LogEventIds.Shutdown, LogLevel.Information, "{EventHeading}")]
    internal static partial void Shutdown(ILogger logger, string eventHeading);

    [LoggerMessage(LogEventIds.Information, LogLevel.Information, "{EventHeading}{Message}")]
    private static partial void Info(ILogger logger, string eventHeading, string message);

    [LoggerMessage(LogEventIds.Warning, LogLevel.Warning, "{EventHeading}{Message}")]
    private static partial void Warn(ILogger logger, string eventHeading, string message);

    [LoggerMessage(LogEventIds.Debug, LogLevel.Debug, "{EventHeading}{Message}")]
    private static partial void Detail(ILogger logger, string eventHeading, string message);

    [LoggerMessage(LogEventIds.Error, LogLevel.Error, "{Message}")]
    private static partial void Error(ILogger logger, string message);
}
