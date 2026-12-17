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
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Xunit;
using OpenWave.Discovery.Infrastructure;

namespace OpenWave.Tests.Discovery;

public sealed class TrustedDiscoveryProxiesTests
{
    [Fact]
    public void ConfigurationIsOptionalButRejectsInvalidOrUnsafeEntries()
    {
        Assert.Null(TrustedDiscoveryProxies.Create(null));

        foreach (var invalid in new[]
        {
            "", " ", "not-an-ip", "0.0.0.0", "::", "0.0.0.0/0", "::/0",
            "::ffff:0:0/96", "10.0.0.1,", ",10.0.0.1", "10.0.0.1,,10.0.0.2",
            "10.0.0.0/33", "10.0.0.0/-1", "10.0.0.0/24,garbage"
        })
        {
            Assert.Throws<InvalidOperationException>(() => TrustedDiscoveryProxies.Create(invalid));
        }

        Assert.NotNull(TrustedDiscoveryProxies.Create("127.0.0.1"));
        Assert.NotNull(TrustedDiscoveryProxies.Create("2001:db8::1"));
        Assert.NotNull(TrustedDiscoveryProxies.Create("10.244.0.0/16"));
        Assert.NotNull(TrustedDiscoveryProxies.Create("2001:db8:1234::/48"));
        Assert.Throws<InvalidOperationException>(() => TrustedDiscoveryProxies.Create(
            string.Join(',', Enumerable.Repeat("10.0.0.1", 65))));
    }

    [Fact]
    public void RestrictiveAndUnrestrictedModesCannotBeCombined()
    {
        Assert.Null(TrustedDiscoveryProxies.Create(null, unrestrictedForwardingEnabled: true));
        Assert.Throws<InvalidOperationException>(() => TrustedDiscoveryProxies.Create(
            "172.17.0.1", unrestrictedForwardingEnabled: true));
    }

    [Fact]
    public void ExactAddressesAndCidrsBothSupportIpv4MappedIpv6()
    {
        var proxies = TrustedDiscoveryProxies.Create(
            "172.17.0.1,10.244.1.0/24 ; 2001:db8:1234::/48,2001:db8::7")!;
        var options = new ForwardedHeadersOptions();

        proxies.Configure(options);
        Assert.Equal(
            ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto,
            options.ForwardedHeaders);
        Assert.Equal(1, options.ForwardLimit);
        Assert.Contains(IPAddress.Parse("172.17.0.1"), options.KnownProxies);
        Assert.Contains(IPAddress.Parse("::ffff:172.17.0.1"), options.KnownProxies);
        Assert.Contains(IPAddress.Parse("2001:db8::7"), options.KnownProxies);
        Assert.Contains(options.KnownIPNetworks, n => n.Contains(IPAddress.Parse("10.244.1.90")));
        Assert.Contains(options.KnownIPNetworks, n => n.Contains(IPAddress.Parse("::ffff:10.244.1.90")));
        Assert.Contains(options.KnownIPNetworks, n => n.Contains(IPAddress.Parse("2001:db8:1234::9")));
        Assert.DoesNotContain(IPAddress.Parse("172.17.0.2"), options.KnownProxies);
        Assert.DoesNotContain(options.KnownIPNetworks, n => n.Contains(IPAddress.Parse("10.244.2.1")));
    }

    [Theory]
    [InlineData("172.17.0.1", "198.51.100.10", "198.51.100.10")]
    [InlineData("172.17.0.2", "198.51.100.20", "172.17.0.2")]
    [InlineData("10.244.1.20", "198.51.100.30", "198.51.100.30")]
    [InlineData("10.244.2.20", "198.51.100.40", "10.244.2.20")]
    [InlineData("::ffff:10.244.1.21", "198.51.100.50", "198.51.100.50")]
    [InlineData("2001:db8:1234::42", "198.51.100.60", "198.51.100.60")]
    [InlineData("2001:db8:9999::42", "198.51.100.70", "2001:db8:9999::42")]
    public async Task MiddlewareOnlyTrustsConfiguredImmediatePeers(
        string socketIp, string forwardedIp, string expectedIp)
    {
        var proxies = TrustedDiscoveryProxies.Create(
            "172.17.0.1,10.244.1.0/24,2001:db8:1234::/48")!;
        var options = new ForwardedHeadersOptions();

        proxies.Configure(options);

        var context = new DefaultHttpContext();

        context.Connection.RemoteIpAddress = IPAddress.Parse(socketIp);
        context.Request.Headers["X-Forwarded-For"] = forwardedIp;

        var middleware = new ForwardedHeadersMiddleware(
            _ => Task.CompletedTask, NullLoggerFactory.Instance, Options.Create(options));

        await middleware.Invoke(context);
        Assert.Equal(IPAddress.Parse(expectedIp), context.Connection.RemoteIpAddress);
    }

    [Theory]
    [InlineData("172.17.0.1", "https")]
    [InlineData("172.17.0.2", "http")]
    [InlineData("::ffff:10.244.1.20", "https")]
    [InlineData("10.244.2.20", "http")]
    public async Task MiddlewareForwardsSchemeOnlyFromTrustedImmediatePeers(
        string socketIp, string expectedScheme)
    {
        var proxies = TrustedDiscoveryProxies.Create("172.17.0.1,10.244.1.0/24")!;
        var options = new ForwardedHeadersOptions();

        proxies.Configure(options);

        var context = new DefaultHttpContext();

        context.Connection.RemoteIpAddress = IPAddress.Parse(socketIp);
        context.Request.Scheme = "http";
        context.Request.Host = new HostString("discovery.internal:5080");
        context.Request.Headers["X-Forwarded-For"] = "198.51.100.10";
        context.Request.Headers["X-Forwarded-Proto"] = "https";
        context.Request.Headers["X-Forwarded-Host"] = "forged.example";

        var middleware = new ForwardedHeadersMiddleware(
            _ => Task.CompletedTask, NullLoggerFactory.Instance, Options.Create(options));

        await middleware.Invoke(context);

        Assert.Equal(expectedScheme, context.Request.Scheme);
        Assert.Equal("discovery.internal:5080", context.Request.Host.Value);
    }

    [Fact]
    public async Task OnlyMostRecentForwardedHopIsUsed()
    {
        var proxies = TrustedDiscoveryProxies.Create("10.244.1.0/24")!;
        var options = new ForwardedHeadersOptions();

        proxies.Configure(options);

        var context = new DefaultHttpContext();

        context.Connection.RemoteIpAddress = IPAddress.Parse("10.244.1.20");
        context.Request.Headers["X-Forwarded-For"] = "198.51.100.10, 198.51.100.20";
        context.Request.Headers["X-Forwarded-Proto"] = "http, https";

        var middleware = new ForwardedHeadersMiddleware(
            _ => Task.CompletedTask, NullLoggerFactory.Instance, Options.Create(options));

        await middleware.Invoke(context);
        Assert.Equal(IPAddress.Parse("198.51.100.20"), context.Connection.RemoteIpAddress);
        Assert.Equal("https", context.Request.Scheme);
    }
}
