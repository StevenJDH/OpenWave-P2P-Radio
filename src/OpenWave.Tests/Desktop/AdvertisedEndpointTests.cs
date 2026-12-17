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
using OpenWave.Desktop.Infrastructure;
using OpenWave.Protocol.Identity;
using Xunit;

namespace OpenWave.Tests.Desktop;

public sealed class AdvertisedEndpointTests
{
    [Theory]
    [InlineData("foobar.com", "foobar.com", 43120)]
    [InlineData(" foobar.com:9000 ", "foobar.com", 9000)]
    [InlineData("192.168.1.50:50000", "192.168.1.50", 50000)]
    [InlineData("192.168.1.50", "192.168.1.50", 43120)]
    [InlineData("localhost:1", "localhost", 1)]
    [InlineData("relay.example.com:65535", "relay.example.com", 65535)]
    public void ManualEndpointSeparatesHostAndPort(string input, string host, int port)
    {
        Assert.True(AdvertisedEndpoint.TryParse(input, 43120, out var endpoint));
        Assert.Equal(host, endpoint!.Host);
        Assert.Equal(port, endpoint.Port);
    }

    [Theory]
    [InlineData(43120)]
    [InlineData(43122)]
    [InlineData(53000)]
    public void BareHostUsesSuppliedDefaultPort(int defaultPort)
    {
        Assert.True(AdvertisedEndpoint.TryParse("radio.example.org", defaultPort, out var endpoint));
        Assert.Equal(defaultPort, endpoint!.Port);
    }

    [Fact]
    public void ManualPortIsEncodedInTheSeparateInvitationParameter()
    {
        using var identity = StationIdentity.Create();

        Assert.True(AdvertisedEndpoint.TryParse("foobar.com:9000", 43120, out var endpoint));

        var uri = identity.CreateInvite(endpoint!.Host, endpoint.Port).ToUri();

        Assert.True(StationInvite.TryParse(uri.ToString(), out var parsed));
        Assert.Equal("foobar.com", parsed!.Host);
        Assert.Equal(9000, parsed.Port);
    }

    [Theory]
    [InlineData("")]
    [InlineData("  ")]
    [InlineData(":9000")]
    [InlineData("foobar.com:")]
    [InlineData("foobar.com:0")]
    [InlineData("foobar.com:65536")]
    [InlineData("foobar.com:-1")]
    [InlineData("foobar.com:+9000")]
    [InlineData("foobar.com:abc")]
    [InlineData("foobar.com:9000:9001")]
    [InlineData("https://foobar.com:9000")]
    [InlineData("foobar.com/path")]
    [InlineData("user@foobar.com")]
    [InlineData("foo bar.com:9000")]
    [InlineData("[::1]:9000")]
    public void InvalidEndpointIsRejected(string input)
        => Assert.False(AdvertisedEndpoint.TryParse(input, 43120, out _));

    [Fact]
    public void InvalidDefaultPortIsRejected()
    {
        Assert.False(AdvertisedEndpoint.TryParse("foobar.com", 0, out _));
        Assert.False(AdvertisedEndpoint.TryParse("foobar.com", 65536, out _));
        Assert.False(AdvertisedEndpoint.TryParse(null, 43120, out _));
    }

    [Fact]
    public void AdvertisedStunMappingReplacesBothFallbackFields()
    {
        var manual = new AdvertisedEndpoint("foobar.com", 9000);
        var mapped = new IPEndPoint(IPAddress.Parse("8.8.8.8"), 54321);
        var result = AdvertisedEndpoint.Select(manual, mapped);

        Assert.Equal("8.8.8.8", result.Host);
        Assert.Equal(54321, result.Port);
        Assert.Equal("foobar.com", manual.Host);
        Assert.Equal(9000, manual.Port);
    }

    [Fact]
    public void WithoutAdvertisedStunMappingManualOrAutomaticFallbackIsPreserved()
    {
        var manual = new AdvertisedEndpoint("foobar.com", 9000);
        var automatic = new AdvertisedEndpoint("192.168.1.50", 43120);

        Assert.Same(manual, AdvertisedEndpoint.Select(manual, null));
        Assert.Same(automatic, AdvertisedEndpoint.Select(automatic, null));
    }

    [Fact]
    public void AdvertisedStunMappingAlsoOverridesAutomaticFallback()
    {
        var automatic = new AdvertisedEndpoint("192.168.1.50", 43120);
        var mapped = new IPEndPoint(IPAddress.Parse("1.1.1.1"), 60000);
        var result = AdvertisedEndpoint.Select(automatic, mapped);

        Assert.Equal("1.1.1.1", result.Host);
        Assert.Equal(60000, result.Port);
    }
}
