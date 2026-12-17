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

using System.Net;
using System.Net.Sockets;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.HttpOverrides;

namespace OpenWave.Discovery.Infrastructure;

/// <summary>
/// Processes one X-Forwarded-For hop only when the immediate peer belongs to
/// an explicitly trusted IP or CIDR. Untrusted connections retain their socket IP.
/// </summary>
internal sealed class TrustedDiscoveryProxies
{
    internal const string SettingName = "OPENWAVE_DISCOVERY_TRUSTED_PROXIES";
    private const int MaxEntries = 64;
    private readonly List<IPAddress> _addresses = new();
    private readonly List<System.Net.IPNetwork> _networks = new();

    private TrustedDiscoveryProxies()
    {
        // Construction is restricted to the factory methods.
    }

    internal static TrustedDiscoveryProxies? FromEnvironment() => Create(
        Environment.GetEnvironmentVariable(SettingName),
        IsEnabled("ASPNETCORE_FORWARDEDHEADERS_ENABLED") ||
        IsEnabled("DOTNET_FORWARDEDHEADERS_ENABLED") ||
        IsEnabled("ForwardedHeaders_Enabled"));

    private static bool IsEnabled(string name) =>
        bool.TryParse(Environment.GetEnvironmentVariable(name), out var enabled) && enabled;

    internal static TrustedDiscoveryProxies? Create(string? configuration,
        bool unrestrictedForwardingEnabled = false)
    {
        if (configuration is null)
        {
            return null;
        }

        if (unrestrictedForwardingEnabled)
        {
            throw new InvalidOperationException(
                $"{SettingName} must not be combined with unrestricted " +
                "ASPNETCORE_FORWARDEDHEADERS_ENABLED (or its aliases). Use one mode only.");
        }

        var entries = configuration.Split([',', ';'], StringSplitOptions.TrimEntries);

        if (entries.Length is 0 or > MaxEntries || entries.Any(string.IsNullOrEmpty))
        {
            throw InvalidConfiguration();
        }

        var result = new TrustedDiscoveryProxies();

        foreach (var entry in entries)
        {
            if (entry.Contains('/'))
            {
                if (!System.Net.IPNetwork.TryParse(entry, out var network) ||
                    network.PrefixLength == 0 ||
                    (network.BaseAddress.IsIPv4MappedToIPv6 && network.PrefixLength <= 96))
                {
                    throw InvalidConfiguration();
                }

                result.AddNetwork(network);
            }
            else
            {
                if (!IPAddress.TryParse(entry, out var address) ||
                    address.Equals(IPAddress.Any) || address.Equals(IPAddress.IPv6Any) ||
                    address.Equals(IPAddress.None) || address.Equals(IPAddress.IPv6None))
                {
                    throw InvalidConfiguration();
                }

                result.AddAddress(address);
            }
        }

        return result;
    }

    private static InvalidOperationException InvalidConfiguration() => new(
        $"{SettingName} must contain 1-{MaxEntries} comma- or semicolon-separated " +
        "IP addresses or CIDR ranges, excluding empty entries and catch-all ranges.");

    private void AddAddress(IPAddress address)
    {
        if (!_addresses.Contains(address))
        {
            _addresses.Add(address);
        }

        // Dual-mode sockets may expose IPv4 peers as IPv4-mapped IPv6.
        if (address.AddressFamily == AddressFamily.InterNetwork)
        {
            var mapped = address.MapToIPv6();

            if (!_addresses.Contains(mapped))
            {
                _addresses.Add(mapped);
            }
        }
    }

    private void AddNetwork(System.Net.IPNetwork network)
    {
        if (!_networks.Contains(network))
        {
            _networks.Add(network);
        }

        if (network.BaseAddress.AddressFamily == AddressFamily.InterNetwork)
        {
            var mapped = new System.Net.IPNetwork(
                network.BaseAddress.MapToIPv6(), network.PrefixLength + 96);

            if (!_networks.Contains(mapped))
            {
                _networks.Add(mapped);
            }
        }
    }

    internal void Configure(ForwardedHeadersOptions options)
    {
        // Accept client IP and scheme only from explicitly trusted immediate proxies.
        // Never trust forwarded hosts or process additional hops.
        options.ForwardedHeaders =
            ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto;
        options.ForwardLimit = 1;
        options.KnownProxies.Clear();
        options.KnownIPNetworks.Clear();

        foreach (var address in _addresses)
        {
            options.KnownProxies.Add(address);
        }

        foreach (var network in _networks)
        {
            options.KnownIPNetworks.Add(network);
        }
    }
}
