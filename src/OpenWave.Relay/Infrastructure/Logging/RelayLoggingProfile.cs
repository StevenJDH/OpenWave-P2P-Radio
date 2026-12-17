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

using OpenWave.Logging;

namespace OpenWave.Relay.Infrastructure.Logging;

/// <summary>
/// Console presentation policy for OpenWave Relay.
/// </summary>
internal static class RelayLoggingProfile
{
    internal static ConsoleLoggingProfile Profile { get; } = new(RelayLog.CategoryPrefix,
        new Dictionary<string, LogColor>(StringComparer.Ordinal)
        {
            ["Server"] = LogColor.BrightBlue,
            ["Station"] = LogColor.BrightCyan,
            ["Network"] = LogColor.Blue,
            ["Limits"] = LogColor.Yellow,
            ["Directory"] = LogColor.Cyan,
            ["Refresh"] = LogColor.BrightYellow,
            ["Candidates"] = LogColor.BrightCyan,
            ["Audio"] = LogColor.BrightBlue,
            ["Status"] = LogColor.Yellow,
            ["Upstream"] = LogColor.BrightRed,
        });
}
