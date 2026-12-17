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

using System.Reflection;
using OpenWave.Desktop.Infrastructure;
using OpenWave.Protocol.Identity;
using Xunit;

// Test-only sharing metadata. Repository identity intentionally comes from the caller.
[assembly: AssemblyMetadata("ShareLandingPath", "listen/")]
[assembly: AssemblyMetadata("ShareLogoAssetPath", "site/assets/openwave-radio-tower.svg")]
[assembly: AssemblyMetadata("ShareButtonAssetPath", "site/assets/openwave-listen.svg")]
[assembly: AssemblyMetadata("ShareButton2AssetPath", "site/assets/openwave-listen-st.svg")]
[assembly: AssemblyMetadata("ShareBannerButtonAssetPath", "site/assets/openwave-listen-banner.svg")]
[assembly: AssemblyMetadata("ShareBanner2ButtonAssetPath", "site/assets/openwave-listen-banner-st.svg")]
[assembly: AssemblyMetadata("ShareCompactButtonAssetPath", "site/assets/openwave-listen-compact.svg")]
[assembly: AssemblyMetadata("ShareCompact2ButtonAssetPath", "site/assets/openwave-listen-compact-st.svg")]
[assembly: AssemblyMetadata("ShareAssetBranch", "main")]

namespace OpenWave.Tests.Desktop;

public sealed class StationShareMarkupTests
{
    private static readonly StationShareLinks Links = StationShareLinks.Create(
        "https://github.com/StevenJDH/OpenWave-P2P-Radio", "listen/",
        "site/assets/openwave-radio-tower.svg", "site/assets/openwave-listen.svg",
        "site/assets/openwave-listen-st.svg", "site/assets/openwave-listen-banner.svg",
        "site/assets/openwave-listen-banner-st.svg", "site/assets/openwave-listen-compact.svg",
        "site/assets/openwave-listen-compact-st.svg", "main");

    [Fact]
    public void SharingUsesExplicitRepositoryUrl()
    {
        const string repository = "https://github.com/ExampleOrg/OtherRadio";
        var links = StationShareLinks.FromAssembly(typeof(StationShareMarkupTests).Assembly, repository);

        Assert.Equal(repository, links.RepositoryUrl);
        Assert.Equal("https://exampleorg.github.io/OtherRadio/listen/", links.LandingPageUrl);
        Assert.Equal("https://raw.githubusercontent.com/ExampleOrg/OtherRadio/main/site/assets/openwave-radio-tower.svg",
            links.LogoImageUrl);
    }

    private static StationInvite MakeInvite()
    {
        using var identity = StationIdentity.Create();

        return identity.CreateInvite("192.168.1.5", 43120);
    }

    [Theory]
    [InlineData((int)CompactHtmlShareStyle.Compact, "site/assets/openwave-listen-compact.svg")]
    [InlineData((int)CompactHtmlShareStyle.Compact2, "site/assets/openwave-listen-compact-st.svg")]
    public void HtmlCompactStylesUseExpectedImageAndSameGateway(int styleValue, string asset)
    {
        var invite = MakeInvite();
        var html = StationShareMarkup.HtmlCompact(invite, "My station", Links,
            (CompactHtmlShareStyle)styleValue);

        Assert.Contains("raw.githubusercontent.com/StevenJDH/OpenWave-P2P-Radio/main/" + asset, html);
        Assert.Contains("https://stevenjdh.github.io/OpenWave-P2P-Radio/listen/#invite=", html);
        Assert.Contains("&amp;name=My%20station", html);
    }

    [Fact]
    public void GithubPagesUrlUsesFragmentAndEncodedInvitation()
    {
        var invite = MakeInvite();
        var url = StationShareMarkup.LandingUrl(invite, "My station", Links);

        Assert.StartsWith("https://stevenjdh.github.io/OpenWave-P2P-Radio/listen/#invite=", url);
        Assert.Contains(Uri.EscapeDataString(invite.ToUri().ToString()), url);
        Assert.Contains("&name=My%20station", url);
    }

    [Fact]
    public void MarkdownUsesHttpsImageAndLandingPage()
    {
        var markdown = StationShareMarkup.Markdown(MakeInvite(), "Radio", Links);

        Assert.Contains("raw.githubusercontent.com/StevenJDH/OpenWave-P2P-Radio/main/site/assets/openwave-listen.svg", markdown);
        Assert.Contains("](https://stevenjdh.github.io/OpenWave-P2P-Radio/listen/#invite=", markdown);
        Assert.DoesNotContain("Don't have OpenWave?", markdown);
        Assert.DoesNotContain(Links.RepositoryUrl, markdown);
        Assert.DoesNotContain("\n", markdown);
    }

    [Theory]
    [InlineData((int)MarkdownShareStyle.Button, "site/assets/openwave-listen.svg")]
    [InlineData((int)MarkdownShareStyle.Button2, "site/assets/openwave-listen-st.svg")]
    [InlineData((int)MarkdownShareStyle.Banner, "site/assets/openwave-listen-banner.svg")]
    [InlineData((int)MarkdownShareStyle.Banner2, "site/assets/openwave-listen-banner-st.svg")]
    public void MarkdownStyleUsesExpectedImageAndSameGateway(int styleValue, string asset)
    {
        var invite = MakeInvite();
        var markup = StationShareMarkup.Markdown(invite, "My station", Links, (MarkdownShareStyle)styleValue);

        Assert.Contains("raw.githubusercontent.com/StevenJDH/OpenWave-P2P-Radio/main/" + asset, markup);
        Assert.Contains(StationShareMarkup.LandingUrl(invite, "My station", Links), markup);
    }

    [Fact]
    public void MarkdownDefaultsToRoundedButton()
    {
        var invite = MakeInvite();

        Assert.Equal(StationShareMarkup.Markdown(invite, "Radio", Links, MarkdownShareStyle.Button),
            StationShareMarkup.Markdown(invite, "Radio", Links));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void HtmlStylesEscapeNamesAndUseHttpsLandingPage(bool card)
    {
        var invite = MakeInvite();
        var name = "Radio <hello> & \"friends\"";
        var html = card ? StationShareMarkup.HtmlCard(invite, name, Links) :
            StationShareMarkup.HtmlCompact(invite, name, Links);

        Assert.Contains("https://stevenjdh.github.io/OpenWave-P2P-Radio/listen/#invite=", html);
        Assert.Contains("&amp;name=", html);

        var image = card ? "site/assets/openwave-radio-tower.svg" : "site/assets/openwave-listen-compact.svg";

        Assert.Contains($"raw.githubusercontent.com/StevenJDH/OpenWave-P2P-Radio/main/{image}", html);
        Assert.Contains("Download the application", html);
        Assert.DoesNotContain("href=\"openwave://", html);

        if (card)
        {
            Assert.Contains("Radio &lt;hello&gt;", html);
            Assert.Contains("alt=\"Radio station\"", html);
        }
        else
        {
            Assert.Contains("<img src=\"https://raw.githubusercontent.com/", html);
            Assert.Contains("alt=\"Listen with OpenWave P2P Radio\"", html);
            Assert.Contains("width=\"329\" height=\"54\"", html);
            Assert.DoesNotContain("site/assets/openwave-radio-tower.svg", html);
            Assert.DoesNotContain("padding:12px 18px", html);
        }
    }

    [Fact]
    public void HtmlStationCardIncludesInlinePlayIcon()
    {
        var html = StationShareMarkup.HtmlCard(MakeInvite(), "Radio", Links);

        Assert.Contains("<svg xmlns=\"http://www.w3.org/2000/svg\"", html);
        Assert.Contains("M6 3.5 L20 12 L6 20.5 Z", html);
        Assert.Contains("aria-hidden=\"true\"", html);
    }

    [Fact]
    public void InvalidRepoUrlIsRejected()
        => Assert.Throws<ArgumentException>(() => StationShareLinks.Create(
            "http://example.test/owner/repo", "listen/", "site/logo.png", "site/button.svg",
            "site/button-2.svg", "site/banner.svg", "site/banner-2.svg", "site/compact.svg",
            "site/compact-2.svg", "main"));
}
