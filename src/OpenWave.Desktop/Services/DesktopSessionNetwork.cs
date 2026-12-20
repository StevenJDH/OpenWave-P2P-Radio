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

using System.Globalization;
using OpenWave.Network.Discovery;
using OpenWave.Network.Nodes;

namespace OpenWave.Desktop.Services;

/// <summary>
/// Network configuration and LAN discovery shared by the desktop Caster and Tuner.
/// </summary>
internal sealed record DesktopSessionNetwork
{
    private static readonly string DefaultStunPort = RadioNodeLimits.DefaultStunPort.ToString(CultureInfo.InvariantCulture);

    internal int CasterPort { get; init; } = RadioNodeLimits.DefaultCasterPort;
    internal int RelayPort { get; init; } = RadioNodeLimits.DefaultRelayPort;

    internal string? StunHost { get; init; }
    internal string StunPort { get; init; } = DefaultStunPort;
    internal bool AdvertiseStun { get; init; }
    internal bool PersistentStun => AdvertiseStun && !string.IsNullOrWhiteSpace(StunHost);

    internal string? ReverseUplinkHost { get; init; }
    internal string? ReverseUplinkPort { get; init; }
    internal string? RelayIdentityPath { get; init; }

    internal Func<CancellationToken, IAsyncEnumerable<StationAnnouncement>> ListenAsync { get; init; } = LanDiscovery.ListenAsync;
    internal LanAdvertiser AdvertiseAsync { get; init; } = LanDiscovery.AdvertiseAsync;

    internal bool TryGetStunPort(out int port)
        => int.TryParse(StunPort, out port) && port is >= RadioNodeLimits.MinimumPort and <= RadioNodeLimits.MaximumPort;

    internal static DesktopSessionNetwork FromEnvironment() => new()
    {
        StunHost = Environment.GetEnvironmentVariable("OPENWAVE_STUN_HOST"),
        StunPort = Environment.GetEnvironmentVariable("OPENWAVE_STUN_PORT") ?? DefaultStunPort,
        AdvertiseStun = Environment.GetEnvironmentVariable("OPENWAVE_STUN_ADVERTISE") == "1",
        ReverseUplinkHost = Environment.GetEnvironmentVariable("OPENWAVE_REVERSE_UPLINK_HOST"),
        ReverseUplinkPort = Environment.GetEnvironmentVariable("OPENWAVE_REVERSE_UPLINK_PORT"),
        RelayIdentityPath = Environment.GetEnvironmentVariable("OPENWAVE_TUNER_RELAY_IDENTITY_PATH")
    };
}
