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
using static OpenWave.Desktop.Infrastructure.DesktopApplicationMetadata;

namespace OpenWave.Desktop.Infrastructure;

/// <summary>
/// Per-user, explicit opt-in URL association that never changes system-wide defaults.
/// </summary>
internal static partial class UrlSchemeRegistration
{
    private static string ProductName => DesktopApplicationMetadata.Instance.Product;
    private static string StationInvitationName => $"{ProductName} Station Invitation";
    private const uint AssociationChanged = 0x08000000;
    private const uint ShellNotifyIdList = 0x0000;

    [LibraryImport("shell32.dll")]
    [SupportedOSPlatform("windows")]
    private static partial void SHChangeNotify(uint eventId, uint flags, nint item1, nint item2);
    private const string DesktopId = ApplicationPaths.DesktopLinuxEntryName;
    private const string SchemeMime = "x-scheme-handler/openwave";
    private const string MacLsRegister =
        "/System/Library/Frameworks/CoreServices.framework/Frameworks/LaunchServices.framework/Support/lsregister";

    public static bool IsRegistered()
    {
        if (OperatingSystem.IsWindows())
        {
            return IsRegisteredWindows();
        }

        if (OperatingSystem.IsLinux())
        {
            return File.Exists(ApplicationPaths.DesktopLinuxEntryFile) && QueryLinuxDefault() == DesktopId;
        }

        if (OperatingSystem.IsMacOS())
        {
            return FindMacBundle() is not null && MacLaunchServices.GetDefault() == MacBundleId;
        }

        return false;
    }

    public static void Register()
    {
        if (OperatingSystem.IsWindows())
        {
            RegisterWindows();
        }
        else if (OperatingSystem.IsLinux())
        {
            RegisterLinux();
        }
        else if (OperatingSystem.IsMacOS())
        {
            RegisterMac();
        }
        else
        {
            throw new PlatformNotSupportedException("URL handler registration is unavailable here.");
        }
    }

    public static void Unregister()
    {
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
        else
        {
            throw new PlatformNotSupportedException("URL handler registration is unavailable here.");
        }
    }

    [SupportedOSPlatform("windows")]
    private static bool IsRegisteredWindows()
    {
        using var scheme = Registry.CurrentUser.OpenSubKey(WindowsSchemeKey);
        using var capabilities = Registry.CurrentUser.OpenSubKey(WindowsCapabilitiesKey);
        using var associations = capabilities?.OpenSubKey("UrlAssociations");
        using var apps = Registry.CurrentUser.OpenSubKey(WindowsRegisteredAppsKey);

        return scheme?.GetValue("URL Protocol") is not null &&
            IsOwnedWindowsProgId() &&
            string.Equals(capabilities?.GetValue("ApplicationName") as string,
                ProductName, StringComparison.Ordinal) &&
            string.Equals(capabilities?.GetValue(WindowsOwnerValue) as string,
                WindowsProgId, StringComparison.Ordinal) &&
            string.Equals(associations?.GetValue("openwave") as string,
                WindowsProgId, StringComparison.Ordinal) &&
            string.Equals(apps?.GetValue(ProductName) as string,
                WindowsCapabilitiesKey, StringComparison.OrdinalIgnoreCase);
    }

    [SupportedOSPlatform("windows")]
    private static bool IsOwnedWindowsProgId()
    {
        using var id = Registry.CurrentUser.OpenSubKey(WindowsProgIdKey);
        using var command = id?.OpenSubKey(@"shell\open\command");

        return string.Equals(id?.GetValue(WindowsOwnerValue) as string,
                WindowsProgId, StringComparison.Ordinal) &&
            string.Equals(command?.GetValue(null) as string,
                UrlHandlerProcess.WindowsCommand(), StringComparison.OrdinalIgnoreCase);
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
            id.SetValue("URL Protocol", "");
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
                "Listen to signed peer-to-peer radio streams using openwave:// station invitations.");

            using var associations = capabilities.CreateSubKey("UrlAssociations") ??
                throw new IOException($"Unable to register {ProductName} URL associations.");

            associations.SetValue("openwave", WindowsProgId);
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

            app.SetValue("FriendlyAppName", ProductName);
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

        if (app?.GetValue("FriendlyAppName") is string friendly &&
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
            if (existing.GetValue("URL Protocol") is null)
            {
                throw new IOException("The openwave registry key is not a URL protocol registration.");
            }

            // Another application may already declare this scheme. Do not overwrite it.
            return;
        }

        using var scheme = Registry.CurrentUser.CreateSubKey(WindowsSchemeKey) ??
            throw new IOException("Unable to declare the openwave URL scheme.");

        scheme.SetValue(null, $"URL:{StationInvitationName}");
        scheme.SetValue("URL Protocol", "");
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
        if (!IsOwnedWindowsProgId())
        {
            return;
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
            using (var associations = capabilities?.OpenSubKey("UrlAssociations"))
            {
                removeCapabilities = string.Equals(capabilities?.GetValue(WindowsOwnerValue) as string,
                        WindowsProgId, StringComparison.Ordinal) &&
                    string.Equals(associations?.GetValue("openwave") as string,
                        WindowsProgId, StringComparison.Ordinal);
            }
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

        if (!string.Equals(app?.GetValue("FriendlyAppName") as string,
            ProductName, StringComparison.Ordinal))
        {
            return;
        }

        app!.DeleteValue("FriendlyAppName", throwOnMissingValue: false);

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
            !names.Contains("URL Protocol", StringComparer.Ordinal) ||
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

    private static bool IsManagedDesktopEntry(string path)
        => File.ReadAllText(path).StartsWith(ManagedDesktopMarker, StringComparison.Ordinal);

    private static void RegisterLinux()
    {
        string desktop = ApplicationPaths.DesktopLinuxEntryFile;

        if (File.Exists(desktop) && !IsManagedDesktopEntry(desktop))
        {
            throw new IOException($"An unmanaged desktop entry already uses the {ProductName} URL handler filename.");
        }

        string previous = QueryLinuxDefault();

        if (!string.IsNullOrWhiteSpace(previous) && previous != DesktopId)
        {
            SavePrevious("linux", previous);
        }

        Directory.CreateDirectory(Path.GetDirectoryName(desktop)!);
        File.WriteAllText(desktop, ManagedDesktopMarker +
            "[Desktop Entry]\nType=Application\nName=" + ProductName + "\nNoDisplay=true\n" +
            "Terminal=false\nMimeType=" + SchemeMime + ";\nExec=" + LinuxExec() + "\n", new UTF8Encoding(false));
        RunCommand("xdg-mime", "default", DesktopId, SchemeMime);

        if (QueryLinuxDefault() != DesktopId)
        {
            throw new InvalidOperationException($"The Linux desktop did not accept {ProductName} as the default URL handler.");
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

        if (File.Exists(desktop) && IsManagedDesktopEntry(desktop))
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
            foreach (var name in desktop.Split(':', StringSplitOptions.RemoveEmptyEntries))
            {
                if (name.All(c => char.IsLetterOrDigit(c) || c is '-' or '_'))
                {
                    files.Add(Path.Combine(config, $"{name.ToLowerInvariant()}-mimeapps.list"));
                }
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

        var lines = File.ReadAllLines(file).ToList();
        string section = string.Empty;
        var changed = false;

        for (var i = 0; i < lines.Count; i++)
        {
            string item = lines[i].Trim();

            if (item.StartsWith('[') && item.EndsWith(']'))
            {
                section = item;
            }

            if (section != "[Default Applications]" || !item.StartsWith($"{SchemeMime}=", StringComparison.Ordinal))
            {
                continue;
            }

            var handlers = item[(SchemeMime.Length + 1)..].Split(';', StringSplitOptions.RemoveEmptyEntries);

            if (!handlers.Contains(DesktopId, StringComparer.Ordinal))
            {
                continue;
            }

            var remaining = handlers.Where(x => x != DesktopId).ToArray();

            if (remaining.Length > 0)
            {
                lines[i] = $"{SchemeMime}={string.Join(';', remaining)};";
            }
            else
            {
                lines.RemoveAt(i);
                i--;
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
    private static void RegisterMac()
    {
        string bundle = FindMacBundle() ?? throw new InvalidOperationException(
            $"On macOS, launch {ProductName} from the packaged .app bundle to register openwave:// links.");
        // The release workflow declares CFBundleURLTypes before signing the bundle.
        string? previous = MacLaunchServices.GetDefault();

        if (!string.IsNullOrWhiteSpace(previous) && previous != MacBundleId)
        {
            SavePrevious("mac", previous);
        }

        RunCommand(MacLsRegister, "-f", bundle);
        MacLaunchServices.SetDefault(MacBundleId);

        if (!IsRegistered())
        {
            throw new InvalidOperationException($"Launch Services did not select {ProductName} as the URL handler.");
        }
    }

    [SupportedOSPlatform("macos")]
    private static void UnregisterMac()
    {
        string bundle = FindMacBundle() ?? throw new InvalidOperationException(
            $"On macOS, launch {ProductName} from the packaged .app bundle to unregister openwave:// links.");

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

        public static string? GetDefault()
        {
            var scheme = NewString("openwave");

            try
            {
                var value = LSCopyDefaultHandlerForURLScheme(scheme);

                if (value == 0)
                {
                    return null;
                }

                try
                {
                    var buffer = Marshal.AllocHGlobal(1024);

                    try
                    {
                        if (!CFStringGetCString(value, buffer, 1024, Utf8))
                        {
                            return null;
                        }

                        return Marshal.PtrToStringUTF8(buffer);
                    }
                    finally
                    {
                        Marshal.FreeHGlobal(buffer);
                    }
                }
                finally
                {
                    CFRelease(value);
                }
            }
            finally
            {
                CFRelease(scheme);
            }
        }

        public static void SetDefault(string bundleId)
        {
            var scheme = NewString("openwave");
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
