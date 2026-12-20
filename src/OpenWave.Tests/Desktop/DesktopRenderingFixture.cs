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
using Avalonia.Headless;
using Xunit;

namespace OpenWave.Tests.Desktop;

[CollectionDefinition("Desktop rendering", DisableParallelization = true)]
public sealed class DesktopRenderingCollection : ICollectionFixture<DesktopRenderingFixture>
{
    // Avalonia owns a process-wide dispatcher during these tests.
}

public sealed class DesktopRenderingFixture : IAsyncDisposable
{
    // Static brushes and pens retain their creating thread across tests.
    internal HeadlessUnitTestSession Session { get; } = HeadlessUnitTestSession.StartNew(typeof(HeadlessApp));

    public ValueTask DisposeAsync() => Session.DisposeAsync();

    private static class HeadlessApp
    {
        public static AppBuilder BuildAvaloniaApp()
            => AppBuilder.Configure<OpenWave.Desktop.App>()
                .WithInterFont()
                .UseSkia()
                .UseHeadless(new AvaloniaHeadlessPlatformOptions { UseHeadlessDrawing = false });
    }
}
