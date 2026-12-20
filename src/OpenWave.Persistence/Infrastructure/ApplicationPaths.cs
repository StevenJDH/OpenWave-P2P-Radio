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

namespace OpenWave.Persistence.Infrastructure;

/// <summary>
/// Centralized per-user filesystem locations for the desktop and headless applications.
/// </summary>
public static class ApplicationPaths
{
    private const string ApplicationDirectoryName = "OpenWave P2P Radio";
    public const string DesktopLinuxEntryName = "io.github.stevenjdh.openwave-p2p-radio.desktop";

    public static string DesktopApplicationDataDirectory
        => GetUserDirectory(Environment.SpecialFolder.ApplicationData, ApplicationDirectoryName);

    public static string LocalApplicationDataDirectory
        => GetUserDirectory(Environment.SpecialFolder.LocalApplicationData, ApplicationDirectoryName);

    public static string DesktopSettingsFile => Path.Combine(DesktopApplicationDataDirectory, "settings.json");
    public static string DesktopFavoritesFile => Path.Combine(DesktopApplicationDataDirectory, "favorites.json");
    public static string DesktopStationIdentityFile => Path.Combine(LocalApplicationDataDirectory, "station-identity.txt");
    public static string DesktopRelayIdentityFile => Path.Combine(LocalApplicationDataDirectory, "relay-publisher-identity.txt");
    public static string RelayIdentityFile => Path.Combine(LocalApplicationDataDirectory, "headless-relay-publisher-identity.txt");
    public static string CasterIdentityFile => Path.Combine(LocalApplicationDataDirectory, "headless-caster-identity.txt");

    public static string DesktopRecordingsDirectory
        => GetUserDirectory(Environment.SpecialFolder.MyMusic, ApplicationDirectoryName);

    public static string GetDesktopUrlHandlerStateFile(string platform)
        => Path.Combine(DesktopApplicationDataDirectory, platform switch
        {
            "linux" => "url-handler-previous-linux.txt",
            "mac" => "url-handler-previous-mac.txt",
            _ => throw new ArgumentOutOfRangeException(nameof(platform))
        });

    public static string DesktopLinuxApplicationsDirectory
        => Path.Combine(GetXdgDirectory("XDG_DATA_HOME", Path.Combine(".local", "share")), "applications");

    public static string DesktopLinuxEntryFile => Path.Combine(DesktopLinuxApplicationsDirectory, DesktopLinuxEntryName);

    public static string DesktopLinuxConfigDirectory => GetXdgDirectory("XDG_CONFIG_HOME", ".config");

    private static string GetUserDirectory(Environment.SpecialFolder folder, string directoryName)
    {
        string root = Environment.GetFolderPath(folder);

        if (string.IsNullOrWhiteSpace(root))
        {
            root = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        }

        return Path.Combine(root, directoryName);
    }

    private static string GetXdgDirectory(string variable, string fallback)
    {
        string? root = Environment.GetEnvironmentVariable(variable);

        return string.IsNullOrWhiteSpace(root)
            ? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), fallback) : root;
    }
}
