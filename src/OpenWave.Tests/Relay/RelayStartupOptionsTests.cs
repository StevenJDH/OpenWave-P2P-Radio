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

using OpenWave.Protocol.Identity;
using OpenWave.Relay.Configuration;
using Xunit;

namespace OpenWave.Tests.Relay;

public sealed class RelayStartupOptionsTests
{
    [Fact]
    public void InvalidInvitationIsRejectedWithoutParsingOtherOverrides()
    {
        Assert.False(RelayStartupOptions.TryParse(["--invite", "invalid", "--port", "-1"], out var options));
        Assert.Null(options);
    }

    [Fact]
    public void OptionsPreserveDefaultsAndSupportBothArgumentForms()
    {
        using var identity = StationIdentity.Create();
        string invite = identity.CreateInvite("127.0.0.1", 43120).ToUri().ToString();

        Assert.True(RelayStartupOptions.TryParse(
            ["--invite", invite, "--host=relay.example", "--name", "Test relay", "--accept-uplink"],
            out var options));

        var parsed = Assert.IsType<RelayStartupOptions>(options);

        Assert.Equal(43122, parsed.Port);
        Assert.Equal(5, parsed.MaxChildren);
        Assert.Equal(65536, parsed.PerPeerBytesPerSecond);
        Assert.Equal("relay.example", parsed.Host);
        Assert.Equal("Test relay", parsed.StationName);
        Assert.True(parsed.AcceptUplink);
        Assert.Null(parsed.DirectoryUrl);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void MissingOrBlankNameUsesProductName(string? name)
    {
        using var identity = StationIdentity.Create();
        string invite = identity.CreateInvite("127.0.0.1", 43120).ToUri().ToString();

        string[] args = name is null ? ["--invite", invite] : ["--invite", invite, "--name", name];
        Assert.True(RelayStartupOptions.TryParse(args, out var options));
        Assert.Equal("OpenWave Relay", Assert.IsType<RelayStartupOptions>(options).StationName);
    }

    [Fact]
    public void AcceptsIncreasedCapacityAndMinimumBandwidth()
    {
        using var identity = StationIdentity.Create();
        string invite = identity.CreateInvite("127.0.0.1", 43120).ToUri().ToString();

        Assert.True(RelayStartupOptions.TryParse(["--invite", invite, "--max-children", "128",
            "--peer-bytes-per-second", "16384"], out var options));

        var parsed = Assert.IsType<RelayStartupOptions>(options);

        Assert.Equal(128, parsed.MaxChildren);
        Assert.Equal(16384, parsed.PerPeerBytesPerSecond);
    }

    [Theory]
    [InlineData("--port", "65536")]
    [InlineData("--max-children", "0")]
    [InlineData("--max-children", "129")]
    [InlineData("--peer-bytes-per-second", "16383")]
    public void OutOfRangeOverridesStillThrow(string name, string value)
    {
        using var identity = StationIdentity.Create();
        string invite = identity.CreateInvite("127.0.0.1", 43120).ToUri().ToString();

        Assert.Throws<ArgumentOutOfRangeException>(() =>
            RelayStartupOptions.TryParse(["--invite", invite, name, value], out _));
    }
}
