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
using OpenWave.Desktop.ViewModels;
using OpenWave.Persistence.Infrastructure;
using Xunit;

namespace OpenWave.Tests.Desktop;

public sealed class UrlHandlerRegistrationTests
{
    private const string WindowsCommand = @"""C:\Radio\openwave-p2p-radio.exe"" ""%1""";
    private const string OldLinuxCommand = "\"/old path/openwave-p2p-radio\" %u";

    [Fact]
    public void WindowsRequiresOwnershipAndRecognizesNativeAndManagedLaunches()
    {
        const string old = @"""D:\Old Folder\openwave-p2p-radio.exe"" ""%1""";
        const string managed = @"""C:\Program Files\dotnet\dotnet.exe"" ""C:\Old\openwave-p2p-radio.dll"" ""%1""";

        Assert.Equal(UrlHandlerState.Current, UrlHandlerRegistration.Windows(true, WindowsCommand.ToLowerInvariant(), WindowsCommand).State);
        Assert.Equal(UrlHandlerState.Conflict, UrlHandlerRegistration.Windows(false, old, WindowsCommand).State);
        Assert.Equal(UrlHandlerState.DifferentPath, UrlHandlerRegistration.Windows(true, old, WindowsCommand).State);
        Assert.Equal(UrlHandlerState.DifferentPath, UrlHandlerRegistration.Windows(true, managed, WindowsCommand).State);
        Assert.Equal(UrlHandlerState.DifferentPath, UrlHandlerRegistration.Windows(true, managed, managed.Replace("Old", "New")).State);
    }

    [Theory]
    [InlineData(null)]
    [InlineData(@"""C:\Other\radio.exe"" ""%1""")]
    [InlineData(@"""C:\Other\openwave-p2p-radio.exe"" --option ""%1""")]
    [InlineData(@"""relative\openwave-p2p-radio.exe"" ""%1""")]
    [InlineData(@"""C:\dotnet.exe"" ""C:\other.dll"" ""%1""")]
    public void WindowsRejectsUnknownOrCustomizedCommands(string? command)
        => Assert.Equal(UrlHandlerState.Conflict, UrlHandlerRegistration.Windows(true, command, WindowsCommand).State);

    [Fact]
    public void MacRequiresTheOpenWaveBundleIdAndAResolvedPath()
    {
        const string current = "/Applications/OpenWave P2P Radio.app";
        const string other = "/Volumes/Other/OpenWave P2P Radio.app";
        const string id = DesktopApplicationMetadata.MacBundleId;

        Assert.Equal(UrlHandlerState.Current, UrlHandlerRegistration.Mac(current, id, current).State);
        Assert.Equal(UrlHandlerState.DifferentPath, UrlHandlerRegistration.Mac(current, id, other).State);
        Assert.Equal(UrlHandlerState.NotRegistered, UrlHandlerRegistration.Mac(current, "other.player", other).State);
        Assert.Equal(UrlHandlerState.Conflict, UrlHandlerRegistration.Mac(current, id, null).State);
        Assert.Equal(UrlHandlerState.Unavailable, UrlHandlerRegistration.Mac(null, id, other).State);
    }

    [Theory]
    [InlineData(OldLinuxCommand)]
    [InlineData("\"/usr/bin/dotnet\" \"/old path/openwave-p2p-radio.dll\" %u")]
    public void LinuxRepairsOnlyTheManagedLauncherWithoutChangingDefaults(string command)
    {
        WithDesktopFile(path =>
        {
            string original = DesktopEntry(command);
            File.WriteAllText(path, original);
            var stale = Inspect(path);

            Assert.Equal(UrlHandlerState.DifferentPath, stale.State);
            Assert.Equal(original, File.ReadAllText(path));
            UrlSchemeRegistration.WriteLinuxEntry(path, stale);
            Assert.Equal(UrlHandlerState.Current, Inspect(path).State);
            Assert.Equal(UrlHandlerState.NotRegistered, UrlSchemeRegistration.InspectLinux(path, () => "other.desktop").State);
            Assert.DoesNotContain("/old path/", File.ReadAllText(path), StringComparison.Ordinal);
        });
    }

    [Fact]
    public void LinuxRefusesReplacedOrCustomizedEntries()
    {
        WithDesktopFile(path =>
        {
            Assert.Equal(UrlHandlerState.NotRegistered, Inspect(path).State);
            string original = DesktopEntry(OldLinuxCommand);
            File.WriteAllText(path, original);
            var stale = Inspect(path);
            string[] conflicts =
            [
                original.Replace(DesktopApplicationMetadata.ManagedDesktopMarker, string.Empty),
                original.Replace("openwave-p2p-radio", "other"),
                original.Replace(" %u", " --custom %u"),
                $"{original}Exec=\"/other\" %u\n"
            ];

            foreach (string conflict in conflicts)
            {
                File.WriteAllText(path, conflict);
                Assert.Equal(UrlHandlerState.Conflict, Inspect(path).State);
                Assert.Throws<IOException>(() => UrlSchemeRegistration.WriteLinuxEntry(path, stale));
                Assert.Equal(conflict, File.ReadAllText(path));
            }

            string replaced = original.Replace("/old path/", "/another/");
            File.WriteAllText(path, replaced);
            Assert.Throws<IOException>(() => UrlSchemeRegistration.WriteLinuxEntry(path, stale));
            Assert.Equal(replaced, File.ReadAllText(path));
        });
    }

    [Fact]
    public void LinuxLeavesSymbolicLinksAndTheirTargetsUntouched()
    {
        if (!OperatingSystem.IsLinux())
        {
            return;
        }

        WithDesktopFile(path =>
        {
            string target = $"{path}.original";
            string contents = DesktopEntry(OldLinuxCommand);

            File.CreateSymbolicLink(path, target);
            Assert.Equal(UrlHandlerState.Conflict, Inspect(path).State);
            File.WriteAllText(target, contents);
            Assert.Equal(UrlHandlerState.Conflict, Inspect(path).State);
            Assert.Equal(contents, File.ReadAllText(target));
        });
    }

    [Fact]
    public async Task SettingsProtectsUnknownRegistrationsAndReadFailures()
    {
        var settings = new SettingsViewModel();
        var calls = 0;

        foreach (bool fail in new[] { false, true })
        {
            settings.Configure(() => fail ? throw new IOException("Read failed") : new(UrlHandlerState.Conflict),
                _ => calls++, _ => calls++, () => false, (_, _, _) => calls++);

            await settings.RefreshAsync();
            Assert.True(settings.ShowErrorIcon);
            Assert.False(settings.CanRegister);
            Assert.False(settings.CanUnregister);
            await settings.ChangeAsync(true);
            await settings.ChangeAsync(false);
            Assert.Equal(0, calls);
        }
    }

    [Fact]
    public async Task FailedUpdateRefreshesTheStatusWithoutReportingSuccess()
    {
        var settings = new SettingsViewModel();
        var state = UrlHandlerState.DifferentPath;
        var results = new List<bool>();

        settings.Configure(() => new(state), _ =>
        {
            state = UrlHandlerState.Conflict;
            throw new IOException("Registration changed.");
        }, _ => throw new InvalidOperationException(), () => false, (_, _, success) => results.Add(success));

        await settings.RefreshAsync();
        await settings.ChangeAsync(true);
        Assert.False(Assert.Single(results));
        Assert.True(settings.ShowErrorIcon);
        Assert.False(settings.CanUnregister);
        Assert.False(settings.CanRegister);
    }

    private static string DesktopEntry(string command) =>
        $"# OpenWave P2P Radio managed URL handler\n[Desktop Entry]\nType=Application\nName=OpenWave P2P Radio\nNoDisplay=true\nTerminal=false\nMimeType=x-scheme-handler/openwave;\nExec={command}\n";

    private static UrlHandlerRegistration Inspect(string path)
        => UrlSchemeRegistration.InspectLinux(path, () => ApplicationPaths.DesktopLinuxEntryName);

    private static void WithDesktopFile(Action<string> test)
    {
        var root = Directory.CreateTempSubdirectory("openwave-handler-");

        try
        {
            test(Path.Combine(root.FullName, ApplicationPaths.DesktopLinuxEntryName));
        }
        finally
        {
            root.Delete(recursive: true);
        }
    }
}
