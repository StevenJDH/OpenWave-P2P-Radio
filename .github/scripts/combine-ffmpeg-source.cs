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

// A release-only .NET 10 file-based application. No native compilation is needed.
#:property PublishAot=false

using System.Formats.Tar;
using System.IO.Compression;
using System.Security.Cryptography;
using System.Text.Json.Nodes;

internal static class CombineFfmpegSource
{
    private const string ReferenceRid = "linux-x64";

    private static readonly string[] Rids = ["win-x64", "win-arm64", "linux-x64", "linux-arm64", "osx-x64", "osx-arm64"];

    private static readonly string[] RequiredSourceFiles =
    [
        "SHA512SUMS", "SHA256SUMS", "vcpkg-pinned.zip", "ffmpeg/portfile.cmake", "mp3lame/portfile.cmake",
        ".github/scripts/prepare-ffmpeg.ps1", ".github/scripts/test-ffmpeg.sh",
        ".github/scripts/shared/ffmpeg-tools.ps1", ".github/scripts/combine-ffmpeg-source.cs",
        ".github/actions/merge-macos-universal/merge-macos-universal.sh",
        ".github/actions/merge-ffmpeg-macos-universal/merge-ffmpeg-macos-universal.sh",
        "src/OpenWave.NativeFFmpeg/cmake/AudioProfile.cmake", "docs/technical/FFMPEG-BUILD.md"
    ];

    private static readonly string[] RequiredRuntimeFiles =
    [
        "BUILD-CONFIG.txt", "licenses/FFMPEG-LICENSE.txt", "licenses/LAME-LICENSE.txt", "licenses/SOURCE.txt"
    ];

    private static int Main(string[] args)
    {
        if (args is ["--help"])
        {
            PrintUsage();

            return 0;
        }

        if (args is ["pack-input", var stage, var inputArchive])
        {
            PackInput(stage, inputArchive);

            return 0;
        }

        if (args.Length != 3 || !IsReleaseVersion(args[2]))
        {
            PrintUsage();

            return 2;
        }

        var pins = ReadPins("src/OpenWave.NativeFFmpeg/cmake/pins.json");
        var archive = Path.Combine(args[1], $"openwave-ffmpeg-source-{args[2]}.tar.gz");

        Combine(args[0], archive, args[2], pins);
        Console.WriteLine($"Combined FFmpeg corresponding source: {archive}");

        return 0;
    }

    private static void PrintUsage() => Console.WriteLine("""
        From the repository root:
          dotnet run --file .github/scripts/combine-ffmpeg-source.cs -- <input-directory> <output-directory> <four-part-release-version>
          dotnet run --file .github/scripts/combine-ffmpeg-source.cs -- pack-input <stage-directory> <input-archive>
        """);

    private static bool IsReleaseVersion(string version)
    {
        var parts = version.Split('.');

        return parts.Length == 4 && parts.All(part => part.Length > 0 && part.All(char.IsAsciiDigit));
    }

    private static void RequireFile(string path)
    {
        var file = new FileInfo(path);

        if (!file.Exists || file.Length == 0)
        {
            throw new InvalidDataException($"Missing or empty corresponding-source file: {path}");
        }
    }

    private static JsonNode ReadPins(string path)
    {
        RequireFile(path);

        return JsonNode.Parse(File.ReadAllText(path)) ?? throw new InvalidDataException($"Invalid pins: {path}");
    }

    private static string Digest(string path, Func<Stream, byte[]> hash)
    {
        using var stream = File.OpenRead(path);

        return Convert.ToHexString(hash(stream));
    }

    private static void VerifyPinnedArchive(
        string directory,
        JsonNode pins,
        string component,
        string algorithm,
        Func<Stream, byte[]> hash)
    {
        var pin = pins[component] ?? throw new InvalidDataException($"Missing pin: {component}");
        var name = pin["file"]?.GetValue<string>() ?? throw new InvalidDataException($"Missing archive name: {component}");
        var expected = pin[algorithm]?.GetValue<string>() ?? throw new InvalidDataException($"Missing checksum: {component}");
        var archive = Path.Combine(directory, name);

        RequireFile(archive);

        if (!string.Equals(Digest(archive, hash), expected, StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidDataException($"Pinned source checksum mismatch: {archive}");
        }
    }

    private static void VerifyPins(string source, JsonNode pins)
    {
        var localPins = Path.Combine(source, "src/OpenWave.NativeFFmpeg/cmake/pins.json");

        if (!JsonNode.DeepEquals(ReadPins(localPins), pins))
        {
            throw new InvalidDataException($"Source input pins do not match the release checkout: {localPins}");
        }

        VerifyPinnedArchive(source, pins, "ffmpeg", "sha512", SHA512.HashData);
        VerifyPinnedArchive(source, pins, "lame", "sha256", SHA256.HashData);
    }

    private static void VerifyInput(string directory, string rid, JsonNode pins)
    {
        var source = Path.Combine(directory, "source");

        VerifyPins(source, pins);

        foreach (var name in RequiredSourceFiles)
        {
            RequireFile(Path.Combine(source, name));
        }

        RequireFile(Path.Combine(source, $"triplets/openwave-{rid}.cmake"));

        var runtime = Path.Combine(directory, "Native/FFmpeg");

        foreach (var name in RequiredRuntimeFiles)
        {
            RequireFile(Path.Combine(runtime, name));
        }

        var record = Path.Combine(runtime, "BUILD-CONFIG.txt");

        if (!File.ReadLines(record).Contains($"RID: {rid}", StringComparer.Ordinal))
        {
            throw new InvalidDataException($"Build record RID mismatch: {record}");
        }
    }

    // Only the two expected trees, with no traversal, links or special files, may be extracted.
    private static string GetEntryPath(string destination, string name)
    {
        var relative = name.TrimEnd('/');
        var parts = relative.Split('/');

        if (parts[0] is not ("source" or "Native") || relative.Contains('\\') || relative.Contains(':') ||
            relative.Any(char.IsControl) || parts.Any(part => !IsSafePathPart(part)))
        {
            throw new InvalidDataException($"Unexpected source input entry: {name}");
        }

        return Path.Combine(destination, relative);
    }

    private static bool IsSafePathPart(string part) =>
        part.Length > 0 && part is not ("." or "..") && !part.EndsWith(' ') && !part.EndsWith('.');

    private static void ExtractInput(string archive, string destination)
    {
        using var file = File.OpenRead(archive);
        using var gzip = new GZipStream(file, CompressionMode.Decompress);
        using var reader = new TarReader(gzip);

        while (reader.GetNextEntry() is { } entry)
        {
            // PAX global headers describe metadata, not files to extract.
            if (entry.EntryType == TarEntryType.GlobalExtendedAttributes)
            {
                continue;
            }

            var path = GetEntryPath(destination, entry.Name);

            ExtractEntry(entry, path);
        }
    }

    private static void ExtractEntry(TarEntry entry, string path)
    {
        if (entry.EntryType == TarEntryType.Directory)
        {
            Directory.CreateDirectory(path);

            return;
        }

        if (entry.EntryType is not (TarEntryType.RegularFile or TarEntryType.V7RegularFile))
        {
            throw new InvalidDataException($"Unexpected archive entry type: {entry.Name}");
        }

        Directory.CreateDirectory(Path.GetDirectoryName(path)!);

        using (var output = new FileStream(path, FileMode.CreateNew, FileAccess.Write))
        {
            entry.DataStream?.CopyTo(output);

            if (output.Length != entry.Length)
            {
                throw new InvalidDataException($"Incomplete source input entry: {entry.Name}");
            }
        }

        if (!OperatingSystem.IsWindows())
        {
            const UnixFileMode allowed = UnixFileMode.UserExecute | UnixFileMode.GroupRead |
                UnixFileMode.GroupExecute | UnixFileMode.OtherRead | UnixFileMode.OtherExecute;

            File.SetUnixFileMode(path, UnixFileMode.UserRead | UnixFileMode.UserWrite | (entry.Mode & allowed));
        }
    }

    private static string RelativePath(string directory, string path) =>
        Path.GetRelativePath(directory, path).Replace(Path.DirectorySeparatorChar, '/');

    private static Dictionary<string, string> IndexSource(string directory) => Directory.Exists(directory)
        ? Directory.EnumerateFiles(directory, "*", SearchOption.AllDirectories).ToDictionary(
            path => RelativePath(directory, path),
            path => Digest(path, SHA256.HashData), StringComparer.Ordinal)
        : new Dictionary<string, string>(StringComparer.Ordinal);

    private static HashSet<string> CommonPaths(Dictionary<string, Dictionary<string, string>> indexes) =>
        indexes[ReferenceRid].Where(file => indexes.Values.All(index =>
            index.TryGetValue(file.Key, out var checksum) && checksum == file.Value))
            .Select(file => file.Key).ToHashSet(StringComparer.Ordinal);

    private static void CopyFile(string source, string destination)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(destination)!);
        File.Copy(source, destination);

        if (!OperatingSystem.IsWindows())
        {
            File.SetUnixFileMode(destination, File.GetUnixFileMode(source));
        }
    }

    private static void CopyFiles(string source, string destination, IEnumerable<string> paths)
    {
        Directory.CreateDirectory(destination);

        foreach (var path in paths.Order(StringComparer.Ordinal))
        {
            CopyFile(Path.Combine(source, path), Path.Combine(destination, path));
        }
    }

    private static void CopyConfiguration(string input, string output, string rid, IEnumerable<string> paths)
    {
        var configuration = Path.Combine(output, "build-configurations", rid);
        var runtime = Path.Combine(input, "Native/FFmpeg");

        CopyFiles(runtime, Path.Combine(configuration, "Native/FFmpeg"), IndexSource(runtime).Keys);
        CopyFiles(Path.Combine(input, "source"), Path.Combine(configuration, "source"), paths);
    }

    private static void VerifyReconstruction(string output, Dictionary<string, Dictionary<string, string>> indexes)
    {
        var common = IndexSource(Path.Combine(output, "source"));

        foreach (var (rid, original) in indexes)
        {
            var overlay = IndexSource(Path.Combine(output, "build-configurations", rid, "source"));
            var reconstructed = new Dictionary<string, string>(common, StringComparer.Ordinal);

            foreach (var (path, checksum) in overlay)
            {
                if (!reconstructed.TryAdd(path, checksum))
                {
                    throw new InvalidDataException($"Overlapping source overlay for {rid}: {path}");
                }
            }

            if (reconstructed.Count != original.Count || !original.All(file =>
                    reconstructed.TryGetValue(file.Key, out var checksum) && checksum == file.Value))
            {
                throw new InvalidDataException($"Corresponding-source reconstruction failed for {rid}");
            }
        }
    }

    private static void CollectSources(Dictionary<string, string> inputs, string output)
    {
        var indexes = inputs.ToDictionary(input => input.Key, input => IndexSource(Path.Combine(input.Value, "source")),
            StringComparer.Ordinal);
        var common = CommonPaths(indexes);

        CopyFiles(Path.Combine(inputs[ReferenceRid], "source"), Path.Combine(output, "source"), common);

        foreach (var (rid, directory) in inputs)
        {
            CopyConfiguration(directory, output, rid, indexes[rid].Keys.Except(common, StringComparer.Ordinal));
        }

        VerifyReconstruction(output, indexes);
    }

    private static Dictionary<string, string> PrepareInputs(
        string inputDirectory,
        string work,
        string version,
        JsonNode pins)
    {
        var inputs = new Dictionary<string, string>(StringComparer.Ordinal);

        foreach (var rid in Rids)
        {
            var archive = Path.Combine(inputDirectory, $"ffmpeg-source-input-{version}-{rid}.tar.gz");

            RequireFile(archive);

            var directory = Path.Combine(work, rid);

            ExtractInput(archive, directory);
            VerifyInput(directory, rid, pins);
            inputs.Add(rid, directory);
        }

        return inputs;
    }

    private static void WriteReadme(string output) => File.WriteAllText(Path.Combine(output, "README.md"), """
        # OpenWave P2P Radio FFmpeg corresponding source

        This archive accompanies native release packages for the desktop application and headless Caster. The archive contains the exact pinned FFmpeg and LAME source archives, vcpkg build recipes, OpenWave P2P Radio build scripts, license notices, and architecture-specific build records.

        To reconstruct a RID's source payload, copy the contents of `source/` into a fresh directory, then copy `build-configurations/<RID>/source/` into that same directory (including hidden files). The two trees contain disjoint file paths. Files that differ between platforms are retained in each matching RID overlay. Follow the reconstructed `docs/technical/FFMPEG-BUILD.md` for the pinned native build procedure.

        `build-configurations/<RID>/Native/FFmpeg/` holds the original build record and license notices. The two macOS records describe the thin executables used to produce the universal helper before merging and signing.
        """ + "\n");

    private static void WriteInputEntries(string stage, Stream stream)
    {
        // Use the same PAX implementation for reading and writing on every RID.
        // In particular, avoid platform-specific bsdtar extended attributes on macOS.
        using var writer = new TarWriter(stream, TarEntryFormat.Pax, leaveOpen: true);
        var source = Path.Combine(stage, "source");

        foreach (var file in Directory.EnumerateFiles(source, "*", SearchOption.AllDirectories).Order(StringComparer.Ordinal))
        {
            writer.WriteEntry(file, $"source/{RelativePath(source, file)}");
        }

        foreach (var name in RequiredRuntimeFiles)
        {
            var relative = $"Native/FFmpeg/{name}";
            var file = Path.Combine(stage, relative);

            RequireFile(file);
            writer.WriteEntry(file, relative);
        }
    }

    private static void PackInput(string stage, string archive) =>
        WriteArchive(archive, stream => WriteInputEntries(stage, stream));

    private static void WriteArchive(string archive, Action<Stream> write)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(archive))!);

        var pending = $"{archive}.{Guid.NewGuid():N}.partial";

        try
        {
            using (var file = new FileStream(pending, FileMode.CreateNew, FileAccess.Write))
            {
                using (var gzip = new GZipStream(file, CompressionLevel.Optimal))
                {
                    write(gzip);
                }
            }

            File.Move(pending, archive, overwrite: true);
        }
        finally
        {
            File.Delete(pending);
        }
    }

    private static void Combine(string inputDirectory, string archive, string version, JsonNode pins)
    {
        var work = Directory.CreateTempSubdirectory("openwave-ffmpeg-source-").FullName;

        try
        {
            var inputs = PrepareInputs(inputDirectory, work, version, pins);
            var output = Path.Combine(work, "combined");

            CollectSources(inputs, output);
            WriteReadme(output);
            WriteArchive(archive, stream => TarFile.CreateFromDirectory(output, stream, includeBaseDirectory: false));
        }
        finally
        {
            Directory.Delete(work, recursive: true);
        }
    }
}
