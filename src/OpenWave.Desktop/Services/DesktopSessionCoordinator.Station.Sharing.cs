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

namespace OpenWave.Desktop.Services;

internal sealed partial class DesktopSessionCoordinator
{
    private ShareFormat _shareFormat;
    private MarkdownShareStyle _markdownShareStyle;
    private HtmlShareStyle _htmlShareStyle;
    private StationShareLinks? _shareLinks;

    private void InitializeStationShare()
    {
        _host.InitializeShareImages();

        // The text box is updated by Station, Caster and STUN endpoint publication.
        // Observe its changes so every output stays in sync without three separate writers.
        _viewModel.Station.PropertyChanged += (_, change) =>
        {
            if (change.PropertyName is nameof(_viewModel.Station.Invitation) or nameof(_viewModel.Station.StationName))
            {
                RefreshStationShare();
            }
        };

        try
        {
            _shareLinks = StationShareLinks.FromAssembly(
                typeof(DesktopSessionCoordinator).Assembly, DesktopApplicationMetadata.Instance.RepositoryUrl);
        }
        catch (Exception error) when (error is InvalidOperationException or ArgumentException)
        {
            System.Diagnostics.Trace.TraceError($"Station sharing metadata error: {error}");
        }

        RefreshStationShare();
    }

    private void OnShareUrlClicked()
        => SelectShareFormat(ShareFormat.Url);

    private void OnShareMarkdownClicked()
        => SelectShareFormat(ShareFormat.Markdown);

    private void OnShareHtmlClicked()
        => SelectShareFormat(ShareFormat.Html);

    private void OnShareMarkdownButtonStyleClicked()
        => SelectMarkdownShareStyle(MarkdownShareStyle.Button);

    private void OnShareMarkdownButton2StyleClicked()
        => SelectMarkdownShareStyle(MarkdownShareStyle.Button2);

    private void OnShareMarkdownBannerStyleClicked()
        => SelectMarkdownShareStyle(MarkdownShareStyle.Banner);

    private void OnShareMarkdownBanner2StyleClicked()
        => SelectMarkdownShareStyle(MarkdownShareStyle.Banner2);

    private void OnShareHtmlCardClicked()
        => SelectHtmlShareStyle(HtmlShareStyle.Card);

    private void OnShareHtmlCompactClicked()
        => SelectHtmlShareStyle(HtmlShareStyle.Compact);

    private void OnShareHtmlCompact2Clicked()
        => SelectHtmlShareStyle(HtmlShareStyle.Compact2);

    private void SelectShareFormat(ShareFormat format)
    {
        _shareFormat = format;
        RefreshStationShare();
    }

    private void SelectMarkdownShareStyle(MarkdownShareStyle style)
    {
        _markdownShareStyle = style;
        RefreshStationShare();
    }

    private void SelectHtmlShareStyle(HtmlShareStyle style)
    {
        _htmlShareStyle = style;
        RefreshStationShare();
    }

    private void RefreshStationShare()
    {
        _host.SetShareSelection(_shareFormat, _markdownShareStyle, _htmlShareStyle);

        var isUrl = _shareFormat == ShareFormat.Url;

        _viewModel.Station.ShowInviteOutput = isUrl;
        _viewModel.Station.ShowShareSnippetOutput = !isUrl;
        _viewModel.Station.ShowShareHtmlStyleOptions = _shareFormat == ShareFormat.Html;
        _viewModel.Station.ShowShareMarkdownStyleOptions = _shareFormat == ShareFormat.Markdown;
        _viewModel.Station.ShareOutputTitleText = _shareFormat switch
        {
            ShareFormat.Markdown => "Markdown snippet",
            ShareFormat.Html => "HTML snippet",
            _ => "Invitation URL"
        };

        var invitation = StationInvite.TryParse(_viewModel.Station.Invitation, out var parsed) ? parsed : null;
        var links = _shareLinks;
        var canGenerate = invitation is not null && links is not null;

        _viewModel.Station.CanCopyStationShare = isUrl ? invitation is not null : canGenerate;
        _viewModel.Station.ShowSharePreviewPanel = !isUrl && canGenerate;
        UpdateStationSharePreview(canGenerate);

        string stationName = GetStationName();

        _viewModel.Station.SharePreviewStationNameText = stationName;

        if (isUrl)
        {
            _viewModel.Station.ShareOutputHintText =
                "The direct invitation URL opens OpenWave P2P Radio when its URL handler is registered.";

            return;
        }

        if (invitation is null || links is null)
        {
            _viewModel.Station.ShareSnippet = links is null
                ? "Station share metadata is unavailable. Check the Desktop project file."
                : "A valid station invitation is needed before a button can be generated.";
            _viewModel.Station.ShareOutputHintText = "Correct the station endpoint to generate a share button.";

            return;
        }

        _viewModel.Station.ShareSnippet = CreateStationShareSnippet(invitation, stationName, links);
        _viewModel.Station.ShareOutputHintText =
            "This button opens the HTTPS station page. The page then launches OpenWave P2P Radio.";
    }

    private void UpdateStationSharePreview(bool canGenerate)
    {
        _viewModel.Station.ShowShareMarkdownPreview = _shareFormat == ShareFormat.Markdown && canGenerate;
        _viewModel.Station.ShowShareMarkdownVectorImage = _markdownShareStyle == MarkdownShareStyle.Button;
        _viewModel.Station.ShowShareMarkdownButton2VectorImage = _markdownShareStyle == MarkdownShareStyle.Button2;
        _viewModel.Station.ShowShareMarkdownBannerVectorImage = _markdownShareStyle == MarkdownShareStyle.Banner;
        _viewModel.Station.ShowShareMarkdownBanner2VectorImage = _markdownShareStyle == MarkdownShareStyle.Banner2;
        _viewModel.Station.ShowShareHtmlCardPreview = _shareFormat == ShareFormat.Html &&
            _htmlShareStyle == HtmlShareStyle.Card && canGenerate;
        _viewModel.Station.ShowShareHtmlCompactPreview = _shareFormat == ShareFormat.Html &&
            (_htmlShareStyle is HtmlShareStyle.Compact or HtmlShareStyle.Compact2) && canGenerate;
        _viewModel.Station.ShowShareHtmlCompactVectorImage = _htmlShareStyle == HtmlShareStyle.Compact;
        _viewModel.Station.ShowShareHtmlCompact2VectorImage = _htmlShareStyle == HtmlShareStyle.Compact2;
    }

    private string CreateStationShareSnippet(StationInvite invitation, string stationName, StationShareLinks links)
    {
        if (_shareFormat == ShareFormat.Markdown)
        {
            return StationShareMarkup.Markdown(invitation, stationName, links, _markdownShareStyle);
        }

        if (_htmlShareStyle == HtmlShareStyle.Card)
        {
            return StationShareMarkup.HtmlCard(invitation, stationName, links);
        }

        var style = _htmlShareStyle == HtmlShareStyle.Compact2
            ? CompactHtmlShareStyle.Compact2 : CompactHtmlShareStyle.Compact;

        return StationShareMarkup.HtmlCompact(invitation, stationName, links, style);
    }

    private async Task OnCopyStationShare()
        => await GuardAsync(async () =>
        {
            if (!_viewModel.Station.CanCopyStationShare)
            {
                return;
            }

            string? text = _shareFormat == ShareFormat.Url ? _viewModel.Station.Invitation : _viewModel.Station.ShareSnippet;

            if (!await _host.CopyShareTextAsync(text))
            {
                return;
            }

            ShowNotification("Copied", "Station sharing details copied to the clipboard.",
                SessionNotificationKind.Success);
        });
}
