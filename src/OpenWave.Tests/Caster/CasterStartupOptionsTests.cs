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

using OpenWave.Caster.Configuration;
using OpenWave.Media.Playback;
using OpenWave.Persistence;
using OpenWave.Persistence.Infrastructure;
using Xunit;

namespace OpenWave.Tests.Caster;

public sealed class CasterStartupOptionsTests
{
    [Fact]
    public void ParsesHeadlessStationOptions()
    {
        var options = CasterStartupOptions.Parse(["--source", "station.m3u8", "--name", "My station",
            "--host=127.0.0.1", "--port", "0", "--advertised-port", "43120", "--max-children", "5",
            "--peer-bytes-per-second", "65536", "--shuffle", "--repeat", "--directory", "http://localhost:5080",
            "--identity-path", "my-identity.txt", "--uplink-host", "relay.example.com", "--uplink-port", "43122",
            "--stun-host", "stun.example.com", "--stun-port", "3478", "--stun-advertise"]);

        Assert.Equal(RecastSourceKind.M3uPlaylist, options.SourceKind);
        Assert.Equal("station.m3u8", options.Source);
        Assert.Equal("My station", options.StationName);
        Assert.Equal("127.0.0.1", options.Host);
        Assert.Equal(0, options.Port);
        Assert.Equal(43120, options.AdvertisedPort);
        Assert.Equal(5, options.MaxChildren);
        Assert.Equal(65536, options.PerPeerBytesPerSecond);
        Assert.True(options.Shuffle);
        Assert.True(options.Repeat);
        Assert.Equal(new Uri("http://localhost:5080"), options.DirectoryUrl);
        Assert.Equal("my-identity.txt", options.IdentityPath);
        Assert.Equal("relay.example.com", options.UplinkHost);
        Assert.Equal(43122, options.UplinkPort);
        Assert.Equal("stun.example.com", options.StunHost);
        Assert.Equal(3478, options.StunPort);
        Assert.True(options.AdvertiseStun);
    }

    [Fact]
    public void AcceptsIncreasedCapacityAndMinimumBandwidth()
    {
        var options = CasterStartupOptions.Parse(["--source", "audio.mp3", "--host", "127.0.0.1",
            "--max-children", "128", "--peer-bytes-per-second", "16384"]);

        Assert.Equal(128, options.MaxChildren);
        Assert.Equal(16384, options.PerPeerBytesPerSecond);
    }

    [Theory]
    [InlineData("--port", "65536")]
    [InlineData("--advertised-port", "0")]
    [InlineData("--max-children", "0")]
    [InlineData("--max-children", "129")]
    [InlineData("--peer-bytes-per-second", "100")]
    [InlineData("--peer-bytes-per-second", "16383")]
    [InlineData("--host", "127.0.0.1:43120")]
    [InlineData("--directory", "http://example.com")]
    [InlineData("--uplink-port", "0")]
    [InlineData("--stun-port", "0")]
    [InlineData("--unknown", "value")]
    public void RejectsInvalidOverrides(string name, string value)
        => Assert.ThrowsAny<ArgumentException>(() => CasterStartupOptions.Parse(["--source", "audio.mp3", name, value]));

    [Fact]
    public void MissingValuesAndDuplicateOptionsAreRejected()
    {
        Assert.Throws<ArgumentException>(() => CasterStartupOptions.Parse([]));
        Assert.Throws<ArgumentException>(() => CasterStartupOptions.Parse(["--source", "--repeat"]));
        Assert.Throws<ArgumentException>(() => CasterStartupOptions.Parse(["--source", "a.mp3", "--source=b.mp3"]));
        Assert.Throws<ArgumentException>(() => CasterStartupOptions.Parse(["--source", "a.mp3", "--repeat=false"]));
    }

    [Fact]
    public void HeadlessCasterMetadataComesFromItsOwnAssembly()
    {
        var metadata = ApplicationMetadata.FromAssembly(typeof(CasterStartupOptions).Assembly);

        Assert.Equal("OpenWave Caster", metadata.Product);
        Assert.Equal("openwave-caster", metadata.ExecutableName);
        Assert.Equal("https://github.com/StevenJDH/OpenWave-P2P-Radio", metadata.RepositoryUrl);
    }

    [Fact]
    public void ExplicitCasterIdentityPathIsPreserved()
    {
        string path = Path.Combine(Path.GetTempPath(), $"openwave-caster-test-{Guid.NewGuid():N}", "identity.txt");

        Assert.Equal(Path.GetFullPath(path), StationIdentityStore.ForCaster(path).Path);
        Assert.False(Directory.Exists(Path.GetDirectoryName(path)));
    }
}
