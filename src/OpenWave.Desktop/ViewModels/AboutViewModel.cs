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

namespace OpenWave.Desktop.ViewModels;

public sealed class AboutViewModel : WorkspaceViewModel
{
    private bool _initialized;
    private string _productVersion = string.Empty;
    private string _copyright = string.Empty;
    private string _repositoryUrl = string.Empty;
    private string _licenseSummary = string.Empty;
    private string _licenseText = string.Empty;
    private string _donationUrl = string.Empty;
    private string _sponsorUrl = string.Empty;
    private string _thirdPartyNoticesUrl = string.Empty;
    private bool _canOpenRepository;
    private bool _canDonate;
    private bool _canSponsor;
    private bool _canOpenThirdPartyNotices;

    public AboutViewModel(Func<string, Task> openUrl)
    {
        ArgumentNullException.ThrowIfNull(openUrl);
        OpenRepositoryCommand = new AsyncRelayCommand(() => openUrl(RepositoryUrl), () => CanOpenRepository);
        OpenDonateCommand = new AsyncRelayCommand(() => openUrl(_donationUrl), () => CanDonate);
        OpenSponsorCommand = new AsyncRelayCommand(() => openUrl(_sponsorUrl), () => CanSponsor);
        OpenThirdPartyNoticesCommand = new AsyncRelayCommand(() => openUrl(_thirdPartyNoticesUrl),
            () => CanOpenThirdPartyNotices);
    }

    public string ProductVersion
    {
        get => _productVersion;
        private set => SetProperty(ref _productVersion, value);
    }

    public string Copyright
    {
        get => _copyright;
        private set => SetProperty(ref _copyright, value);
    }

    public string RepositoryUrl
    {
        get => _repositoryUrl;
        private set => SetProperty(ref _repositoryUrl, value);
    }

    public string LicenseSummary
    {
        get => _licenseSummary;
        private set => SetProperty(ref _licenseSummary, value);
    }

    public string LicenseText
    {
        get => _licenseText;
        private set => SetProperty(ref _licenseText, value);
    }

    public bool CanOpenRepository
    {
        get => _canOpenRepository;
        private set => SetProperty(ref _canOpenRepository, value);
    }

    public bool CanDonate
    {
        get => _canDonate;
        private set => SetProperty(ref _canDonate, value);
    }

    public bool CanSponsor
    {
        get => _canSponsor;
        private set => SetProperty(ref _canSponsor, value);
    }

    public bool CanOpenThirdPartyNotices
    {
        get => _canOpenThirdPartyNotices;
        private set => SetProperty(ref _canOpenThirdPartyNotices, value);
    }

    public AsyncRelayCommand OpenRepositoryCommand { get; }
    public AsyncRelayCommand OpenDonateCommand { get; }
    public AsyncRelayCommand OpenSponsorCommand { get; }
    public AsyncRelayCommand OpenThirdPartyNoticesCommand { get; }

    public void EnsureInitialized()
    {
        if (_initialized)
        {
            return;
        }

        var metadata = DesktopApplicationMetadata.Instance;

        ProductVersion = $"{metadata.Product} v{metadata.Version}";
        Copyright = $"{metadata.Copyright} {metadata.Authors}".Trim();
        RepositoryUrl = metadata.RepositoryUrl;
        _donationUrl = metadata.DonationUrl;
        _sponsorUrl = metadata.SponsorUrl;
        // The third-party notices live in the repository. Keep its base URL in project metadata.
        _thirdPartyNoticesUrl = $"{metadata.RepositoryUrl.TrimEnd('/')}/blob/main/THIRD-PARTY-NOTICES.md";
        CanOpenRepository = IsHttpsUrl(RepositoryUrl);
        CanDonate = IsHttpsUrl(_donationUrl);
        CanSponsor = IsHttpsUrl(_sponsorUrl);
        CanOpenThirdPartyNotices = IsHttpsUrl(_thirdPartyNoticesUrl);
        LicenseSummary = $"{metadata.Product} is free software: you can redistribute it and/or " +
            "modify it under the terms of the GNU General Public License as published by " +
            "the Free Software Foundation, either version 3 of the License, or " +
            "(at your option) any later version.";

        using var license = typeof(AboutViewModel).Assembly.GetManifestResourceStream("OpenWave.LICENSE")
            ?? throw new InvalidOperationException("The embedded GPL license could not be found.");
        using var reader = new StreamReader(license);

        LicenseText = reader.ReadToEnd();
        _initialized = true;
        OpenRepositoryCommand.NotifyCanExecuteChanged();
        OpenDonateCommand.NotifyCanExecuteChanged();
        OpenSponsorCommand.NotifyCanExecuteChanged();
        OpenThirdPartyNoticesCommand.NotifyCanExecuteChanged();
    }

    internal static bool IsHttpsUrl(string value)
        => Uri.TryCreate(value, UriKind.Absolute, out var uri) && uri.Scheme == Uri.UriSchemeHttps;
}
