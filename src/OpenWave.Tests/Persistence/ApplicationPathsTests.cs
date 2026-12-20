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

using OpenWave.Persistence;
using OpenWave.Persistence.Infrastructure;
using Xunit;

namespace OpenWave.Tests.Persistence;

public sealed class ApplicationPathsTests
{
    [Fact]
    public void DesktopPathsUseProductSpecificDirectories()
    {
        string applicationData = Path.Combine(UserFolder(Environment.SpecialFolder.ApplicationData), "OpenWave P2P Radio");
        string localData = Path.Combine(UserFolder(Environment.SpecialFolder.LocalApplicationData), "OpenWave P2P Radio");

        Assert.Equal(applicationData, ApplicationPaths.DesktopApplicationDataDirectory);
        Assert.Equal(localData, ApplicationPaths.LocalApplicationDataDirectory);
        Assert.Equal(Path.Combine(applicationData, "settings.json"), ApplicationPaths.DesktopSettingsFile);
        Assert.Equal(Path.Combine(applicationData, "favorites.json"), ApplicationPaths.DesktopFavoritesFile);
        Assert.Equal(Path.Combine(localData, "station-identity.txt"), ApplicationPaths.DesktopStationIdentityFile);
        Assert.Equal(Path.Combine(localData, "relay-publisher-identity.txt"), ApplicationPaths.DesktopRelayIdentityFile);
        Assert.Equal(Path.Combine(UserFolder(Environment.SpecialFolder.MyMusic), "OpenWave P2P Radio"),
            ApplicationPaths.DesktopRecordingsDirectory);
    }

    [Fact]
    public void HeadlessRelaySharesLocalApplicationDataButUsesDistinctIdentity()
    {
        string root = Path.Combine(UserFolder(Environment.SpecialFolder.LocalApplicationData), "OpenWave P2P Radio");

        Assert.Equal(root, ApplicationPaths.LocalApplicationDataDirectory);
        Assert.Equal(Path.Combine(root, "headless-relay-publisher-identity.txt"), ApplicationPaths.RelayIdentityFile);
        Assert.NotEqual(ApplicationPaths.DesktopRelayIdentityFile, ApplicationPaths.RelayIdentityFile);
        Assert.NotEqual(ApplicationPaths.DesktopStationIdentityFile, ApplicationPaths.RelayIdentityFile);
        Assert.Equal(Path.Combine(root, "headless-caster-identity.txt"), ApplicationPaths.CasterIdentityFile);
        Assert.NotEqual(ApplicationPaths.DesktopStationIdentityFile, ApplicationPaths.CasterIdentityFile);
        Assert.NotEqual(ApplicationPaths.RelayIdentityFile, ApplicationPaths.CasterIdentityFile);
        Assert.NotEqual(ApplicationPaths.DesktopRelayIdentityFile, ApplicationPaths.CasterIdentityFile);
    }

    [Theory]
    [InlineData("linux")]
    [InlineData("mac")]
    public void PreviousHandlerStateUsesDesktopApplicationData(string platform)
    {
        Assert.Equal(Path.Combine(ApplicationPaths.DesktopApplicationDataDirectory,
            $"url-handler-previous-{platform}.txt"), ApplicationPaths.GetDesktopUrlHandlerStateFile(platform));
    }

    [Fact]
    public void LinuxEntryUsesProductSpecificNameAndXdgPaths()
    {
        string profile = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        string? data = Environment.GetEnvironmentVariable("XDG_DATA_HOME");
        string? config = Environment.GetEnvironmentVariable("XDG_CONFIG_HOME");
        string applications = Path.Combine(string.IsNullOrWhiteSpace(data) ? Path.Combine(profile, ".local", "share") : data,
            "applications");

        Assert.Equal(applications, ApplicationPaths.DesktopLinuxApplicationsDirectory);
        Assert.Equal("io.github.stevenjdh.openwave-p2p-radio.desktop", ApplicationPaths.DesktopLinuxEntryName);
        Assert.Equal(Path.Combine(applications, ApplicationPaths.DesktopLinuxEntryName), ApplicationPaths.DesktopLinuxEntryFile);
        Assert.Equal(string.IsNullOrWhiteSpace(config) ? Path.Combine(profile, ".config") : config,
            ApplicationPaths.DesktopLinuxConfigDirectory);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void RelayIdentityStoreRespectsExplicitPath(bool headless)
    {
        string path = Path.Combine(Path.GetTempPath(), $"openwave-paths-{Guid.NewGuid():N}", "publisher.txt");
        var store = StationIdentityStore.ForRelay(path, headless);

        Assert.Equal(Path.GetFullPath(path), store.Path);
        Assert.False(Directory.Exists(Path.GetDirectoryName(path)));
    }

    private static string UserFolder(Environment.SpecialFolder folder)
    {
        string root = Environment.GetFolderPath(folder);

        return string.IsNullOrWhiteSpace(root)
            ? Environment.GetFolderPath(Environment.SpecialFolder.UserProfile) : root;
    }
}
