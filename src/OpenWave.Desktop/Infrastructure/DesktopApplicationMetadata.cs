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

using OpenWave.Persistence.Infrastructure;
using OpenWave.Protocol.Identity;

namespace OpenWave.Desktop.Infrastructure;

/// <summary>
/// Provides the desktop application's assembly metadata and stable OS integration identifiers.
/// </summary>
public sealed class DesktopApplicationMetadata : ApplicationMetadata
{
    // These OS integration identifiers are independent of the user-facing product name.
    public const string UrlPipePrefix = "openwave-p2p-radio-url-";
    public const string MacBundleId = "io.github.stevenjdh.openwave-p2p-radio";
    public const string ManagedDesktopMarker = "# OpenWave P2P Radio managed URL handler\n";
    public const string WindowsSchemeKey = @$"Software\Classes\{StationInvite.Scheme}";
    public const string WindowsProgId = "OpenWaveP2PRadio.Url";
    public const string WindowsProgIdKey = @$"Software\Classes\{WindowsProgId}";
    public const string WindowsCapabilitiesKey = @"Software\StevenJDH\OpenWaveP2PRadio\Capabilities";
    public const string WindowsRegisteredAppsKey = @"Software\RegisteredApplications";
    public const string WindowsApplicationsKey = @"Software\Classes\Applications";
    public const string WindowsOwnerValue = "OpenWaveP2PRadioManaged";

    public static DesktopApplicationMetadata Instance { get; } = new();

    public string WindowsExeName => $"{ExecutableName}.exe";

    public string ManagedAssemblyFileName => $"{ExecutableName}.dll";

    public string WindowsAppClassKey => $@"{WindowsApplicationsKey}\{WindowsExeName}";

    public string DonationUrl { get; }

    public string SponsorUrl { get; }

    // Use the owning assembly even when this type is accessed from tests or a host.
    private DesktopApplicationMetadata() : base(typeof(DesktopApplicationMetadata).Assembly)
    {
        DonationUrl = GetMetadata("DonationUrl");
        SponsorUrl = GetMetadata("SponsorUrl");
    }
}
