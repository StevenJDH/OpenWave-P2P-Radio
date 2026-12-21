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

using System.Globalization;
using OpenWave.Media.Playback;
using OpenWave.Network.Nodes;
using OpenWave.Network.Transport;

namespace OpenWave.Caster.Configuration;

/// <summary>
/// Validated command-line configuration for one headless RECAST station.
/// </summary>
public sealed record CasterStartupOptions
{
    public required string Source { get; init; }
    public required RecastSourceKind SourceKind { get; init; }
    public bool Shuffle { get; init; }
    public bool Repeat { get; init; }
    public required string StationName { get; init; }
    public required string Host { get; init; }
    public int Port { get; init; }
    public int? AdvertisedPort { get; init; }
    public int MaxChildren { get; init; }
    public int PerPeerBytesPerSecond { get; init; }
    public Uri? DirectoryUrl { get; init; }
    public string? IdentityPath { get; init; }
    public string? UplinkHost { get; init; }
    public int UplinkPort { get; init; }
    public string? StunHost { get; init; }
    public int StunPort { get; init; }
    public bool AdvertiseStun { get; init; }

    private static readonly HashSet<string> Flags = new(StringComparer.Ordinal)
        { "--shuffle", "--repeat", "--stun-advertise" };
    private static readonly HashSet<string> Values = new(StringComparer.Ordinal)
    {
        "--source", "--name", "--host", "--port", "--advertised-port", "--max-children",
        "--peer-bytes-per-second", "--directory", "--identity-path", "--uplink-host", "--uplink-port",
        "--stun-host", "--stun-port"
    };

    public static CasterStartupOptions Parse(string[] args)
    {
        var options = ParseArguments(args);
        string source = Get(options, "--source") ?? throw new ArgumentException("--source is required.");
        string? uplinkHost = OptionalHost(Get(options, "--uplink-host") ?? Environment.GetEnvironmentVariable("OPENWAVE_REVERSE_UPLINK_HOST"), "--uplink-host");
        string? stunHost = OptionalHost(Get(options, "--stun-host") ?? Environment.GetEnvironmentVariable("OPENWAVE_STUN_HOST"), "--stun-host");
        string? advertisedPort = Get(options, "--advertised-port");

        return new CasterStartupOptions
        {
            Source = source,
            SourceKind = DetectSourceKind(source),
            Shuffle = options.ContainsKey("--shuffle"),
            Repeat = options.ContainsKey("--repeat"),
            StationName = NormalizeName(Get(options, "--name")),
            Host = ValidateHost(Get(options, "--host") ?? NetworkAddresses.PreferredLanAddress(), "--host"),
            Port = ParseNumber(Get(options, "--port"), "--port", RadioNodeLimits.DefaultCasterPort,
                RadioNodeLimits.AutomaticPort, RadioNodeLimits.MaximumPort),
            AdvertisedPort = advertisedPort is null ? null : ParsePort(advertisedPort, "--advertised-port", RadioNodeLimits.DefaultCasterPort),
            MaxChildren = ParseNumber(Get(options, "--max-children"), "--max-children", RadioNodeLimits.DefaultDesktopPeers,
                RadioNodeLimits.MinimumConfiguredPeers, RadioNodeLimits.MaximumDownstreamPeers),
            PerPeerBytesPerSecond = ParseNumber(Get(options, "--peer-bytes-per-second"), "--peer-bytes-per-second",
                RadioNodeLimits.DefaultPeerBytesPerSecond, RadioNodeLimits.MinimumPeerBytesPerSecond, RadioNodeLimits.MaximumPeerBytesPerSecond),
            DirectoryUrl = ParseDirectory(Get(options, "--directory")),
            IdentityPath = Get(options, "--identity-path") ?? Environment.GetEnvironmentVariable("OPENWAVE_CASTER_IDENTITY_PATH"),
            UplinkHost = uplinkHost,
            UplinkPort = ParsePort(Get(options, "--uplink-port") ?? Environment.GetEnvironmentVariable("OPENWAVE_REVERSE_UPLINK_PORT"), "--uplink-port", RadioNodeLimits.DefaultRelayPort),
            StunHost = stunHost,
            StunPort = ParsePort(Get(options, "--stun-port") ?? Environment.GetEnvironmentVariable("OPENWAVE_STUN_PORT"), "--stun-port", RadioNodeLimits.DefaultStunPort),
            AdvertiseStun = options.ContainsKey("--stun-advertise") || Environment.GetEnvironmentVariable("OPENWAVE_STUN_ADVERTISE") == "1"
        };
    }

    private static Dictionary<string, string?> ParseArguments(string[] args)
    {
        var values = new Dictionary<string, string?>(StringComparer.Ordinal);

        for (var index = 0; index < args.Length; index++)
        {
            string argument = args[index];
            var equal = argument.IndexOf('=');
            string name = equal < 0 ? argument : argument[..equal];
            string? value = ReadArgumentValue(args, ref index, name, equal);

            if (!values.TryAdd(name, value))
            {
                throw new ArgumentException($"Duplicate option: {name}.");
            }
        }

        return values;
    }

    private static string? ReadArgumentValue(string[] args, ref int index, string name, int equal)
    {
        if (Flags.Contains(name))
        {
            if (equal >= 0)
            {
                throw new ArgumentException($"{name} does not accept a value.");
            }

            return null;
        }

        if (!Values.Contains(name))
        {
            throw new ArgumentException($"Unknown option: {name}.");
        }

        string? value = null;

        if (equal >= 0)
        {
            value = args[index][(equal + 1)..];
        }
        else if (index + 1 < args.Length)
        {
            value = args[++index];
        }

        if (string.IsNullOrWhiteSpace(value) || (equal < 0 && value.StartsWith("--", StringComparison.Ordinal)))
        {
            throw new ArgumentException($"{name} requires a value.");
        }

        return value;
    }

    private static string? Get(Dictionary<string, string?> options, string name)
        => options.GetValueOrDefault(name);

    private static RecastSourceKind DetectSourceKind(string source)
    {
        if (Directory.Exists(source))
        {
            return RecastSourceKind.Folder;
        }

        string extension = Path.GetExtension(source);

        return extension.Equals(".m3u", StringComparison.OrdinalIgnoreCase) ||
            extension.Equals(".m3u8", StringComparison.OrdinalIgnoreCase)
            ? RecastSourceKind.M3uPlaylist : RecastSourceKind.SingleAudioFile;
    }

    private static string NormalizeName(string? name)
    {
        string value = string.IsNullOrWhiteSpace(name) ? "OpenWave Station" : name.Trim();

        return value[..Math.Min(value.Length, 80)];
    }

    private static string ValidateHost(string host, string option)
    {
        host = host.Trim();

        if (host.Length is < 1 or > 253 || host.Any(char.IsWhiteSpace) ||
            Uri.CheckHostName(host) is not (UriHostNameType.Dns or UriHostNameType.IPv4))
        {
            throw new ArgumentException($"{option} must be an IPv4 address or hostname (specify its port separately).");
        }

        return host;
    }

    private static string? OptionalHost(string? host, string option)
        => string.IsNullOrWhiteSpace(host) ? null : ValidateHost(host, option);

    private static int ParsePort(string? value, string option, int fallback)
        => ParseNumber(value, option, fallback, RadioNodeLimits.MinimumPort, RadioNodeLimits.MaximumPort);

    private static int ParseNumber(string? value, string option, int fallback, int minimum, int maximum)
    {
        if (value is null)
        {
            return fallback;
        }

        if (!int.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out var number) || number < minimum || number > maximum)
        {
            throw new ArgumentOutOfRangeException(option, $"Expected a number between {minimum} and {maximum}.");
        }

        return number;
    }

    private static Uri? ParseDirectory(string? value)
    {
        if (value is null)
        {
            return null;
        }

        if (!Uri.TryCreate(value, UriKind.Absolute, out var uri) ||
            (uri.Scheme != Uri.UriSchemeHttps && !(uri.Scheme == Uri.UriSchemeHttp && uri.IsLoopback)))
        {
            throw new ArgumentException("--directory must use HTTPS except on localhost.");
        }

        return uri;
    }
}
