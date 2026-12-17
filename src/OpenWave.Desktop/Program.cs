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

using Avalonia;
using OpenWave.Desktop.Infrastructure;
using OpenWave.Protocol.Identity;

namespace OpenWave.Desktop;

internal static class Program
{
    internal static StationInvite? StartupInvitation { get; private set; }

    [STAThread]
    public static void Main(string[] args)
    {
        // Windows/Linux shell registration delivers an invitation as a command-line URL.
        // Normal launches still create independent desktop instances.
        if (UrlActivationArguments.TryParse(args, out var invite, out var forceNew))
        {
            if (!forceNew && UrlActivationBroker.TryForwardAsync(invite!.ToUri().ToString())
                .GetAwaiter().GetResult())
            {
                return;
            }

            StartupInvitation = invite;
        }

        BuildAvaloniaApp().StartWithClassicDesktopLifetime(args);
    }

    public static AppBuilder BuildAvaloniaApp()
        => AppBuilder.Configure<App>().UsePlatformDetect().WithInterFont().LogToTrace();
}
