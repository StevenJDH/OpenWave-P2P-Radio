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

using System.Reflection;
using System.Text.RegularExpressions;

namespace OpenWave.Persistence.Infrastructure;

/// <summary>
/// Metadata for an explicitly selected application assembly.
/// </summary>
public partial class ApplicationMetadata
{
    private readonly AssemblyMetadataAttribute[] _attributes;

    public string ExecutableName { get; }
    public string Product { get; }
    public Version Version { get; }
    public string Authors { get; }
    public string Copyright { get; }
    public string RepositoryUrl { get; }

    protected ApplicationMetadata(Assembly assembly)
    {
        ArgumentNullException.ThrowIfNull(assembly);

        var assemblyName = assembly.GetName();

        ExecutableName = assemblyName.Name ?? throw new InvalidOperationException("Could not determine the application executable name.");
        Version = assemblyName.Version ?? throw new InvalidOperationException("Could not determine the application version.");
        Product = assembly.GetCustomAttribute<AssemblyProductAttribute>()?.Product ?? ExecutableName;
        Copyright = FormatCopyright(assembly.GetCustomAttribute<AssemblyCopyrightAttribute>()?.Copyright ?? string.Empty, DateTime.Now.Year);
        _attributes = assembly.GetCustomAttributes<AssemblyMetadataAttribute>().ToArray();
        Authors = GetMetadata("Authors");
        RepositoryUrl = GetMetadata("RepositoryUrl");
    }

    public static ApplicationMetadata FromAssembly(Assembly assembly) => new(assembly);

    protected string GetMetadata(string key)
        => _attributes.FirstOrDefault(attribute => attribute.Key == key)?.Value ?? string.Empty;

    [GeneratedRegex(@"(?<start>[0-9]{4})(?:-[0-9]{4})?$", RegexOptions.None, matchTimeoutMilliseconds: 1000)]
    private static partial Regex CopyrightYearRegex();

    // Keep the original year, and append a current-year suffix
    // only when the current year is newer than the final one.
    public static string FormatCopyright(string copyright, int currentYear)
        => CopyrightYearRegex().Replace(copyright, match =>
        {
            int lastYear = int.Parse(match.Value[^4..]);

            return currentYear > lastYear ? $"{match.Groups["start"].Value}-{currentYear}" : match.Value;
        });
}
