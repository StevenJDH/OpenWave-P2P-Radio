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
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;
using OpenWave.Desktop.Controls;
using OpenWave.Desktop.Views.Shell;

namespace OpenWave.Desktop;

public partial class App : Application
{
    static App() => NumericInputWheelBehavior.Register();

    public override void Initialize() => AvaloniaXamlLoader.Load(this);

    public override void OnFrameworkInitializationCompleted()
    {
        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            var window = new MainWindow();

            desktop.MainWindow = window;

            // macOS delivers openwave:// links as OpenUri events, not CLI arguments.
            // Subscribe before base.OnFrameworkInitializationCompleted to catch startup events.
            if (this.TryGetFeature<IActivatableLifetime>() is { } activation)
            {
                activation.Activated += (_, eventArgs) =>
                {
                    if (eventArgs is ProtocolActivatedEventArgs protocol &&
                        protocol.Kind == ActivationKind.OpenUri)
                    {
                        window.ReceiveProtocolUrl(protocol.Uri.ToString());
                    }
                };
            }
        }

        base.OnFrameworkInitializationCompleted();
    }
}
