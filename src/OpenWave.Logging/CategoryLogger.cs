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
/// Writes escaped messages to one category and keeps event headings separate for console formatting.
/// </summary>
public sealed class CategoryLogger(ILogger logger, CategoryLogEvents events)
{
    private static readonly CategoryLogEvents DefaultEvents = new();

    public CategoryLogger(ILogger logger) : this(logger, DefaultEvents) { }

    // Application-specific structured events use the same category and filtering rules.
    public ILogger Logger { get; } = logger;

    public bool IsEnabled(LogLevel level) => Logger.IsEnabled(level);

    public void Startup(string product) => CategoryLogEvents.Started(Logger, LogText.Escape(product));

    public void Ready() => CategoryLogEvents.Ready(Logger, "Ready", LogText.ShutdownShortcut);

    public void Shutdown() => CategoryLogEvents.Shutdown(Logger, "Shutting down");

    public void Information(string message) => Information(string.Empty, message);

    public void Information(string eventHeading, string detail)
    {
        if (IsEnabled(LogLevel.Information))
        {
            events.Information(Logger, eventHeading, LogText.Escape(detail));
        }
    }

    public void Warning(string message) => Warning(string.Empty, message);

    public void Warning(string eventHeading, string detail)
    {
        if (IsEnabled(LogLevel.Warning))
        {
            events.Warning(Logger, eventHeading, LogText.Escape(detail));
        }
    }

    public void Debug(string message) => Debug(string.Empty, message);

    public void Debug(string eventHeading, string detail)
    {
        if (IsEnabled(LogLevel.Debug))
        {
            events.Debug(Logger, eventHeading, LogText.Escape(detail));
        }
    }

    public void Failure(Exception error)
    {
        if (IsEnabled(LogLevel.Error))
        {
            events.ErrorMessage(Logger, LogText.Escape($"{error.GetType().Name}: {error.Message}"));
        }

        if (IsEnabled(LogLevel.Debug))
        {
            events.Debug(Logger, string.Empty, LogText.Escape(error.ToString()));
        }
    }
}
