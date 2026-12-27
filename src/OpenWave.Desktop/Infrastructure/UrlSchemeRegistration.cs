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

using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using System.Text;
using Microsoft.Win32;
using OpenWave.Persistence.Infrastructure;
using OpenWave.Protocol.Identity;
using static OpenWave.Desktop.Infrastructure.DesktopApplicationMetadata;

namespace OpenWave.Desktop.Infrastructure;

/// <summary>
/// Per-user, explicit opt-in URL association that never changes system-wide defaults.
/// </summary>
internal static partial class UrlSchemeRegistration
{
    private static string ProductName => DesktopApplicationMetadata.Instance.Product;
    private static string StationInvitationName => $"{ProductName} Station Invitation";
    private const string UrlProtocolValueName = "URL Protocol";
    private const string FriendlyAppNameValueName = "FriendlyAppName";
    private const uint AssociationChanged = 0x08000000;
    private const uint ShellNotifyIdList = 0x0000;

    [LibraryImport("shell32.dll")]
    [SupportedOSPlatform("windows")]
    private static partial void SHChangeNotify(uint eventId, uint flags, nint item1, nint item2);
    private const string DesktopId = ApplicationPaths.DesktopLinuxEntryName;
    private const string SchemeMime = $"x-scheme-handler/{StationInvite.Scheme}";
    private const string MacLsRegister =
        "/System/Library/Frameworks/CoreServices.framework/Frameworks/LaunchServices.framework/Support/lsregister";

    internal static UrlHandlerRegistration Inspect()
    {
        if (OperatingSystem.IsWindows())
        {
            return InspectWindows();
        }

        if (OperatingSystem.IsLinux())
        {
            return InspectLinux(ApplicationPaths.DesktopLinuxEntryFile, QueryLinuxDefault);
        }

        if (OperatingSystem.IsMacOS())
        {
            return InspectMac();
        }

        return new(UrlHandlerState.Unavailable);
    }

    internal static void Register(UrlHandlerRegistration expected)
    {
        // Settings can remain open while another installation changes the association.
        if (expected.State is not (UrlHandlerState.NotRegistered or UrlHandlerState.DifferentPath) || Inspect() != expected)
        {
            throw RegistrationChanged();
        }

        if (OperatingSystem.IsWindows())
        {
            if (expected.State == UrlHandlerState.DifferentPath)
            {
                UpdateWindows(expected);
            }
            else
            {
                RegisterWindows();
            }
        }
        else if (OperatingSystem.IsLinux())
        {
            RegisterLinux(expected);
        }
        else if (OperatingSystem.IsMacOS())
        {
            RegisterMac(expected);
        }
    }

    internal static void Unregister(UrlHandlerRegistration expected)
    {
        if (expected.State != UrlHandlerState.Current || Inspect() != expected)
        {
            throw RegistrationChanged();
        }

        if (OperatingSystem.IsWindows())
        {
            UnregisterWindows();
        }
        else if (OperatingSystem.IsLinux())
        {
            UnregisterLinux();
        }
        else if (OperatingSystem.IsMacOS())
        {
            UnregisterMac();
        }
    }

    private static IOException RegistrationChanged() => new("The URL handler changed. Check its current status and try again.");

    [SupportedOSPlatform("windows")]
    private static UrlHandlerRegistration InspectWindows()
    {
        using var id = Registry.CurrentUser.OpenSubKey(WindowsProgIdKey);
        using var capabilities = Registry.CurrentUser.OpenSubKey(WindowsCapabilitiesKey);
        using var apps = Registry.CurrentUser.OpenSubKey(WindowsRegisteredAppsKey);
        using var scheme = Registry.CurrentUser.OpenSubKey(WindowsSchemeKey);
        object? registered = apps?.GetValue(ProductName);

        if (id is null && capabilities is null && registered is null)
        {
            return new(UrlHandlerState.NotRegistered);
        }

        using var associations = capabilities?.OpenSubKey("UrlAssociations");
        using var command = id?.OpenSubKey(@"shell\open\command");

        bool owned = scheme?.GetValue(UrlProtocolValueName) is not null &&
            id?.GetValue(WindowsOwnerValue) as string == WindowsProgId &&
            id.GetValue(UrlProtocolValueName) as string == string.Empty &&
            capabilities?.GetValue("ApplicationName") as string == ProductName &&
            capabilities.GetValue(WindowsOwnerValue) as string == WindowsProgId &&
            associations?.GetValue(StationInvite.Scheme) as string == WindowsProgId &&
            string.Equals(registered as string, WindowsCapabilitiesKey, StringComparison.OrdinalIgnoreCase);

        return UrlHandlerRegistration.Windows(owned, command?.GetValue(null) as string, UrlHandlerProcess.WindowsCommand());
    }

    [SupportedOSPlatform("windows")]
    private static void UpdateWindows(UrlHandlerRegistration expected)
    {
        // Only repair the existing OpenWave command and its matching icon. Keep the user's default.
        using var id = Registry.CurrentUser.OpenSubKey(WindowsProgIdKey) ?? throw RegistrationChanged();
        using var command = id.OpenSubKey(@"shell\open\command", writable: true) ?? throw RegistrationChanged();
        using var icon = id.OpenSubKey("DefaultIcon", writable: true);

        if (id.GetValue(WindowsOwnerValue) as string != WindowsProgId ||
            expected.Target is not { } target || command.GetValue(null) as string != target)
        {
            throw RegistrationChanged();
        }

        string oldIcon = $"{target[..(target.IndexOf('"', 1) + 1)]},0";

        if (IsWindowsPublishedExecutable() && icon is not null &&
            string.Equals(icon.GetValue(null) as string, oldIcon, StringComparison.OrdinalIgnoreCase))
        {
            icon.SetValue(null, $"\"{Environment.ProcessPath}\",0");
        }

        command.SetValue(null, UrlHandlerProcess.WindowsCommand());
        SHChangeNotify(AssociationChanged, ShellNotifyIdList, 0, 0);
    }

    [SupportedOSPlatform("windows")]
    private static void RegisterWindows()
    {
        CheckWindowsRegistrationOwnership();
        RegisterWindowsScheme();

        // The application-specific ProgID owns the open command. Do not assign a
        // system default or put an open command directly under the scheme key.
        using (var id = Registry.CurrentUser.CreateSubKey(WindowsProgIdKey) ??
            throw new IOException($"Unable to register the {ProductName} URL ProgID."))
        {
            id.SetValue(null, StationInvitationName);
            id.SetValue(UrlProtocolValueName, "");
            id.SetValue(WindowsOwnerValue, WindowsProgId);

            using var command = id.CreateSubKey(@"shell\open\command") ??
                throw new IOException($"Unable to register the {ProductName} URL command.");

            command.SetValue(null, UrlHandlerProcess.WindowsCommand());

            if (IsWindowsPublishedExecutable())
            {
                using var icon = id.CreateSubKey("DefaultIcon") ??
                    throw new IOException($"Unable to register the {ProductName} icon.");

                icon.SetValue(null, $"\"{Environment.ProcessPath}\",0");
            }
        }

        using (var capabilities = Registry.CurrentUser.CreateSubKey(WindowsCapabilitiesKey) ??
            throw new IOException($"Unable to register {ProductName} capabilities."))
        {
            capabilities.SetValue(WindowsOwnerValue, WindowsProgId);
            capabilities.SetValue("ApplicationName", ProductName);
            capabilities.SetValue("ApplicationDescription",
                $"Listen to signed peer-to-peer radio streams using {StationInvite.Scheme}:// station invitations.");

            using var associations = capabilities.CreateSubKey("UrlAssociations") ??
                throw new IOException($"Unable to register {ProductName} URL associations.");

            associations.SetValue(StationInvite.Scheme, WindowsProgId);
        }

        using (var registered = Registry.CurrentUser.CreateSubKey(WindowsRegisteredAppsKey) ??
            throw new IOException($"Unable to register {ProductName} with Windows Default apps."))
        {
            registered.SetValue(ProductName, WindowsCapabilitiesKey);
        }

        // ASSOCSTR_FRIENDLYAPPNAME can obtain this name when the native executable
        // is the protocol target. Never alter the registered identity of dotnet.exe.
        if (IsWindowsPublishedExecutable())
        {
            using var app = Registry.CurrentUser.CreateSubKey(DesktopApplicationMetadata.Instance.WindowsAppClassKey) ??
                throw new IOException($"Unable to register the {ProductName} friendly name.");

            app.SetValue(FriendlyAppNameValueName, ProductName);
        }

        SHChangeNotify(AssociationChanged, ShellNotifyIdList, 0, 0);
    }

    [SupportedOSPlatform("windows")]
    private static void CheckWindowsRegistrationOwnership()
    {
        using var id = Registry.CurrentUser.OpenSubKey(WindowsProgIdKey);

        if (id is not null && !string.Equals(id.GetValue(WindowsOwnerValue) as string,
            WindowsProgId, StringComparison.Ordinal))
        {
            throw new IOException($"The {ProductName} ProgID is owned by another registration.");
        }

        using var caps = Registry.CurrentUser.OpenSubKey(WindowsCapabilitiesKey);

        if (caps is not null && !string.Equals(caps.GetValue(WindowsOwnerValue) as string,
            WindowsProgId, StringComparison.Ordinal))
        {
            throw new IOException($"The {ProductName} capabilities key is owned by another registration.");
        }

        using var apps = Registry.CurrentUser.OpenSubKey(WindowsRegisteredAppsKey);

        if (apps?.GetValue(ProductName) is string current &&
            !string.Equals(current, WindowsCapabilitiesKey, StringComparison.OrdinalIgnoreCase))
        {
            throw new IOException($"Another application already uses the {ProductName} registration name.");
        }

        if (!IsWindowsPublishedExecutable())
        {
            return;
        }

        using var app = Registry.CurrentUser.OpenSubKey(DesktopApplicationMetadata.Instance.WindowsAppClassKey);

        if (app?.GetValue(FriendlyAppNameValueName) is string friendly &&
            !string.Equals(friendly, ProductName, StringComparison.Ordinal))
        {
            throw new IOException("Another application owns this Windows friendly-name entry.");
        }
    }

    [SupportedOSPlatform("windows")]
    private static void RegisterWindowsScheme()
    {
        using var existing = Registry.CurrentUser.OpenSubKey(WindowsSchemeKey);

        if (existing is not null)
        {
            if (existing.GetValue(UrlProtocolValueName) is null)
            {
                throw new IOException($"The {StationInvite.Scheme} registry key is not a URL protocol registration.");
            }

            // Another application may already declare this scheme. Do not overwrite it.
            return;
        }

        using var scheme = Registry.CurrentUser.CreateSubKey(WindowsSchemeKey) ??
            throw new IOException($"Unable to declare the {StationInvite.Scheme} URL scheme.");

        scheme.SetValue(null, $"URL:{StationInvitationName}");
        scheme.SetValue(UrlProtocolValueName, "");
        scheme.SetValue(WindowsOwnerValue, WindowsProgId);
    }

    [SupportedOSPlatform("windows")]
    private static bool IsWindowsPublishedExecutable()
        => string.Equals(Path.GetFileName(Environment.ProcessPath), DesktopApplicationMetadata.Instance.WindowsExeName,
            StringComparison.OrdinalIgnoreCase);

    [SupportedOSPlatform("windows")]
    private static void UnregisterWindows()
    {
        // A different installation may have replaced the ProgID's launch command.
        // In that case, leave its keys and all user-selected defaults untouched.
        if (InspectWindows().State != UrlHandlerState.Current)
        {
            throw RegistrationChanged();
        }

        using (var apps = Registry.CurrentUser.OpenSubKey(WindowsRegisteredAppsKey, writable: true))
        {
            if (string.Equals(apps?.GetValue(ProductName) as string,
                WindowsCapabilitiesKey, StringComparison.OrdinalIgnoreCase))
            {
                apps!.DeleteValue(ProductName, throwOnMissingValue: false);
            }
        }

        bool removeCapabilities;

        using (var capabilities = Registry.CurrentUser.OpenSubKey(WindowsCapabilitiesKey))
        {
            using var associations = capabilities?.OpenSubKey("UrlAssociations");
            removeCapabilities = string.Equals(capabilities?.GetValue(WindowsOwnerValue) as string,
                    WindowsProgId, StringComparison.Ordinal) &&
                string.Equals(associations?.GetValue(StationInvite.Scheme) as string,
                    WindowsProgId, StringComparison.Ordinal);
        }

        if (removeCapabilities)
        {
            Registry.CurrentUser.DeleteSubKeyTree(WindowsCapabilitiesKey, throwOnMissingSubKey: false);
        }

        Registry.CurrentUser.DeleteSubKeyTree(WindowsProgIdKey, throwOnMissingSubKey: false);
        RemoveWindowsFriendlyName();
        RemoveWindowsScheme();
        SHChangeNotify(AssociationChanged, ShellNotifyIdList, 0, 0);
    }

    [SupportedOSPlatform("windows")]
    private static void RemoveWindowsFriendlyName()
    {
        if (!IsWindowsPublishedExecutable())
        {
            return;
        }

        using var app = Registry.CurrentUser.OpenSubKey(DesktopApplicationMetadata.Instance.WindowsAppClassKey, writable: true);

        if (!string.Equals(app?.GetValue(FriendlyAppNameValueName) as string,
            ProductName, StringComparison.Ordinal))
        {
            return;
        }

        app!.DeleteValue(FriendlyAppNameValueName, throwOnMissingValue: false);

        if (app.SubKeyCount != 0 || app.ValueCount != 0)
        {
            return;
        }

        // Delete only the now-empty entry, preserving any other application metadata.
        app.Close();

        using var applications = Registry.CurrentUser.OpenSubKey(WindowsApplicationsKey, writable: true);

        applications?.DeleteSubKey(DesktopApplicationMetadata.Instance.WindowsExeName, throwOnMissingSubKey: false);
    }

    [SupportedOSPlatform("windows")]
    private static void RemoveWindowsScheme()
    {
        using var scheme = Registry.CurrentUser.OpenSubKey(WindowsSchemeKey);

        if (scheme is null ||
            !string.Equals(scheme.GetValue(WindowsOwnerValue) as string,
                WindowsProgId, StringComparison.Ordinal) || scheme.SubKeyCount != 0)
        {
            return;
        }

        // Do not remove a scheme customized by another app or by the user.
        var names = scheme.GetValueNames();

        if (names.Length != 3 || !names.Contains("", StringComparer.Ordinal) ||
            !names.Contains(UrlProtocolValueName, StringComparer.Ordinal) ||
            !names.Contains(WindowsOwnerValue, StringComparer.Ordinal) ||
            !string.Equals(scheme.GetValue(null) as string,
                $"URL:{StationInvitationName}", StringComparison.Ordinal))
        {
            return;
        }

        scheme.Close();
        Registry.CurrentUser.DeleteSubKey(WindowsSchemeKey, throwOnMissingSubKey: false);
    }

    private static string LinuxExec()
    {
        var command = UrlHandlerProcess.CreateLaunchForDesktopEntry();

        // Desktop Entry Exec field quoting: escape backslash, double quote and reserved characters.
        return $"{string.Join(" ", command.Select(EscapeDesktopArgument))} %u";
    }

    private static string EscapeDesktopArgument(string arg)
    {
        if (arg.Any(char.IsControl) || arg.Contains('%'))
        {
            throw new InvalidOperationException("The executable path contains unsupported desktop-entry characters.");
        }

        return "\"" + arg.Replace("\\", "\\\\").Replace("\"", "\\\"")
            .Replace("$", "\\$").Replace("`", "\\`") + "\"";
    }

    private static string LinuxEntryPrefix =>
        $"""
        {ManagedDesktopMarker}[Desktop Entry]
        Type=Application
        Name={ProductName}
        NoDisplay=true
        Terminal=false
        MimeType={SchemeMime};
        Exec=
        """.ReplaceLineEndings("\n");

    private static string LinuxEntry() => $"{LinuxEntryPrefix}{LinuxExec()}\n";

    internal static UrlHandlerRegistration InspectLinux(string desktop, Func<string> queryDefault)
    {
        var file = new FileInfo(desktop);

        if (file.LinkTarget is not null || Directory.Exists(desktop))
        {
            return new(UrlHandlerState.Conflict);
        }

        if (!file.Exists)
        {
            return new(UrlHandlerState.NotRegistered);
        }

        string contents = File.ReadAllText(desktop);
        string prefix = LinuxEntryPrefix;

        if (!contents.StartsWith(prefix, StringComparison.Ordinal) || !contents.EndsWith('\n'))
        {
            return new(UrlHandlerState.Conflict);
        }

        string command = contents[prefix.Length..^1];

        if (command != LinuxExec())
        {
            return UrlHandlerRegistration.LinuxTarget(command);
        }

        var state = queryDefault() == DesktopId ? UrlHandlerState.Current : UrlHandlerState.NotRegistered;

        return new(state, command);
    }

    private static void RegisterLinux(UrlHandlerRegistration expected)
    {
        string desktop = ApplicationPaths.DesktopLinuxEntryFile;

        if (expected.State == UrlHandlerState.DifferentPath)
        {
            // Repair only the launcher. Preserve the selected default and saved previous handler.
            WriteLinuxEntry(desktop, expected);
            return;
        }

        string previous = QueryLinuxDefault();

        if (!string.IsNullOrWhiteSpace(previous) && previous != DesktopId)
        {
            SavePrevious("linux", previous);
        }

        if (expected.Target is null)
        {
            WriteLinuxEntry(desktop, expected);
        }

        RunCommand("xdg-mime", "default", DesktopId, SchemeMime);

        if (QueryLinuxDefault() != DesktopId)
        {
            throw new InvalidOperationException($"The Linux desktop did not accept {ProductName} as the default URL handler.");
        }
    }

    internal static void WriteLinuxEntry(string desktop, UrlHandlerRegistration expected)
    {
        string directory = Path.GetDirectoryName(desktop)!;
        Directory.CreateDirectory(directory);
        string temporary = Path.Combine(directory, Path.GetRandomFileName());
        var stream = new FileStream(temporary, FileMode.CreateNew, FileAccess.Write, FileShare.None);

        try
        {
            using (stream)
            {
                stream.Write(Encoding.UTF8.GetBytes(LinuxEntry()));
            }

            bool update = expected.State == UrlHandlerState.DifferentPath;

            if (InspectLinux(desktop, QueryLinuxDefault) != expected || (!update && expected.Target is not null))
            {
                throw RegistrationChanged();
            }

            File.Move(temporary, desktop, overwrite: update);
        }
        finally
        {
            File.Delete(temporary);
        }
    }

    private static void UnregisterLinux()
    {
        if (QueryLinuxDefault() == DesktopId)
        {
            string? previous = ReadPrevious("linux");

            if (!string.IsNullOrWhiteSpace(previous) && previous != DesktopId)
            {
                RunCommand("xdg-mime", "default", previous, SchemeMime);
            }
            else
            {
                RemoveLinuxDefaults();
            }
        }

        string desktop = ApplicationPaths.DesktopLinuxEntryFile;

        if (new FileInfo(desktop).LinkTarget is null && File.ReadAllText(desktop) == LinuxEntry())
        {
            File.Delete(desktop);
        }

        ClearPrevious("linux");
    }

    private static void RemoveLinuxDefaults()
    {
        // The desktop environment can write defaults in desktop-specific mimeapps.list files.
        string config = ApplicationPaths.DesktopLinuxConfigDirectory;
        var files = new List<string> { Path.Combine(config, "mimeapps.list") };
        string? desktop = Environment.GetEnvironmentVariable("XDG_CURRENT_DESKTOP");

        if (!string.IsNullOrWhiteSpace(desktop))
        {
            var names = desktop.Split(':', StringSplitOptions.RemoveEmptyEntries);

            foreach (string name in names.Where(name => name.All(c => char.IsLetterOrDigit(c) || c is '-' or '_')))
            {
                files.Add(Path.Combine(config, $"{name.ToLowerInvariant()}-mimeapps.list"));
            }
        }

        files.Add(Path.Combine(ApplicationPaths.DesktopLinuxApplicationsDirectory, "mimeapps.list"));

        foreach (var file in files.Distinct(StringComparer.Ordinal))
        {
            RemoveDefaultLine(file);
        }
    }

    private static void RemoveDefaultLine(string file)
    {
        if (!File.Exists(file))
        {
            return;
        }

        var lines = new List<string>();
        var inDefaults = false;
        var changed = false;

        foreach (string line in File.ReadLines(file))
        {
            string item = line.Trim();

            if (item.StartsWith('[') && item.EndsWith(']'))
            {
                inDefaults = item == "[Default Applications]";
            }

            if (!inDefaults || !item.StartsWith($"{SchemeMime}=", StringComparison.Ordinal))
            {
                lines.Add(line);
                continue;
            }

            var handlers = item[(SchemeMime.Length + 1)..].Split(';', StringSplitOptions.RemoveEmptyEntries);
            var remaining = handlers.Where(handler => handler != DesktopId).ToArray();

            if (remaining.Length == handlers.Length)
            {
                lines.Add(line);
                continue;
            }

            if (remaining.Length > 0)
            {
                lines.Add($"{SchemeMime}={string.Join(';', remaining)};");
            }

            changed = true;
        }

        if (changed)
        {
            File.WriteAllLines(file, lines);
        }
    }

    private static string QueryLinuxDefault() => RunCommand("xdg-mime", "query", "default", SchemeMime).Trim();

    private static string RunCommand(string program, params string[] args)
    {
        var info = new ProcessStartInfo(program)
        {
            UseShellExecute = false,
            RedirectStandardOutput = true,
            RedirectStandardError = true
        };

        foreach (var arg in args)
        {
            info.ArgumentList.Add(arg);
        }

        using var process = Process.Start(info) ?? throw new IOException($"Cannot start {program}.");
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(5));
        // Both streams are redirected. Drain them concurrently to avoid pipe-buffer deadlocks.
        var stdout = process.StandardOutput.ReadToEndAsync(timeout.Token);
        var stderr = process.StandardError.ReadToEndAsync(timeout.Token);

        try
        {
            Task.WhenAll(stdout, stderr, process.WaitForExitAsync(timeout.Token))
                .WaitAsync(timeout.Token).GetAwaiter().GetResult();
        }
        catch (OperationCanceledException) when (timeout.IsCancellationRequested)
        {
            try
            {
                if (!process.HasExited)
                {
                    process.Kill();
                }
            }
            catch (InvalidOperationException)
            {
                // The command exited while handling its timeout.
            }

            throw new TimeoutException($"{program} did not finish in time.");
        }

        if (process.ExitCode != 0)
        {
            throw new InvalidOperationException($"{program} failed: {stderr.Result.Trim()}");
        }

        return stdout.Result;
    }

    internal static string? FindMacBundle()
    {
        if (!OperatingSystem.IsMacOS())
        {
            return null;
        }

        string? executable = Environment.ProcessPath;

        if (executable is null)
        {
            return null;
        }

        var directory = new DirectoryInfo(Path.GetDirectoryName(executable)!);

        while (directory is not null)
        {
            if (directory.Name.EndsWith(".app", StringComparison.OrdinalIgnoreCase) &&
                File.Exists(Path.Combine(directory.FullName, "Contents", "Info.plist")))
            {
                return directory.FullName;
            }

            directory = directory.Parent;
        }

        return null;
    }

    [SupportedOSPlatform("macos")]
    private static UrlHandlerRegistration InspectMac()
    {
        string? bundle = FindMacBundle();

        if (bundle is null || !MacLaunchServices.IsOpenWaveBundle())
        {
            return new(UrlHandlerState.Unavailable);
        }

        string? handler = MacLaunchServices.GetDefault();
        string? resolved = handler == MacBundleId ? MacLaunchServices.GetDefaultPath() : null;

        return UrlHandlerRegistration.Mac(bundle, handler, resolved);
    }

    [SupportedOSPlatform("macos")]
    private static void RegisterMac(UrlHandlerRegistration expected)
    {
        string bundle = FindMacBundle() ?? throw RegistrationChanged();
        bool update = expected.State == UrlHandlerState.DifferentPath;

        if (!update && !string.IsNullOrWhiteSpace(expected.Target))
        {
            SavePrevious("mac", expected.Target);
        }

        // Refresh this bundle only. Never deregister a different installation to force a switch.
        RunCommand(MacLsRegister, "-f", bundle);

        if (!update)
        {
            MacLaunchServices.SetDefault(MacBundleId);
        }

        if (InspectMac().State != UrlHandlerState.Current)
        {
            throw new InvalidOperationException($"Launch Services did not select this copy of {ProductName}. Check for other installed copies.");
        }
    }

    [SupportedOSPlatform("macos")]
    private static void UnregisterMac()
    {
        string bundle = FindMacBundle() ?? throw new InvalidOperationException(
            $"On macOS, launch {ProductName} from the packaged .app bundle to unregister {StationInvite.Scheme}:// links.");

        if (MacLaunchServices.GetDefault() != MacBundleId)
        {
            return;
        }

        string? previous = ReadPrevious("mac");

        if (!string.IsNullOrWhiteSpace(previous) && previous != MacBundleId)
        {
            MacLaunchServices.SetDefault(previous);
        }
        else
        {
            // Launch Services has no public API to clear a scheme's default handler.
            // Deregister our bundle as a candidate. MacOS can rediscover it later.
            RunCommand(MacLsRegister, "-u", bundle);
        }

        if (MacLaunchServices.GetDefault() == MacBundleId)
        {
            throw new InvalidOperationException($"macOS still selects {ProductName}. Select another handler or " +
                "remove the app bundle. Launch Services may rediscover bundled URL schemes.");
        }

        ClearPrevious("mac");
    }

    private static void SavePrevious(string platform, string value)
    {
        string path = ApplicationPaths.GetDesktopUrlHandlerStateFile(platform);

        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, value);
    }

    private static string? ReadPrevious(string platform)
    {
        string path = ApplicationPaths.GetDesktopUrlHandlerStateFile(platform);

        return File.Exists(path) ? File.ReadAllText(path).Trim() : null;
    }

    private static void ClearPrevious(string platform)
    {
        string path = ApplicationPaths.GetDesktopUrlHandlerStateFile(platform);

        if (File.Exists(path))
        {
            File.Delete(path);
        }
    }

    /// <summary>
    /// Minimal CoreFoundation interop, keeping the Desktop project on net10.0.
    /// </summary>
    [SupportedOSPlatform("macos")]
    private static partial class MacLaunchServices
    {
        private const uint Utf8 = 0x08000100;
        private const string CoreFoundation = "/System/Library/Frameworks/CoreFoundation.framework/CoreFoundation";
        private const string CoreServices = "/System/Library/Frameworks/CoreServices.framework/CoreServices";

        [LibraryImport(CoreFoundation, StringMarshalling = StringMarshalling.Utf8)]
        private static partial nint CFStringCreateWithCString(nint allocator, string text, uint encoding);
        [LibraryImport(CoreFoundation)]
        [return: MarshalAs(UnmanagedType.I1)]
        private static partial bool CFStringGetCString(nint value, nint buffer, nint size, uint encoding);
        [LibraryImport(CoreFoundation)]
        private static partial void CFRelease(nint value);
        [LibraryImport(CoreServices)]
        private static partial nint LSCopyDefaultHandlerForURLScheme(nint scheme);
        [LibraryImport(CoreServices)]
        private static partial int LSSetDefaultHandlerForURLScheme(nint scheme, nint bundleId);

        [LibraryImport(CoreFoundation)]
        private static partial nint CFBundleGetMainBundle();
        [LibraryImport(CoreFoundation)]
        private static partial nint CFBundleCreate(nint allocator, nint url);
        [LibraryImport(CoreFoundation)]
        private static partial nint CFBundleGetIdentifier(nint bundle);
        [LibraryImport(CoreFoundation)]
        private static partial nint CFURLCreateWithString(nint allocator, nint text, nint baseUrl);
        [LibraryImport(CoreFoundation)]
        private static partial nint CFURLCopyFileSystemPath(nint url, nint style);
        [LibraryImport(CoreServices)]
        private static partial nint LSCopyDefaultApplicationURLForURL(nint url, uint roles, nint error);

        public static bool IsOpenWaveBundle() => HasOpenWaveIdentifier(CFBundleGetMainBundle());

        private static bool HasOpenWaveIdentifier(nint bundle) => bundle != 0 && ReadString(CFBundleGetIdentifier(bundle)) == MacBundleId;

        private static bool IsOpenWaveApplication(nint url)
        {
            // Verify the resolved application as well as the scheme preference, which can be stale.
            var bundle = CFBundleCreate(0, url);

            if (bundle == 0)
            {
                return false;
            }

            try
            {
                return HasOpenWaveIdentifier(bundle);
            }
            finally
            {
                CFRelease(bundle);
            }
        }

        public static string? GetDefault()
        {
            var scheme = NewString(StationInvite.Scheme);

            try
            {
                return ReadAndRelease(LSCopyDefaultHandlerForURLScheme(scheme));
            }
            finally
            {
                CFRelease(scheme);
            }
        }

        public static string? GetDefaultPath()
        {
            const uint allRoles = uint.MaxValue;
            const int posixPathStyle = 0;
            var text = NewString(StationInvite.Scheme + "://join/");
            nint url = 0;
            nint application = 0;

            try
            {
                url = CFURLCreateWithString(0, text, 0);

                if (url == 0)
                {
                    return null;
                }

                application = LSCopyDefaultApplicationURLForURL(url, allRoles, 0);

                if (application == 0 || !IsOpenWaveApplication(application))
                {
                    return null;
                }

                return ReadAndRelease(CFURLCopyFileSystemPath(application, posixPathStyle));
            }
            finally
            {
                if (application != 0)
                {
                    CFRelease(application);
                }

                if (url != 0)
                {
                    CFRelease(url);
                }

                CFRelease(text);
            }
        }

        private static string? ReadAndRelease(nint value)
        {
            try
            {
                return ReadString(value);
            }
            finally
            {
                if (value != 0)
                {
                    CFRelease(value);
                }
            }
        }

        private static string? ReadString(nint value)
        {
            if (value == 0)
            {
                return null;
            }

            const int capacity = 4096;
            var buffer = Marshal.AllocHGlobal(capacity);

            try
            {
                if (!CFStringGetCString(value, buffer, capacity, Utf8))
                {
                    throw new InvalidOperationException("Unable to read the Launch Services registration.");
                }

                return Marshal.PtrToStringUTF8(buffer);
            }
            finally
            {
                Marshal.FreeHGlobal(buffer);
            }
        }

        public static void SetDefault(string bundleId)
        {
            var scheme = NewString(StationInvite.Scheme);
            var handler = NewString(bundleId);

            try
            {
                var status = LSSetDefaultHandlerForURLScheme(scheme, handler);

                if (status != 0)
                {
                    throw new InvalidOperationException(
                    $"Launch Services registration failed (OSStatus {status}).");
                }
            }
            finally
            {
                CFRelease(handler);
                CFRelease(scheme);
            }
        }

        private static nint NewString(string text) => CFStringCreateWithCString(0, text, Utf8);
    }
}
