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

using OpenWave.Desktop.Infrastructure;
using OpenWave.Persistence.Infrastructure;
using Xunit;

namespace OpenWave.Tests.Desktop;

public sealed class ApplicationMetadataTests
{
    [Theory]
    [InlineData("Copyright © 2026", 2026, "Copyright © 2026")]
    [InlineData("Copyright © 2026", 2027, "Copyright © 2026-2027")]
    [InlineData("Copyright © 2026-2027", 2028, "Copyright © 2026-2028")]
    [InlineData("Copyright © 2026-2028", 2027, "Copyright © 2026-2028")]
    [InlineData("Copyright © 2026", 2025, "Copyright © 2026")]
    public void CopyrightOnlyExtendsWhenTheCurrentYearIsNewer(string source, int year, string expected)
        => Assert.Equal(expected, ApplicationMetadata.FormatCopyright(source, year));

    [Fact]
    public void ProductAndRepositoryUrlAreReadFromProjectMetadata()
    {
        var metadata = DesktopApplicationMetadata.Instance;

        Assert.Equal("OpenWave P2P Radio", metadata.Product);
        Assert.Equal("https://github.com/StevenJDH/OpenWave-P2P-Radio", metadata.RepositoryUrl);
    }

    [Fact]
    public void ExecutableNamesFollowOwningAssemblyName()
    {
        var metadata = DesktopApplicationMetadata.Instance;

        Assert.Equal(typeof(DesktopApplicationMetadata).Assembly.GetName().Name, metadata.ExecutableName);
        Assert.Equal(metadata.ExecutableName + ".exe", metadata.WindowsExeName);
        Assert.Equal(metadata.ExecutableName + ".dll", metadata.ManagedAssemblyFileName);
        Assert.Equal(@"Software\Classes\Applications\" + metadata.WindowsExeName, metadata.WindowsAppClassKey);
    }

    [Fact]
    public void OsIntegrationIdentifiersUseStableValues()
    {
        Assert.Equal("openwave-p2p-radio-url-", DesktopApplicationMetadata.UrlPipePrefix);
        Assert.Equal("io.github.stevenjdh.openwave-p2p-radio", DesktopApplicationMetadata.MacBundleId);
        Assert.Equal("# OpenWave P2P Radio managed URL handler\n", DesktopApplicationMetadata.ManagedDesktopMarker);
        Assert.Equal(@"Software\Classes\openwave", DesktopApplicationMetadata.WindowsSchemeKey);
        Assert.Equal("OpenWaveP2PRadio.Url", DesktopApplicationMetadata.WindowsProgId);
        Assert.Equal(@"Software\Classes\OpenWaveP2PRadio.Url", DesktopApplicationMetadata.WindowsProgIdKey);
        Assert.Equal(@"Software\StevenJDH\OpenWaveP2PRadio\Capabilities", DesktopApplicationMetadata.WindowsCapabilitiesKey);
        Assert.Equal(@"Software\RegisteredApplications", DesktopApplicationMetadata.WindowsRegisteredAppsKey);
        Assert.Equal("OpenWaveP2PRadioManaged", DesktopApplicationMetadata.WindowsOwnerValue);
    }

    [Fact]
    public void SponsorUrlIsReadFromProjectMetadata()
        => Assert.Equal("https://github.com/sponsors/StevenJDH", DesktopApplicationMetadata.Instance.SponsorUrl);
}
