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

using System.Windows.Input;

namespace OpenWave.Desktop.ViewModels;

public sealed class StationViewModel : WorkspaceViewModel
{
    public StationViewModel()
    {
        IsVisible = true;
    }

    private string? _stationName = "My OpenWave Station";
    public string? StationName
    {
        get => _stationName;
        set => SetProperty(ref _stationName, value);
    }

    private bool _canStationName = true;
    public bool CanStationName
    {
        get => _canStationName;
        set => SetProperty(ref _canStationName, value);
    }

    private string? _advertisedHost = null;
    public string? AdvertisedHost
    {
        get => _advertisedHost;
        set => SetProperty(ref _advertisedHost, value);
    }

    private bool _canAdvertisedHost = true;
    public bool CanAdvertisedHost
    {
        get => _canAdvertisedHost;
        set => SetProperty(ref _canAdvertisedHost, value);
    }

    private bool _showShareMarkdownStyleOptions = false;
    public bool ShowShareMarkdownStyleOptions
    {
        get => _showShareMarkdownStyleOptions;
        set => SetProperty(ref _showShareMarkdownStyleOptions, value);
    }

    private bool _showShareHtmlStyleOptions = false;
    public bool ShowShareHtmlStyleOptions
    {
        get => _showShareHtmlStyleOptions;
        set => SetProperty(ref _showShareHtmlStyleOptions, value);
    }

    private string? _shareOutputTitleText = "Invitation URL";
    public string? ShareOutputTitleText
    {
        get => _shareOutputTitleText;
        set => SetProperty(ref _shareOutputTitleText, value);
    }

    private bool _canCopyStationShare = false;
    public bool CanCopyStationShare
    {
        get => _canCopyStationShare;
        set => SetProperty(ref _canCopyStationShare, value);
    }

    private string? _invitation = null;
    public string? Invitation
    {
        get => _invitation;
        set => SetProperty(ref _invitation, value);
    }

    private bool _showInviteOutput = true;
    public bool ShowInviteOutput
    {
        get => _showInviteOutput;
        set => SetProperty(ref _showInviteOutput, value);
    }

    private string? _shareSnippet = null;
    public string? ShareSnippet
    {
        get => _shareSnippet;
        set => SetProperty(ref _shareSnippet, value);
    }

    private bool _showShareSnippetOutput = false;
    public bool ShowShareSnippetOutput
    {
        get => _showShareSnippetOutput;
        set => SetProperty(ref _showShareSnippetOutput, value);
    }

    private string? _shareOutputHintText = "The direct invitation URL opens the application when its URL handler is registered.";
    public string? ShareOutputHintText
    {
        get => _shareOutputHintText;
        set => SetProperty(ref _shareOutputHintText, value);
    }

    private bool _showSharePreviewPanel = false;
    public bool ShowSharePreviewPanel
    {
        get => _showSharePreviewPanel;
        set => SetProperty(ref _showSharePreviewPanel, value);
    }

    private bool _showShareMarkdownPreview = false;
    public bool ShowShareMarkdownPreview
    {
        get => _showShareMarkdownPreview;
        set => SetProperty(ref _showShareMarkdownPreview, value);
    }

    private bool _showShareMarkdownVectorImage = true;
    public bool ShowShareMarkdownVectorImage
    {
        get => _showShareMarkdownVectorImage;
        set => SetProperty(ref _showShareMarkdownVectorImage, value);
    }

    private bool _showShareMarkdownButton2VectorImage = false;
    public bool ShowShareMarkdownButton2VectorImage
    {
        get => _showShareMarkdownButton2VectorImage;
        set => SetProperty(ref _showShareMarkdownButton2VectorImage, value);
    }

    private bool _showShareMarkdownBannerVectorImage = false;
    public bool ShowShareMarkdownBannerVectorImage
    {
        get => _showShareMarkdownBannerVectorImage;
        set => SetProperty(ref _showShareMarkdownBannerVectorImage, value);
    }

    private bool _showShareMarkdownBanner2VectorImage = false;
    public bool ShowShareMarkdownBanner2VectorImage
    {
        get => _showShareMarkdownBanner2VectorImage;
        set => SetProperty(ref _showShareMarkdownBanner2VectorImage, value);
    }

    private bool _showShareHtmlCardPreview = false;
    public bool ShowShareHtmlCardPreview
    {
        get => _showShareHtmlCardPreview;
        set => SetProperty(ref _showShareHtmlCardPreview, value);
    }

    private string? _sharePreviewStationNameText = "Your radio station";
    public string? SharePreviewStationNameText
    {
        get => _sharePreviewStationNameText;
        set => SetProperty(ref _sharePreviewStationNameText, value);
    }

    private bool _showShareHtmlCompactPreview = false;
    public bool ShowShareHtmlCompactPreview
    {
        get => _showShareHtmlCompactPreview;
        set => SetProperty(ref _showShareHtmlCompactPreview, value);
    }

    private bool _showShareHtmlCompactVectorImage = true;
    public bool ShowShareHtmlCompactVectorImage
    {
        get => _showShareHtmlCompactVectorImage;
        set => SetProperty(ref _showShareHtmlCompactVectorImage, value);
    }

    private bool _showShareHtmlCompact2VectorImage = false;
    public bool ShowShareHtmlCompact2VectorImage
    {
        get => _showShareHtmlCompact2VectorImage;
        set => SetProperty(ref _showShareHtmlCompact2VectorImage, value);
    }

    private bool? _registerInDirectory = false;
    public bool? RegisterInDirectory
    {
        get => _registerInDirectory;
        set => SetProperty(ref _registerInDirectory, value);
    }

    private bool? _registerTunerRelays = false;
    public bool? RegisterTunerRelays
    {
        get => _registerTunerRelays;
        set => SetProperty(ref _registerTunerRelays, value);
    }

    private bool _canRegisterInDirectory = true;
    public bool CanRegisterInDirectory
    {
        get => _canRegisterInDirectory;
        set => SetProperty(ref _canRegisterInDirectory, value);
    }

    private string? _registrationDirectoryUrl = null;
    public string? RegistrationDirectoryUrl
    {
        get => _registrationDirectoryUrl;
        set => SetProperty(ref _registrationDirectoryUrl, value);
    }

    private bool _canRegistrationDirectoryUrl = true;
    public bool CanRegistrationDirectoryUrl
    {
        get => _canRegistrationDirectoryUrl;
        set => SetProperty(ref _canRegistrationDirectoryUrl, value);
    }

    private bool _showApplyRegistrationDirectoryUrl;
    public bool ShowApplyRegistrationDirectoryUrl
    {
        get => _showApplyRegistrationDirectoryUrl;
        set => SetProperty(ref _showApplyRegistrationDirectoryUrl, value);
    }

    private bool _canApplyRegistrationDirectoryUrl;
    public bool CanApplyRegistrationDirectoryUrl
    {
        get => _canApplyRegistrationDirectoryUrl;
        set => SetProperty(ref _canApplyRegistrationDirectoryUrl, value);
    }

    private bool _showRegistrationStatusDot = true;
    public bool ShowRegistrationStatusDot
    {
        get => _showRegistrationStatusDot;
        set => SetProperty(ref _showRegistrationStatusDot, value);
    }

    private bool _showRegistrationStatusCheck = false;
    public bool ShowRegistrationStatusCheck
    {
        get => _showRegistrationStatusCheck;
        set => SetProperty(ref _showRegistrationStatusCheck, value);
    }

    private string? _registrationStatus = "Registration disabled.";
    public string? RegistrationStatus
    {
        get => _registrationStatus;
        set => SetProperty(ref _registrationStatus, value);
    }

    private bool _canRegenerateIdentity = true;
    public bool CanRegenerateIdentity
    {
        get => _canRegenerateIdentity;
        set => SetProperty(ref _canRegenerateIdentity, value);
    }

    public ICommand SelectUrlCommand { get; internal set; } = RelayCommand.Unavailable;

    public ICommand SelectMarkdownCommand { get; internal set; } = RelayCommand.Unavailable;

    public ICommand SelectHtmlCommand { get; internal set; } = RelayCommand.Unavailable;

    public ICommand SelectMarkdownButtonCommand { get; internal set; } = RelayCommand.Unavailable;

    public ICommand SelectMarkdownButton2Command { get; internal set; } = RelayCommand.Unavailable;

    public ICommand SelectMarkdownBannerCommand { get; internal set; } = RelayCommand.Unavailable;

    public ICommand SelectMarkdownBanner2Command { get; internal set; } = RelayCommand.Unavailable;

    public ICommand SelectHtmlCardCommand { get; internal set; } = RelayCommand.Unavailable;

    public ICommand SelectHtmlCompactButtonCommand { get; internal set; } = RelayCommand.Unavailable;

    public ICommand SelectHtmlCompact2Command { get; internal set; } = RelayCommand.Unavailable;

    public ICommand CopyShareCommand { get; internal set; } = RelayCommand.Unavailable;

    public ICommand RegenerateIdentityCommand { get; internal set; } = RelayCommand.Unavailable;

    public ICommand ApplyRegistrationDirectoryUrlCommand { get; internal set; } = RelayCommand.Unavailable;

    public ICommand ResetAdvertisedHostCommand { get; internal set; } = RelayCommand.Unavailable;
}
