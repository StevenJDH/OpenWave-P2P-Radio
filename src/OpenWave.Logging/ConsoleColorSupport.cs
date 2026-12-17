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
using System.Runtime.Versioning;

namespace OpenWave.Logging;

/// <summary>
/// Detects advertised RGB support and prepares the Windows console for ANSI output.
/// </summary>
internal static partial class ConsoleColorSupport
{
    private const int StandardOutputHandle = -11;
    private const int StandardErrorHandle = -12;
    private const uint ProcessedOutput = 0x0001;
    private const uint VirtualTerminalProcessing = 0x0004;
    private const uint RequiredOutputMode = ProcessedOutput | VirtualTerminalProcessing;

    internal static bool TryEnableTrueColor()
    {
        if (!HasTrueColorHint(Environment.GetEnvironmentVariable("COLORTERM"),
                Environment.GetEnvironmentVariable("TERM"), Environment.GetEnvironmentVariable("WT_SESSION")))
        {
            return false;
        }

        // The built-in logging provider uses an ANSI parser on Windows unless VT output
        // is enabled before provider creation. That parser only supports basic colors.
        return !OperatingSystem.IsWindows() || TryEnableWindowsOutput();
    }

    internal static bool HasTrueColorHint(string? colorTerm, string? terminal, string? windowsTerminalSession)
        => string.Equals(colorTerm, "truecolor", StringComparison.OrdinalIgnoreCase) ||
            string.Equals(colorTerm, "24bit", StringComparison.OrdinalIgnoreCase) ||
            terminal?.EndsWith("-direct", StringComparison.OrdinalIgnoreCase) == true ||
            terminal?.EndsWith("-truecolor", StringComparison.OrdinalIgnoreCase) == true ||
            !string.IsNullOrWhiteSpace(windowsTerminalSession);

    [SupportedOSPlatform("windows")]
    private static bool TryEnableWindowsOutput()
    {
        var output = GetStdHandle(StandardOutputHandle);
        var error = GetStdHandle(StandardErrorHandle);

        if (!GetConsoleMode(output, out var outputMode) || !GetConsoleMode(error, out var errorMode))
        {
            return false;
        }

        if (!EnsureVirtualTerminal(output, outputMode))
        {
            return false;
        }

        if (EnsureVirtualTerminal(error, errorMode))
        {
            return true;
        }

        // Leave the prior output mode intact if we cannot prepare both streams.
        _ = SetConsoleMode(output, outputMode);

        return false;
    }

    [SupportedOSPlatform("windows")]
    private static bool EnsureVirtualTerminal(nint handle, uint mode)
        => (mode & RequiredOutputMode) == RequiredOutputMode || SetConsoleMode(handle, mode | RequiredOutputMode);

    [LibraryImport("kernel32.dll")]
    private static partial nint GetStdHandle(int standardHandle);

    [LibraryImport("kernel32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool GetConsoleMode(nint consoleHandle, out uint mode);

    [LibraryImport("kernel32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool SetConsoleMode(nint consoleHandle, uint mode);
}
