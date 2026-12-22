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

using OpenWave.Protocol.Identity;

namespace OpenWave.Desktop.Infrastructure;

/// <summary>
/// Validates OS-supplied URLs before starting a process, opening IPC, or tuning in.
/// </summary>
internal static class UrlActivationArguments
{
    public const string NewInstanceOption = "--openwave-new-instance";
    public const int MaxUrlLength = 4096;

    public static bool TryParseUrl(string? value, out StationInvite? invite)
    {
        invite = null;

        return value is { Length: > 0 and <= MaxUrlLength } &&
            StationInvite.TryParse(value, out invite) && invite is not null;
    }

    public static bool TryParse(string[] args, out StationInvite? invite, out bool forceNewInstance)
    {
        forceNewInstance = args.Length == 2 && args[0] == NewInstanceOption;

        if (args.Length != 1 && !forceNewInstance)
        {
            invite = null;

            return false;
        }

        return TryParseUrl(args[^1], out invite);
    }
}
