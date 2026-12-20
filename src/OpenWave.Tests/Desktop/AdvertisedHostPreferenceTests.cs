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
using Xunit;

namespace OpenWave.Tests.Desktop;

public sealed class AdvertisedHostPreferenceTests
{
    [Fact]
    public void AutomaticHostIsDisplayedButNotSavedAndResetRedetectsLan()
    {
        string lanHost = "192.168.1.25";
        var preference = new AdvertisedHostPreference(() => lanHost);

        string? displayed = null;
        void Assign(string value)
        {
            displayed = value;
            preference.OnChanged(value); // The view model raises PropertyChanged synchronously.
        }

        preference.Restore(null, Assign);
        Assert.Equal(lanHost, displayed);
        Assert.Null(preference.GetOverride(displayed));

        Assign(" radio.example.org:9000 ");
        Assert.Equal("radio.example.org:9000", preference.GetOverride(displayed));
        Assign(" ");
        Assert.Null(preference.GetOverride(displayed));
        lanHost = "192.168.2.25";
        preference.ResetIfEmpty(displayed, Assign);
        Assert.Equal(lanHost, displayed);
        Assert.Null(preference.GetOverride(displayed));
    }

    [Fact]
    public void ManualOverrideIsRestoredEvenIfItMatchesDetectedAddress()
    {
        var preference = new AdvertisedHostPreference(() => "192.168.1.25");

        string? displayed = null;
        preference.Restore(" 192.168.1.25 ", value => displayed = value);
        Assert.Equal("192.168.1.25", displayed);
        Assert.Equal(displayed, preference.GetOverride(displayed));
        preference.ResetIfEmpty(displayed, _ => throw new InvalidOperationException("Nonempty host reset."));
    }

    [Fact]
    public void StationAndTunerPreferencesAreIndependent()
    {
        var station = new AdvertisedHostPreference(() => "192.168.1.25");
        var relay = new AdvertisedHostPreference(() => "192.168.1.25");

        string? stationHost = null;
        string? relayHost = null;
        station.Restore("caster.example.org:9000", value => stationHost = value);
        relay.Restore("relay.example.org:9001", value => relayHost = value);
        relay.ResetIfEmpty(null, value => relayHost = value);
        Assert.Equal("caster.example.org:9000", station.GetOverride(stationHost));
        Assert.Equal("192.168.1.25", relayHost);
        Assert.Null(relay.GetOverride(relayHost));
    }
}
