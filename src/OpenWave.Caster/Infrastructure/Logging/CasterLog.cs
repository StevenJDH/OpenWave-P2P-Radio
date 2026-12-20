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
using OpenWave.Logging;

namespace OpenWave.Caster.Infrastructure.Logging;

/// <summary>
/// Console presentation for the headless Caster that never logs private signing keys.
/// </summary>
internal sealed partial class CasterLog(ILoggerFactory factory)
{
    internal const string CategoryPrefix = "OpenWave.Caster.";
    private readonly ILogger _server = factory.CreateLogger($"{CategoryPrefix}Server");
    private readonly ILogger _station = factory.CreateLogger($"{CategoryPrefix}Station");
    private readonly ILogger _audio = factory.CreateLogger($"{CategoryPrefix}Audio");
    private readonly ILogger _network = factory.CreateLogger($"{CategoryPrefix}Network");
    private readonly ILogger _directory = factory.CreateLogger($"{CategoryPrefix}Directory");
    private readonly ILogger _status = factory.CreateLogger($"{CategoryPrefix}Status");

    internal void Startup(string message) => Info(_server, LogText.Escape(message));
    internal void Station(string message) => Info(_station, LogText.Escape(message));
    internal void Track(string message) => Info(_audio, LogText.Escape(message));
    internal void AudioWarning(string message) => Warn(_audio, LogText.Escape(message));
    internal void Network(string message) => Info(_network, LogText.Escape(message));
    internal void Diagnostic(string message) => Detail(_network, LogText.Escape(message));
    internal void DirectoryWarning(string message) => Warn(_directory, LogText.Escape(message));
    internal void Startup(string eventHeading, string detail) => Info(_server, eventHeading, LogText.Escape(detail));
    internal void Station(string eventHeading, string detail) => Info(_station, eventHeading, LogText.Escape(detail));
    internal void Track(string eventHeading, string detail) => Info(_audio, eventHeading, LogText.Escape(detail));
    internal void NetworkWarning(
        string eventHeading,
        string detail) => Warn(_network, eventHeading, LogText.Escape(detail));
    internal void Diagnostic(
        string eventHeading,
        string detail) => Detail(_network, eventHeading, LogText.Escape(detail));
    internal void Directory(
        string eventHeading,
        string detail) => Info(_directory, eventHeading, LogText.Escape(detail));
    internal void DirectoryWarning(
        string eventHeading,
        string detail) => Warn(_directory, eventHeading, LogText.Escape(detail));
    internal void Status(string message) => Info(_status, LogText.Escape(message));
    internal void Failure(Exception error)
    {
        Error(_server, LogText.Escape($"{error.GetType().Name}: {error.Message}"));

        if (_server.IsEnabled(LogLevel.Debug))
        {
            Detail(_server, LogText.Escape(error.ToString()));
        }
    }

    private static void Info(ILogger logger, string message) => Info(logger, string.Empty, message);

    [LoggerMessage(Level = LogLevel.Information, Message = "{EventHeading}{Message}")]
    private static partial void Info(ILogger logger, string eventHeading, string message);
    private static void Warn(ILogger logger, string message) => Warn(logger, string.Empty, message);

    [LoggerMessage(Level = LogLevel.Warning, Message = "{EventHeading}{Message}")]
    private static partial void Warn(ILogger logger, string eventHeading, string message);
    private static void Detail(ILogger logger, string message) => Detail(logger, string.Empty, message);

    [LoggerMessage(Level = LogLevel.Debug, Message = "{EventHeading}{Message}")]
    private static partial void Detail(ILogger logger, string eventHeading, string message);

    [LoggerMessage(Level = LogLevel.Error, Message = "{Message}")]
    private static partial void Error(ILogger logger, string message);
}
