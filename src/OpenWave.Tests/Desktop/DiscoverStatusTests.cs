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

using OpenWave.Desktop.ViewModels;
using Xunit;

namespace OpenWave.Tests.Desktop;

public sealed class DiscoverStatusTests
{
    [Fact]
    public void DirectoryFailureRemainsVisibleAsLanScanUpdates()
    {
        var discover = new DiscoverViewModel();

        Assert.Equal("Ready to scan nearby stations.", discover.DiscoveryStatusText);
        discover.SetLanScanStatus("Scanning LAN… 6s remaining");
        discover.SetDirectoryBrowseStatus("Browsing directory…");
        discover.SetDirectoryBrowseStatus("Directory browse error: Request failed");
        discover.SetLanScanStatus("Scanning LAN… 5s remaining");
        Assert.Equal("Scanning LAN… 5s remaining" + Environment.NewLine +
            "Directory browse error: Request failed", discover.DiscoveryStatusText);
        discover.SetLanScanStatus("Scan complete: no stations found.");
        Assert.Equal("Scan complete: no stations found." + Environment.NewLine +
            "Directory browse error: Request failed", discover.DiscoveryStatusText);
        discover.SetDirectoryBrowseStatus(null);
        discover.SetLanScanStatus("Scanning LAN… 8s remaining");
        Assert.Equal("Scanning LAN… 8s remaining", discover.DiscoveryStatusText);
    }

    [Fact]
    public void SuccessfulDirectoryBrowseReplacesLanFeedbackWithoutBlankLine()
    {
        var discover = new DiscoverViewModel();

        discover.SetLanScanStatus("Scanning LAN… 3s remaining");
        discover.SetDirectoryBrowseStatus("Browsing directory…");
        discover.SetLanScanStatus(null);
        discover.SetDirectoryBrowseStatus("Found 27 station(s), 27 advertised endpoint(s).");
        Assert.Equal("Found 27 station(s), 27 advertised endpoint(s).", discover.DiscoveryStatusText);
        discover.SetLanScanStatus(null);
        Assert.Equal("Found 27 station(s), 27 advertised endpoint(s).", discover.DiscoveryStatusText);
    }

    [Fact]
    public void StatusBindingNotifiesOnlyWhenDisplayedTextChanges()
    {
        var discover = new DiscoverViewModel();
        var changes = new List<string?>();

        discover.PropertyChanged += (_, args) => changes.Add(args.PropertyName);
        discover.SetLanScanStatus("Scanning LAN… 8s remaining");
        discover.SetLanScanStatus("Scanning LAN… 8s remaining");
        discover.SetDirectoryBrowseStatus(null);
        discover.SetDirectoryBrowseStatus("Browsing directory…");
        Assert.Equal(new[] { nameof(DiscoverViewModel.DiscoveryStatusText),
            nameof(DiscoverViewModel.DiscoveryStatusText) }, changes);
    }
}
