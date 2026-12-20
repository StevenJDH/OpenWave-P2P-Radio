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

using System.Diagnostics;

namespace OpenWave.Desktop.Infrastructure;

internal static class UrlHandlerProcess
{
    /// <summary>
    /// Supports Native AOT executables and framework-dependent dotnet launches.
    /// </summary>
    public static ProcessStartInfo CreateLaunch(string invitation)
    {
        if (!UrlActivationArguments.TryParseUrl(invitation, out _))
        {
            throw new ArgumentException("Invalid OpenWave P2P Radio invitation.", nameof(invitation));
        }

        string executable = Environment.ProcessPath ??
            throw new InvalidOperationException("The OpenWave P2P Radio executable path is unavailable.");
        string dll = Path.Combine(AppContext.BaseDirectory, DesktopApplicationMetadata.Instance.ManagedAssemblyFileName);
        var info = new ProcessStartInfo(executable) { UseShellExecute = false };

        if (string.Equals(Path.GetFileNameWithoutExtension(executable), "dotnet", StringComparison.OrdinalIgnoreCase) &&
            File.Exists(dll))
        {
            info.ArgumentList.Add(dll);
        }

        info.ArgumentList.Add(UrlActivationArguments.NewInstanceOption);
        info.ArgumentList.Add(invitation);

        return info;
    }

    public static void StartNewInstance(string invitation)
    {
        var command = CreateLaunch(invitation);

        if (OperatingSystem.IsMacOS() && UrlSchemeRegistration.FindMacBundle() is { } bundle)
        {
            command = new ProcessStartInfo("/usr/bin/open") { UseShellExecute = false };
            command.ArgumentList.Add("-n");
            command.ArgumentList.Add("-a");
            command.ArgumentList.Add(bundle);
            command.ArgumentList.Add("--args");
            command.ArgumentList.Add(UrlActivationArguments.NewInstanceOption);
            command.ArgumentList.Add(invitation);
        }

        using var process = Process.Start(command) ??
            throw new InvalidOperationException("Unable to launch another OpenWave P2P Radio instance.");
    }

    public static IReadOnlyList<string> CreateLaunchForDesktopEntry()
    {
        string executable = Environment.ProcessPath ??
            throw new InvalidOperationException("Cannot determine the executable path.");
        string dll = Path.Combine(AppContext.BaseDirectory, DesktopApplicationMetadata.Instance.ManagedAssemblyFileName);

        if (string.Equals(Path.GetFileNameWithoutExtension(executable), "dotnet", StringComparison.OrdinalIgnoreCase) &&
            File.Exists(dll))
        {
            return [executable, dll];
        }

        return [executable];
    }

    public static string WindowsCommand()
    {
        string executable = Environment.ProcessPath ??
            throw new InvalidOperationException("Cannot determine the executable path.");
        string dll = Path.Combine(AppContext.BaseDirectory, DesktopApplicationMetadata.Instance.ManagedAssemblyFileName);
        string command = "\"" + executable + "\"";

        if (string.Equals(Path.GetFileNameWithoutExtension(executable), "dotnet", StringComparison.OrdinalIgnoreCase) &&
            File.Exists(dll))
        {
            command += " \"" + dll + "\"";
        }

        return command + " \"%1\"";
    }
}
