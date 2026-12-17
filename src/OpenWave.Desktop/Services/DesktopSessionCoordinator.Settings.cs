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

namespace OpenWave.Desktop.Services;

internal sealed partial class DesktopSessionCoordinator
{
    private void InitializeSettingsServices()
        => _viewModel.Settings.Configure(UrlSchemeRegistration.IsRegistered,
            UrlSchemeRegistration.Register, UrlSchemeRegistration.Unregister, () => _closing,
            (title, message, success) => ShowNotification(title, message,
                success ? SessionNotificationKind.Success : SessionNotificationKind.Warning));

    private async Task OnShowSettings()
    {
        ShowView(_viewModel.Settings);
        await _viewModel.Settings.RefreshAsync();
    }
}
