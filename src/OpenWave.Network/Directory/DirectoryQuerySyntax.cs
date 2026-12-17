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

namespace OpenWave.Network.Directory;

/// <summary>
/// Canonical directory listing parameter syntax shared by clients and Discovery.
/// </summary>
public static class DirectoryQuerySyntax
{
    public const int MaximumPageSize = 256;
    private const int FingerprintLength = 64;
    private const int EndpointIdLength = 32;
    private const int CursorLength = 2 * FingerprintLength + 2 + EndpointIdLength;

    public static bool IsStationFingerprint(string? value)
        => value is { Length: FingerprintLength } && IsLowerHex(value.AsSpan());

    // The cursor is the same ordinal lease key produced by DirectoryRegistrationOwner.TryGetKey.
    public static bool IsCursor(string? value)
        => value is { Length: CursorLength } && value[FingerprintLength] == '|' &&
            value[2 * FingerprintLength + 1] == '|' &&
            IsLowerHex(value.AsSpan(0, FingerprintLength)) &&
            IsLowerHex(value.AsSpan(FingerprintLength + 1, FingerprintLength)) &&
            IsEndpointId(value.AsSpan(2 * FingerprintLength + 2));

    private static bool IsEndpointId(ReadOnlySpan<char> value)
        => IsLowerHex(value) && Guid.TryParseExact(value, "N", out var endpointId) && endpointId != Guid.Empty;

    private static bool IsLowerHex(ReadOnlySpan<char> value)
    {
        foreach (var character in value)
        {
            if (character is not ( >= '0' and <= '9' or >= 'a' and <= 'f'))
            {
                return false;
            }
        }

        return true;
    }
}
