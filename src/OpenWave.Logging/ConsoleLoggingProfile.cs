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

using System.Collections.Frozen;

namespace OpenWave.Logging;

/// <summary>
/// Application-owned category prefix and immutable category color assignments.
/// </summary>
public sealed class ConsoleLoggingProfile
{
    private readonly FrozenDictionary<string, LogColor> _categoryColors;

    public ConsoleLoggingProfile(string categoryPrefix, IReadOnlyDictionary<string, LogColor> categoryColors)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(categoryPrefix);
        ArgumentNullException.ThrowIfNull(categoryColors);
        CategoryPrefix = categoryPrefix;
        _categoryColors = categoryColors.ToFrozenDictionary(StringComparer.Ordinal);
    }

    public string CategoryPrefix { get; }

    internal bool TryGetCategoryColor(string category, out LogColor color)
        => _categoryColors.TryGetValue(category, out color);
}
