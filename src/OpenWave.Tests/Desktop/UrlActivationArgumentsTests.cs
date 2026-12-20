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
using OpenWave.Protocol.Identity;
using Xunit;

namespace OpenWave.Tests.Desktop;

public sealed class UrlActivationArgumentsTests
{
    [Fact]
    public void ShellInvitationIsValidatedWithoutChangingItsIdentity()
    {
        using var identity = StationIdentity.Create();
        var expected = identity.CreateInvite("radio.example", 43120);

        Assert.True(UrlActivationArguments.TryParse([expected.ToUri().ToString()],
            out var invite, out var forceNew));
        Assert.False(forceNew);
        Assert.Equal(expected, invite);
    }

    [Fact]
    public void UserSelectedNewInstanceBypassesTheBroker()
    {
        using var identity = StationIdentity.Create();
        string uri = identity.CreateInvite("192.168.1.25", 50000).ToUri().ToString();

        Assert.True(UrlActivationArguments.TryParse(
            [UrlActivationArguments.NewInstanceOption, uri], out var invite, out var forceNew));
        Assert.True(forceNew);
        Assert.Equal(50000, invite!.Port);
    }

    [Theory]
    [InlineData("https://example.com/")]
    [InlineData("openwave://join/not-a-guid?host=example.com&port=43120&pub=invalid")]
    [InlineData("openwave://settings")]
    [InlineData("")]
    public void UntrustedOrMalformedUrlsAreRejected(string url)
        => Assert.False(UrlActivationArguments.TryParseUrl(url, out _));

    [Fact]
    public void ExtraArgumentsAndUnknownSwitchesAreRejected()
    {
        using var identity = StationIdentity.Create();
        string url = identity.CreateInvite("localhost", 43120).ToUri().ToString();

        Assert.False(UrlActivationArguments.TryParse(["--other-switch", url], out _, out _));
        Assert.False(UrlActivationArguments.TryParse([url, "additional"], out _, out _));
        Assert.False(UrlActivationArguments.TryParse([url, url, url], out _, out _));
    }

    [Fact]
    public void OversizedUrlIsRejectedBeforeInteropOrIpc()
        => Assert.False(UrlActivationArguments.TryParseUrl(
            new string('a', UrlActivationArguments.MaxUrlLength + 1), out _));
}
