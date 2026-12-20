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
using System.Reflection;
using OpenWave.Protocol.Identity;

namespace OpenWave.Desktop.Infrastructure;

/// <summary>
/// One place for deriving share links from the repository and asset paths.
/// </summary>
internal sealed record StationShareLinks(
    string RepositoryUrl, string LandingPageUrl, string LogoImageUrl,
    string ButtonImageUrl, string Button2ImageUrl, string BannerButtonImageUrl,
    string Banner2ButtonImageUrl, string CompactButtonImageUrl, string Compact2ButtonImageUrl)
{
    public static StationShareLinks FromAssembly(Assembly assembly, string repositoryUrl)
    {
        var attributes = assembly.GetCustomAttributes<AssemblyMetadataAttribute>();
        string Required(string name)
            => attributes.FirstOrDefault(item => item.Key == name)?.Value ??
                throw new InvalidOperationException($"Missing {name} assembly metadata for station sharing.");

        return Create(repositoryUrl, Required("ShareLandingPath"),
            Required("ShareLogoAssetPath"), Required("ShareButtonAssetPath"),
            Required("ShareButton2AssetPath"), Required("ShareBannerButtonAssetPath"),
            Required("ShareBanner2ButtonAssetPath"), Required("ShareCompactButtonAssetPath"),
            Required("ShareCompact2ButtonAssetPath"), Required("ShareAssetBranch"));
    }

    public static StationShareLinks Create(string repositoryUrl, string landingPath,
        string logoAssetPath, string buttonAssetPath, string button2AssetPath,
        string bannerButtonAssetPath, string banner2ButtonAssetPath, string compactButtonAssetPath,
        string compact2ButtonAssetPath, string branch)
    {
        if (!Uri.TryCreate(repositoryUrl, UriKind.Absolute, out var repository) ||
            repository.Scheme != Uri.UriSchemeHttps ||
            !string.Equals(repository.Host, "github.com", StringComparison.OrdinalIgnoreCase))
        {
            throw new ArgumentException("Sharing requires an HTTPS GitHub repository URL.", nameof(repositoryUrl));
        }

        var segments = repository.AbsolutePath.Trim('/').Split('/');

        if (segments.Length != 2 || segments.Any(part => string.IsNullOrWhiteSpace(part) ||
            part is "." or ".."))
        {
            throw new ArgumentException("The repository URL must contain an owner and repository name.",
                nameof(repositoryUrl));
        }

        string owner = segments[0];
        string name = segments[1];
        // Static hosting follows the standard GitHub Pages project-site convention.
        string pages = $"https://{owner.ToLowerInvariant()}.github.io/{name}/";
        string raw = $"https://raw.githubusercontent.com/{owner}/{name}/{PathPart(branch)}/";

        return new StationShareLinks(repository.GetLeftPart(UriPartial.Path).TrimEnd('/'),
            pages + PathPart(landingPath), raw + PathPart(logoAssetPath),
            raw + PathPart(buttonAssetPath), raw + PathPart(button2AssetPath),
            raw + PathPart(bannerButtonAssetPath), raw + PathPart(banner2ButtonAssetPath),
            raw + PathPart(compactButtonAssetPath), raw + PathPart(compact2ButtonAssetPath));
    }

    private static string PathPart(string value)
    {
        string path = value.Trim('/');

        if (path.Length == 0 || path.Split('/').Any(part => part is "." or ".." ||
            part.Length == 0 || part.Contains('?') || part.Contains('#')))
        {
            throw new ArgumentException("Share paths must be relative URL paths.", nameof(value));
        }

        return path + (value.EndsWith("/", StringComparison.Ordinal) ? "/" : string.Empty);
    }
}

/// <summary>
/// Published Markdown button artwork (rounded or square corners).
/// </summary>
internal enum MarkdownShareStyle
{
    Button, Button2, Banner, Banner2
}

/// <summary>
/// Published HTML compact button artwork (original or split-tone).
/// </summary>
internal enum CompactHtmlShareStyle
{
    Compact, Compact2
}

/// <summary>
/// Pure invitation-to-markup conversion. Web snippets never use a direct custom-scheme href.
/// </summary>
internal static class StationShareMarkup
{
    private const string ButtonText = "Open in OpenWave";

    public static string LandingUrl(StationInvite invitation, string stationName, StationShareLinks links)
    {
        string displayName = DisplayName(stationName);
        string fragment = "#invite=" + Uri.EscapeDataString(invitation.ToUri().ToString()) +
            "&name=" + Uri.EscapeDataString(displayName);

        return links.LandingPageUrl + fragment;
    }

    public static string Markdown(StationInvite invitation, string stationName, StationShareLinks links,
        MarkdownShareStyle style = MarkdownShareStyle.Button)
    {
        string landing = LandingUrl(invitation, stationName, links);
        string image = style switch
        {
            MarkdownShareStyle.Button => links.ButtonImageUrl,
            MarkdownShareStyle.Button2 => links.Button2ImageUrl,
            MarkdownShareStyle.Banner => links.BannerButtonImageUrl,
            MarkdownShareStyle.Banner2 => links.Banner2ButtonImageUrl,
            _ => throw new ArgumentOutOfRangeException(nameof(style))
        };

        return $"[![Listen with OpenWave P2P Radio]({image})]({landing})";
    }

    public static string HtmlCard(StationInvite invitation, string stationName, StationShareLinks links)
    {
        string name = WebUtility.HtmlEncode(DisplayName(stationName));
        string landing = WebUtility.HtmlEncode(LandingUrl(invitation, stationName, links));
        string logo = WebUtility.HtmlEncode(links.LogoImageUrl);
        string repository = WebUtility.HtmlEncode(links.RepositoryUrl);

        return $"""
            <div style="font-family:system-ui,-apple-system,'Segoe UI',sans-serif;max-width:560px;padding:24px;border:1px solid #303C56;border-radius:18px;background:#141E32;color:#F4F7FF;">
              <div style="display:flex;align-items:center;gap:14px;margin-bottom:20px;">
                <img src="{logo}" alt="Radio station" width="56" height="56" style="object-fit:contain;">
                <div><strong style="font-size:20px;overflow-wrap:anywhere;">{name}</strong><div style="font-size:13px;color:#ABB9D1;margin-top:5px;">Listen through OpenWave P2P Radio</div></div>
              </div>
              <a href="{landing}" style="display:flex;align-items:center;justify-content:center;gap:8px;padding:15px 20px;background:#627EFF;border-radius:10px;color:#FFF;text-align:center;text-decoration:none;font-weight:600;">
                <svg xmlns="http://www.w3.org/2000/svg" width="16" height="16" viewBox="0 0 24 24" fill="none" aria-hidden="true" focusable="false" style="flex-shrink:0;"><path d="M6 3.5 L20 12 L6 20.5 Z" fill="currentColor"/></svg>
                {ButtonText}
              </a>
              <p style="margin:17px 0 0;text-align:center;color:#CCD5E4;font-size:13px;">Don't have OpenWave? <a href="{repository}" style="color:#C1CCFF;">Download the application</a></p>
            </div>
            """;
    }

    public static string HtmlCompact(StationInvite invitation, string stationName, StationShareLinks links,
        CompactHtmlShareStyle style = CompactHtmlShareStyle.Compact)
    {
        string landing = WebUtility.HtmlEncode(LandingUrl(invitation, stationName, links));
        string button = WebUtility.HtmlEncode(style switch
        {
            CompactHtmlShareStyle.Compact => links.CompactButtonImageUrl,
            CompactHtmlShareStyle.Compact2 => links.Compact2ButtonImageUrl,
            _ => throw new ArgumentOutOfRangeException(nameof(style))
        });
        string repository = WebUtility.HtmlEncode(links.RepositoryUrl);

        return $"""
            <div style="display:inline-block;font-family:system-ui,-apple-system,'Segoe UI',sans-serif;text-align:center;">
              <a href="{landing}" style="display:inline-block;line-height:0;text-decoration:none;">
                <img src="{button}" alt="Listen with OpenWave P2P Radio" width="329" height="54" style="display:block;border:0;max-width:100%;height:auto;">
              </a>
              <div style="margin-top:11px;font-size:12px;color:#A0B0C9;">Don't have OpenWave? <a href="{repository}" style="color:#C1CCFF;">Download the application</a></div>
            </div>
            """;
    }

    private static string DisplayName(string value)
    {
        string name = value.Trim();

        return name.Length <= 80 ? name : name[..80];
    }
}
