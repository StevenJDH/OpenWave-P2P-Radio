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
using OpenWave.Network.Directory;
using Xunit;

namespace OpenWave.Tests.Network;

public sealed class DirectoryRegistrationPolicyTests
{
    private static readonly Uri PublicDirectory = new("https://discovery.example.com");
    private static readonly Uri LocalDirectory = new("http://127.0.0.1:5080");

    [Theory]
    [InlineData("::ffff:192.168.1.10")]
    [InlineData("::")]
    [InlineData("ff02::1")]
    [InlineData("100.64.0.0")]
    [InlineData("100.127.255.255")]
    [InlineData("192.0.2.1")]
    [InlineData("192.88.99.1")]
    [InlineData("192.168.1.10")]
    [InlineData("10.0.0.5")]
    [InlineData("172.16.8.5")]
    [InlineData("100.100.1.4")]
    [InlineData("127.0.0.1")]
    [InlineData("169.254.7.3")]
    [InlineData("203.0.113.5")]
    [InlineData("198.51.100.2")]
    [InlineData("198.18.0.1")]
    [InlineData("::1")]
    [InlineData("fc00::2")]
    [InlineData("2001:db8::7")]
    public void PublicDirectoryRejectsNonPublicAddresses(string host)
        => Assert.False(DirectoryRegistrationPolicy.CanPublish(host, PublicDirectory));

    [Theory]
    [InlineData("8.8.8.8")]
    [InlineData("1.1.1.1")]
    [InlineData("relay.example.com")]
    [InlineData("2001:4860:4860::8888")]
    public void PublicDirectoryAcceptsAdvertisedPublicCandidates(string host)
        => Assert.True(DirectoryRegistrationPolicy.CanPublish(host, PublicDirectory));

    [Theory]
    [InlineData("localhost")]
    [InlineData("caster.local")]
    [InlineData("caster.home.arpa")]
    [InlineData("caster.lan")]
    [InlineData("caster.internal")]
    [InlineData("caster")]
    public void PublicDirectoryRejectsLocalHostnames(string host)
        => Assert.False(DirectoryRegistrationPolicy.CanPublish(host, PublicDirectory));

    [Theory]
    [InlineData("http://127.0.0.1:5080")]
    [InlineData("https://192.168.1.25")]
    [InlineData("https://10.4.2.1")]
    [InlineData("https://discovery.local")]
    [InlineData("https://discovery.home.arpa")]
    public void LocalDirectoryAcceptsLanCasterAddress(string directory)
        => Assert.True(DirectoryRegistrationPolicy.CanPublish("192.168.1.20", new Uri(directory)));

    [Fact]
    public void LocalDirectoryPreservesAdvertisedStunMapping()
        => Assert.True(DirectoryRegistrationPolicy.CanPublish("8.8.8.8", LocalDirectory));

    [Theory]
    [InlineData("10.2.3.4", true)]
    [InlineData("192.168.20.5", true)]
    [InlineData("127.0.0.1", true)]
    [InlineData("8.8.8.8", false)]
    [InlineData("203.0.113.7", false)]
    public async Task CustomHttpsDirectoryFollowsItsResolvedAddress(string address, bool expected)
    {
        var directory = new Uri("https://discovery.corp.example.com");
        var allowed = await DirectoryRegistrationPolicy.CanPublishAsync("192.168.1.20", directory,
            (_, _) => Task.FromResult(new[] { IPAddress.Parse(address) }), CancellationToken.None);

        Assert.Equal(expected, allowed);
    }

    [Fact]
    public async Task MixedPrivateAndPublicDnsRecordsAreNotTrustedAsLocal()
    {
        var directory = new Uri("https://discovery.corp.example.com");
        var allowed = await DirectoryRegistrationPolicy.CanPublishAsync("192.168.1.20", directory,
            (_, _) => Task.FromResult(new[] { IPAddress.Parse("10.0.0.1"), IPAddress.Parse("1.1.1.1") }),
            CancellationToken.None);

        Assert.False(allowed);
    }

    [Fact]
    public async Task EmptyOrFailedDnsLookupDoesNotPermitPrivateEndpoint()
    {
        var directory = new Uri("https://discovery.corp.example.com");

        Assert.False(await DirectoryRegistrationPolicy.CanPublishAsync("192.168.1.20", directory,
            (_, _) => Task.FromResult(Array.Empty<IPAddress>()), CancellationToken.None));
        Assert.False(await DirectoryRegistrationPolicy.CanPublishAsync("192.168.1.20", directory,
            (_, _) => Task.FromException<IPAddress[]>(new System.Net.Sockets.SocketException()),
            CancellationToken.None));
    }

    [Fact]
    public async Task PublicStunAndPublicRelayHostNeverRequireDirectoryLookup()
    {
        var directory = new Uri("https://discovery.example.com");

        static Task<IPAddress[]> UnexpectedLookup(string _, CancellationToken __)
            => throw new InvalidOperationException("Unexpected DNS request.");

        Assert.True(await DirectoryRegistrationPolicy.CanPublishAsync("8.8.8.8", directory,
            UnexpectedLookup, CancellationToken.None));
        Assert.True(await DirectoryRegistrationPolicy.CanPublishAsync("relay.example.com", directory,
            UnexpectedLookup, CancellationToken.None));
    }

    [Fact]
    public async Task PrivateCaddyDirectoryCanBecomeEligibleAfterDnsRecovers()
    {
        var queries = 0;
        var directory = new Uri("https://private-caddy.example.com");

        Task<IPAddress[]> Resolve(string _, CancellationToken __)
            => Task.FromResult(++queries == 1
                ? new[] { IPAddress.Parse("8.8.8.8") }
                : new[] { IPAddress.Parse("192.168.1.5") });

        Assert.False(await DirectoryRegistrationPolicy.CanPublishAsync("192.168.1.20", directory,
            Resolve, CancellationToken.None));
        Assert.True(await DirectoryRegistrationPolicy.CanPublishAsync("192.168.1.20", directory,
            Resolve, CancellationToken.None));
    }

    [Theory]
    [InlineData("::ffff:10.1.2.3", true)]
    [InlineData("fd00::1", true)]
    [InlineData("2001:4860:4860::8888", false)]
    [InlineData("8.8.8.8", false)]
    public async Task PrivateEndpointRequiresEveryDirectoryAddressToBeLocal(string secondAddress, bool expected)
    {
        var allowed = await DirectoryRegistrationPolicy.CanPublishAsync("192.168.1.10", PublicDirectory,
            (_, _) => Task.FromResult(new[] { IPAddress.Loopback, IPAddress.Parse(secondAddress) }),
            TestContext.Current.CancellationToken);

        Assert.Equal(expected, allowed);
    }

    [Fact]
    public async Task UnknownDirectoryLocalityDoesNotPermitPrivateRegistration()
    {
        var ct = TestContext.Current.CancellationToken;
        const string host = "10.0.0.1";

        Assert.False(await DirectoryRegistrationPolicy.CanPublishAsync(host, PublicDirectory,
            (_, _) => Task.FromResult(Array.Empty<IPAddress>()), ct));
        Assert.False(await DirectoryRegistrationPolicy.CanPublishAsync(host, PublicDirectory,
            (_, _) => throw new SocketException((int)SocketError.HostNotFound), ct));
        Assert.False(await DirectoryRegistrationPolicy.CanPublishAsync(host, new Uri("https://8.8.8.8"),
            (_, _) => throw new InvalidOperationException("A literal address does not require DNS."), ct));
    }

    [Fact]
    public async Task Ec2RelayUsesPublicAdvertisedHostWithLoopbackRegistrationTransport()
    {
        var allowed = await DirectoryRegistrationPolicy.CanPublishAsync("radio.example.com", LocalDirectory,
            (_, _) => throw new InvalidOperationException("Loopback URL must not require DNS."),
            CancellationToken.None);

        Assert.True(allowed);
    }

    [Fact]
    public async Task LoopbackRegistrationWorksEvenWhenDiscoveryIsPubliclyProxied()
    {
        // Directory URL locality does not certify whether Caddy exposes the service.
        var directory = new Uri("http://127.0.0.1:5080");
        var permitted = await DirectoryRegistrationPolicy.CanPublishAsync("192.168.1.20", directory,
            (_, _) => throw new InvalidOperationException("Literal loopback must not resolve DNS."),
            CancellationToken.None);

        Assert.True(permitted);
    }

    [Fact]
    public void RelayMustAnnounceItsPublicListenerRatherThanCasterLanAddress()
    {
        Assert.False(DirectoryRegistrationPolicy.CanPublish("192.168.1.22", PublicDirectory));
        Assert.True(DirectoryRegistrationPolicy.CanPublish("relay.example.com", PublicDirectory));
    }

    [Theory]
    [InlineData("192.168.1.5", false)]
    [InlineData("100.90.1.1", false)]
    [InlineData("203.0.113.12", false)]
    [InlineData("8.8.8.8", true)]
    [InlineData("2606:4700:4700::1111", true)]
    [InlineData("fc00::1", false)]
    public void PublicStunMappingMustBeGloballyRoutable(string host, bool expected)
        => Assert.Equal(expected, DirectoryRegistrationPolicy.IsPublicAddress(IPAddress.Parse(host)));
}
