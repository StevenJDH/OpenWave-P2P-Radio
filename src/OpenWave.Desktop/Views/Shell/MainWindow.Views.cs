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

using Avalonia.Controls;
using OpenWave.Desktop.ViewModels;

namespace OpenWave.Desktop.Views.Shell;

public partial class MainWindow
{
    // Resolve only the remaining view-specific controls for styling, rendering,
    // platform scroll stabilization and control-specific input events.
    // StationView
    private Avalonia.Controls.TextBox InviteOutput = null!;
    private Avalonia.Controls.TextBox ShareSnippetOutput = null!;
    private Avalonia.Controls.Button ShareUrlButton = null!;
    private Avalonia.Controls.Button ShareMarkdownButton = null!;
    private Avalonia.Controls.Button ShareHtmlButton = null!;
    private Avalonia.Controls.Button ShareMarkdownButtonStyleButton = null!;
    private Avalonia.Controls.Button ShareMarkdownButton2StyleButton = null!;
    private Avalonia.Controls.Button ShareMarkdownBannerStyleButton = null!;
    private Avalonia.Controls.Button ShareMarkdownBanner2StyleButton = null!;
    private Avalonia.Controls.Button ShareHtmlCardButton = null!;
    private Avalonia.Controls.Button ShareHtmlCompactButton = null!;
    private Avalonia.Controls.Button ShareHtmlCompact2Button = null!;
    private Avalonia.Controls.Image ShareMarkdownVectorImage = null!;
    private Avalonia.Controls.Image ShareMarkdownButton2VectorImage = null!;
    private Avalonia.Controls.Image ShareMarkdownBannerVectorImage = null!;
    private Avalonia.Controls.Image ShareMarkdownBanner2VectorImage = null!;
    private Avalonia.Controls.Image ShareHtmlCardVectorLogo = null!;
    private Avalonia.Controls.Image ShareHtmlCompactVectorImage = null!;
    private Avalonia.Controls.Image ShareHtmlCompact2VectorImage = null!;
    private Avalonia.Controls.Border RegistrationStatusCard = null!;
    private Avalonia.Controls.Shapes.Ellipse RegistrationStatusDot = null!;
    private Avalonia.Controls.TextBlock RegistrationStatus = null!;

    // CasterView
    private OpenWave.Desktop.Controls.AudioMicrophoneLevelControl AudioMicrophoneLevelDisplay = null!;

    // TunerView
    private OpenWave.Desktop.Controls.AudioSpectrumControl AudioSpectrumDisplay = null!;
    private OpenWave.Desktop.Controls.AudioWaveformControl AudioWaveformDisplay = null!;
    private OpenWave.Desktop.Controls.AudioPulseControl AudioPulseDisplay = null!;
    private OpenWave.Desktop.Controls.AudioSheepControl AudioSheepDisplay = null!;
    private Avalonia.Controls.Button TunerFavoriteButton = null!;
    private Avalonia.Controls.Shapes.Path TunerFavoriteStar = null!;

    // FavoritesView
    private Avalonia.Controls.ListBox FavoritesList = null!;

    // DiscoverView
    private Avalonia.Controls.TreeView StationsList = null!;

    // AboutView
    private Avalonia.Controls.ScrollViewer AboutLicenseScrollViewer = null!;

    private void InitializeViewControls()
    {
        // Keep the same view instances alive so changing navigation never resets their UI state.
        InviteOutput = StationView.FindControl<Avalonia.Controls.TextBox>(nameof(InviteOutput)) ?? throw new InvalidOperationException("Missing StationView.InviteOutput control.");
        ShareSnippetOutput = StationView.FindControl<Avalonia.Controls.TextBox>(nameof(ShareSnippetOutput)) ?? throw new InvalidOperationException("Missing StationView.ShareSnippetOutput control.");
        ShareUrlButton = StationView.FindControl<Avalonia.Controls.Button>(nameof(ShareUrlButton)) ?? throw new InvalidOperationException("Missing StationView.ShareUrlButton control.");
        ShareMarkdownButton = StationView.FindControl<Avalonia.Controls.Button>(nameof(ShareMarkdownButton)) ?? throw new InvalidOperationException("Missing StationView.ShareMarkdownButton control.");
        ShareHtmlButton = StationView.FindControl<Avalonia.Controls.Button>(nameof(ShareHtmlButton)) ?? throw new InvalidOperationException("Missing StationView.ShareHtmlButton control.");
        ShareMarkdownButtonStyleButton = StationView.FindControl<Avalonia.Controls.Button>(nameof(ShareMarkdownButtonStyleButton)) ?? throw new InvalidOperationException("Missing StationView.ShareMarkdownButtonStyleButton control.");
        ShareMarkdownButton2StyleButton = StationView.FindControl<Avalonia.Controls.Button>(nameof(ShareMarkdownButton2StyleButton)) ?? throw new InvalidOperationException("Missing StationView.ShareMarkdownButton2StyleButton control.");
        ShareMarkdownBannerStyleButton = StationView.FindControl<Avalonia.Controls.Button>(nameof(ShareMarkdownBannerStyleButton)) ?? throw new InvalidOperationException("Missing StationView.ShareMarkdownBannerStyleButton control.");
        ShareMarkdownBanner2StyleButton = StationView.FindControl<Avalonia.Controls.Button>(nameof(ShareMarkdownBanner2StyleButton)) ?? throw new InvalidOperationException("Missing StationView.ShareMarkdownBanner2StyleButton control.");
        ShareHtmlCardButton = StationView.FindControl<Avalonia.Controls.Button>(nameof(ShareHtmlCardButton)) ?? throw new InvalidOperationException("Missing StationView.ShareHtmlCardButton control.");
        ShareHtmlCompactButton = StationView.FindControl<Avalonia.Controls.Button>(nameof(ShareHtmlCompactButton)) ?? throw new InvalidOperationException("Missing StationView.ShareHtmlCompactButton control.");
        ShareHtmlCompact2Button = StationView.FindControl<Avalonia.Controls.Button>(nameof(ShareHtmlCompact2Button)) ?? throw new InvalidOperationException("Missing StationView.ShareHtmlCompact2Button control.");
        ShareMarkdownVectorImage = StationView.FindControl<Avalonia.Controls.Image>(nameof(ShareMarkdownVectorImage)) ?? throw new InvalidOperationException("Missing StationView.ShareMarkdownVectorImage control.");
        ShareMarkdownButton2VectorImage = StationView.FindControl<Avalonia.Controls.Image>(nameof(ShareMarkdownButton2VectorImage)) ?? throw new InvalidOperationException("Missing StationView.ShareMarkdownButton2VectorImage control.");
        ShareMarkdownBannerVectorImage = StationView.FindControl<Avalonia.Controls.Image>(nameof(ShareMarkdownBannerVectorImage)) ?? throw new InvalidOperationException("Missing StationView.ShareMarkdownBannerVectorImage control.");
        ShareMarkdownBanner2VectorImage = StationView.FindControl<Avalonia.Controls.Image>(nameof(ShareMarkdownBanner2VectorImage)) ?? throw new InvalidOperationException("Missing StationView.ShareMarkdownBanner2VectorImage control.");
        ShareHtmlCardVectorLogo = StationView.FindControl<Avalonia.Controls.Image>(nameof(ShareHtmlCardVectorLogo)) ?? throw new InvalidOperationException("Missing StationView.ShareHtmlCardVectorLogo control.");
        ShareHtmlCompactVectorImage = StationView.FindControl<Avalonia.Controls.Image>(nameof(ShareHtmlCompactVectorImage)) ?? throw new InvalidOperationException("Missing StationView.ShareHtmlCompactVectorImage control.");
        ShareHtmlCompact2VectorImage = StationView.FindControl<Avalonia.Controls.Image>(nameof(ShareHtmlCompact2VectorImage)) ?? throw new InvalidOperationException("Missing StationView.ShareHtmlCompact2VectorImage control.");
        RegistrationStatusCard = StationView.FindControl<Avalonia.Controls.Border>(nameof(RegistrationStatusCard)) ?? throw new InvalidOperationException("Missing StationView.RegistrationStatusCard control.");
        RegistrationStatusDot = StationView.FindControl<Avalonia.Controls.Shapes.Ellipse>(nameof(RegistrationStatusDot)) ?? throw new InvalidOperationException("Missing StationView.RegistrationStatusDot control.");
        RegistrationStatus = StationView.FindControl<Avalonia.Controls.TextBlock>(nameof(RegistrationStatus)) ?? throw new InvalidOperationException("Missing StationView.RegistrationStatus control.");

        AudioMicrophoneLevelDisplay = CasterView.FindControl<OpenWave.Desktop.Controls.AudioMicrophoneLevelControl>(nameof(AudioMicrophoneLevelDisplay)) ?? throw new InvalidOperationException("Missing CasterView.AudioMicrophoneLevelDisplay control.");

        AudioSpectrumDisplay = TunerView.FindControl<OpenWave.Desktop.Controls.AudioSpectrumControl>(nameof(AudioSpectrumDisplay)) ?? throw new InvalidOperationException("Missing TunerView.AudioSpectrumDisplay control.");
        AudioWaveformDisplay = TunerView.FindControl<OpenWave.Desktop.Controls.AudioWaveformControl>(nameof(AudioWaveformDisplay)) ?? throw new InvalidOperationException("Missing TunerView.AudioWaveformDisplay control.");
        AudioPulseDisplay = TunerView.FindControl<OpenWave.Desktop.Controls.AudioPulseControl>(nameof(AudioPulseDisplay)) ?? throw new InvalidOperationException("Missing TunerView.AudioPulseDisplay control.");
        AudioSheepDisplay = TunerView.FindControl<OpenWave.Desktop.Controls.AudioSheepControl>(nameof(AudioSheepDisplay)) ?? throw new InvalidOperationException("Missing TunerView.AudioSheepDisplay control.");
        TunerFavoriteButton = TunerView.FindControl<Avalonia.Controls.Button>(nameof(TunerFavoriteButton)) ?? throw new InvalidOperationException("Missing TunerView.TunerFavoriteButton control.");
        TunerFavoriteStar = TunerView.FindControl<Avalonia.Controls.Shapes.Path>(nameof(TunerFavoriteStar)) ?? throw new InvalidOperationException("Missing TunerView.TunerFavoriteStar control.");

        FavoritesList = FavoritesView.FindControl<Avalonia.Controls.ListBox>(nameof(FavoritesList)) ?? throw new InvalidOperationException("Missing FavoritesView.FavoritesList control.");

        StationsList = DiscoverView.FindControl<Avalonia.Controls.TreeView>(nameof(StationsList)) ?? throw new InvalidOperationException("Missing DiscoverView.StationsList control.");

        AboutLicenseScrollViewer = AboutView.FindControl<Avalonia.Controls.ScrollViewer>(nameof(AboutLicenseScrollViewer)) ?? throw new InvalidOperationException("Missing AboutView.AboutLicenseScrollViewer control.");

    }

}
