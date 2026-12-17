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

namespace OpenWave.Desktop.Services;

/// <summary>
/// Separates the text being edited from the URL used by an active session.
/// </summary>
internal sealed class RegistrationDirectorySettings
{
    internal string Applied { get; private set; } = string.Empty;

    internal bool HasChanges(string? draft) => !string.Equals(Applied, Normalize(draft), StringComparison.Ordinal);

    internal bool ShouldShowApply(bool active, string? draft) => active && HasChanges(draft);

    internal void SetIdle(string? draft) => Applied = Normalize(draft);

    internal bool TryApply(string? draft)
    {
        if (Parse(draft) is null || !HasChanges(draft))
        {
            return false;
        }

        Applied = Normalize(draft);

        return true;
    }

    internal static Uri? Parse(string? text)
    {
        if (!Uri.TryCreate(Normalize(text), UriKind.Absolute, out var uri))
        {
            return null;
        }

        return uri.Scheme == Uri.UriSchemeHttps || uri.Scheme == Uri.UriSchemeHttp && uri.IsLoopback
            ? uri : null;
    }

    private static string Normalize(string? text) => text?.Trim() ?? string.Empty;
}
