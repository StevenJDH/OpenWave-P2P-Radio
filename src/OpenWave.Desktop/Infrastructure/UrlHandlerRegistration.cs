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

using static OpenWave.Desktop.Infrastructure.DesktopApplicationMetadata;

namespace OpenWave.Desktop.Infrastructure;

internal enum UrlHandlerState
{
    NotRegistered,
    Current,
    DifferentPath,
    Conflict,
    Unavailable
}

// Keep the inspected target so a pending action cannot silently switch to a different registration.
internal readonly record struct UrlHandlerRegistration(UrlHandlerState State, string? Target = null)
{
    internal static UrlHandlerRegistration Windows(bool owned, string? command, string current)
    {
        if (!owned || string.IsNullOrEmpty(command))
        {
            return new(UrlHandlerState.Conflict);
        }

        if (string.Equals(command, current, StringComparison.OrdinalIgnoreCase))
        {
            return new(UrlHandlerState.Current, command);
        }

        return CheckTarget(command, windows: true);
    }

    internal static UrlHandlerRegistration LinuxTarget(string command) => CheckTarget(command, windows: false);

    // Recognize only the native and dotnet command forms written by UrlHandlerProcess.
    private static UrlHandlerRegistration CheckTarget(string command, bool windows)
    {
        string suffix = windows ? "\" \"%1\"" : "\" %u";

        if (!command.StartsWith('"') || !command.EndsWith(suffix, StringComparison.Ordinal) ||
            command.Length <= suffix.Length + 1 || command.Any(char.IsControl))
        {
            return new(UrlHandlerState.Conflict);
        }

        string[] paths = command[1..^suffix.Length].Split("\" \"", StringSplitOptions.None);
        string executable = windows ? Instance.WindowsExeName : Instance.ExecutableName;
        string host = windows ? "dotnet.exe" : "dotnet";

        bool valid = paths switch
        {
            [string app] => MatchesPath(app, executable, windows),
            [string runtime, string dll] => MatchesPath(runtime, host, windows) && MatchesPath(dll, Instance.ManagedAssemblyFileName, windows),
            _ => false
        };

        return valid ? new(UrlHandlerState.DifferentPath, command) : new(UrlHandlerState.Conflict);
    }

    private static bool MatchesPath(string path, string name, bool windows)
    {
        if (path.Contains('"'))
        {
            return false;
        }

        if (!windows)
        {
            return path.StartsWith('/') && !path.Contains('%') && path.EndsWith($"/{name}", StringComparison.Ordinal);
        }

        bool absolute = path.StartsWith(@"\\", StringComparison.Ordinal) ||
            (path.Length >= 3 && char.IsAsciiLetter(path[0]) && path[1..3] == @":\");

        return absolute && path.EndsWith($"\\{name}", StringComparison.OrdinalIgnoreCase);
    }

    internal static UrlHandlerRegistration Mac(string? current, string? handler, string? resolved)
    {
        if (current is null)
        {
            return new(UrlHandlerState.Unavailable);
        }

        if (handler != MacBundleId)
        {
            return new(UrlHandlerState.NotRegistered, handler);
        }

        if (string.IsNullOrEmpty(resolved) || !resolved.StartsWith('/') || !resolved.EndsWith(".app", StringComparison.OrdinalIgnoreCase))
        {
            return new(UrlHandlerState.Conflict);
        }

        return new(current == resolved ? UrlHandlerState.Current : UrlHandlerState.DifferentPath, resolved);
    }
}
