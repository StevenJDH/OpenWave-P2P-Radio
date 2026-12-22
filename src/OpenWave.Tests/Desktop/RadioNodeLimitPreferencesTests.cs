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

using OpenWave.Desktop.Models;
using OpenWave.Desktop.Services;
using OpenWave.Desktop.ViewModels;
using OpenWave.Network.Nodes;
using Xunit;

namespace OpenWave.Tests.Desktop;

public sealed class RadioNodeLimitPreferencesTests
{
    [Fact]
    public void DefaultsAndEditorRangesComeFromSharedLimits()
    {
        var settings = new DesktopPreferences();
        var caster = new CasterViewModel();
        var relay = new RelayViewModel();

        Assert.Equal(RadioNodeLimits.DefaultDesktopPeers, settings.CasterMaxPeers);
        Assert.Equal(RadioNodeLimits.DefaultDesktopPeers, settings.TunerRelayMaxPeers);
        Assert.Equal(RadioNodeLimits.DefaultPeerKiBPerSecond, settings.CasterPeerKiBPerSecond);
        Assert.Equal(RadioNodeLimits.DefaultPeerKiBPerSecond, settings.TunerRelayPeerKiBPerSecond);
        Assert.Equal(128, RadioNodeLimits.MaximumDownstreamPeers);
        Assert.Equal(16, RadioNodeLimits.MinimumPeerKiBPerSecond);
        Assert.Equal((decimal)RadioNodeLimits.MaximumDownstreamPeers, CasterViewModel.MaximumPeers);
        Assert.Equal((decimal)RadioNodeLimits.MinimumPeerKiBPerSecond, CasterViewModel.MinimumPeerBandwidth);
        Assert.Equal((decimal)RadioNodeLimits.MaximumPeerKiBPerSecond, RelayViewModel.MaximumPeerBandwidth);
        Assert.Equal((decimal)RadioNodeLimits.MinimumPeerKiBPerSecond, RelayViewModel.MinimumPeerBandwidth);
    }

    [Theory]
    [InlineData(false, false, 0, 3, "Join a station to start relaying.")]
    [InlineData(true, false, 0, 3, "Waiting for verified station audio.")]
    [InlineData(true, true, 0, 3, "Ready to relay")]
    [InlineData(true, true, 2, 3, "Relaying audio")]
    [InlineData(true, true, 16, 16, "Relaying audio")]
    [InlineData(true, true, 35, 50, "Relaying audio")]
    public void RelayDashboardUsesTypedStateAndCapacity(bool running, bool ready, int peers, int capacity, string text)
    {
        var status = new RelayStatusPresentation(running, ready, peers, capacity, 43122,
            "192.168.1.105:43122", "LAN endpoint. Internet reachability is not established.");

        Assert.Equal(!running, status.IsIdle);
        Assert.Equal(running && !ready, status.IsWaiting);
        Assert.Equal(running && ready, status.IsReady);
        Assert.Equal(text, status.Text);
        Assert.Equal(peers, status.ConnectedPeers);
        Assert.Equal(capacity, status.PeerCapacity);
        Assert.Equal(43122, status.ListeningPort);
        Assert.Equal("192.168.1.105:43122", status.EndpointAddress);
    }

    [Fact]
    public void RelayDashboardNotifiesOnChangedSnapshotOnly()
    {
        var relay = new RelayViewModel();
        var changes = new List<string?>();

        relay.PropertyChanged += (_, args) => changes.Add(args.PropertyName);

        var active = new RelayStatusPresentation(true, true, 2, 3, 43122, "192.168.1.105:43122", "LAN endpoint.");

        relay.Status = active;
        relay.Status = active with { };
        Assert.Equal(new[] { nameof(RelayViewModel.Status) }, changes);
        relay.Status = RelayStatusPresentation.Idle(3);
        Assert.Equal(2, changes.Count);
        Assert.True(relay.Status.IsIdle);
        Assert.Equal(0, relay.Status.ConnectedPeers);
        Assert.Empty(relay.Status.EndpointAddress);
    }

    [Fact]
    public void ExistingSettingsWithoutNewFieldsLoadDefaultsAndNewValuesRoundTrip()
    {
        string folder = Path.Combine(Path.GetTempPath(), $"OpenWave-Limits-{Guid.NewGuid():N}");

        Directory.CreateDirectory(folder);

        try
        {
            string path = Path.Combine(folder, "settings.json");

            File.WriteAllText(path, "{\"tunerRelayMaxPeers\":5}");

            var store = new DesktopPreferencesStore(path);
            var settings = store.Load(out var warning);

            Assert.Null(warning);
            Assert.Equal(5, settings.TunerRelayMaxPeers);
            Assert.Equal(RadioNodeLimits.DefaultPeerKiBPerSecond, settings.CasterPeerKiBPerSecond);
            Assert.Equal(RadioNodeLimits.DefaultPeerKiBPerSecond, settings.TunerRelayPeerKiBPerSecond);
            settings.CasterMaxPeers = 7;
            settings.CasterPeerKiBPerSecond = 128;
            settings.TunerRelayPeerKiBPerSecond = 32;
            store.Save(settings);

            var restored = store.Load();

            Assert.Equal(7, restored.CasterMaxPeers);
            Assert.Equal(128, restored.CasterPeerKiBPerSecond);
            Assert.Equal(32, restored.TunerRelayPeerKiBPerSecond);
        }
        finally
        {
            Directory.Delete(folder, recursive: true);
        }
    }
}
