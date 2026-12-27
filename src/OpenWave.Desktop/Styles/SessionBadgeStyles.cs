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

using OpenWave.Desktop.Services;

namespace OpenWave.Desktop.Styles;

internal static class SessionBadgeStyles
{
    internal static string ClassFor(SessionBadgeState state)
        => state switch
        {
            SessionBadgeState.Ready => "status-ready",
            SessionBadgeState.Live => "status-live",
            SessionBadgeState.Recast => "status-recast",
            SessionBadgeState.Connecting => "status-connecting",
            SessionBadgeState.Connected => "status-connected",
            SessionBadgeState.LocalPlayback => "status-local",
            _ => throw new ArgumentOutOfRangeException(nameof(state))
        };
}
