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


// Ignore Spelling: Uplink

using OpenWave.Network.Nodes;
using OpenWave.Network.Transport;
using OpenWave.Protocol.Identity;

namespace OpenWave.Relay.Configuration;

/// <summary>
/// Represents command-line configuration for OpenWave Relay.
/// </summary>
public sealed record RelayStartupOptions
{
    public required StationInvite Invite { get; init; }

    public int Port { get; init; }

    public int MaxChildren { get; init; }

    public int PerPeerBytesPerSecond { get; init; }

    public bool AcceptUplink { get; init; }

    public string Host { get; init; } = string.Empty;

    public string StationName { get; init; } = string.Empty;

    public string? DirectoryUrl { get; init; }

    public string? IdentityPath { get; init; }

    /// <summary>
    /// Parses relay options. An absent or invalid invitation returns false.
    /// Invalid numeric overrides still throw as before.
    /// </summary>
    public static bool TryParse(string[] args, out RelayStartupOptions? options)
    {
        if (!StationInvite.TryParse(FindOption(args, "--invite"), out var invite) || invite is null)
        {
            options = null;

            return false;
        }

        options = new RelayStartupOptions
        {
            Invite = invite,
            Port = ParseNumber(args, "--port", RadioNodeLimits.DefaultRelayPort,
                RadioNodeLimits.AutomaticPort, RadioNodeLimits.MaximumPort),
            MaxChildren = ParseNumber(args, "--max-children", RadioNodeLimits.DefaultRelayPeers,
                RadioNodeLimits.MinimumConfiguredPeers, RadioNodeLimits.MaximumDownstreamPeers),
            PerPeerBytesPerSecond = ParseNumber(args, "--peer-bytes-per-second",
                RadioNodeLimits.DefaultPeerBytesPerSecond, RadioNodeLimits.MinimumPeerBytesPerSecond,
                RadioNodeLimits.MaximumPeerBytesPerSecond),
            AcceptUplink = args.Contains("--accept-uplink", StringComparer.Ordinal),
            Host = FindOption(args, "--host") ?? NetworkAddresses.PreferredLanAddress(),
            StationName = NormalizeName(FindOption(args, "--name")),
            DirectoryUrl = FindOption(args, "--directory"),
            IdentityPath = FindOption(args, "--identity-path") ?? Environment.GetEnvironmentVariable("OPENWAVE_RELAY_IDENTITY_PATH")
        };

        return true;
    }

    private static string NormalizeName(string? name)
    {
        string value = string.IsNullOrWhiteSpace(name) ? "OpenWave Relay" : name.Trim();

        return value[..Math.Min(value.Length, 80)];
    }

    private static string? FindOption(string[] args, string name)
    {
        string prefix = $"{name}=";

        for (var index = 0; index < args.Length; index++)
        {
            if (args[index].StartsWith(prefix, StringComparison.Ordinal))
            {
                return args[index][prefix.Length..];
            }

            if (args[index] == name && index + 1 < args.Length)
            {
                return args[index + 1];
            }
        }

        return null;
    }

    private static int ParseNumber(string[] args, string name, int defaultValue, int min, int max)
    {
        string? text = FindOption(args, name);

        if (text is null)
        {
            return defaultValue;
        }

        if (!int.TryParse(text, out var value) || value < min || value > max)
        {
            throw new ArgumentOutOfRangeException(name, $"Expected a number between {min} and {max}.");
        }

        return value;
    }
}
