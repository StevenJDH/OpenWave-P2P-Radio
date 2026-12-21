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
using OpenWave.Protocol.Identity;
using Xunit;

namespace OpenWave.Tests.Headless;

public sealed class HeadlessCommandTests
{
    [Theory]
    [InlineData("--help", 0)]
    [InlineData("--unknown", 2)]
    public async Task CasterUsageDistinguishesHelpFromAnInvalidOption(string option, int expectedExitCode)
    {
        var result = await RunAsync("openwave-caster", option);

        Assert.Equal(expectedExitCode, result.ExitCode);
        Assert.Contains("--source <file|folder|m3u>", result.Text);
        Assert.Contains("--stun-advertise", result.Text);
    }

    [Fact]
    public async Task CasterReportsItsVersionWithoutAPlaylist()
    {
        var result = await RunAsync("openwave-caster", "--version");

        Assert.Equal(0, result.ExitCode);
        Assert.StartsWith("OpenWave Caster ", result.Text);
        Assert.DoesNotContain("--source", result.Text);
    }

    [Fact]
    public async Task MissingCasterSourceFailsBeforeCreatingAnIdentity()
    {
        var root = Directory.CreateTempSubdirectory("openwave cli ");

        try
        {
            var result = await RunAsync("openwave-caster", "--source", Path.Combine(root.FullName, "absent.wav"),
                "--host", "127.0.0.1", "--identity-path", Path.Combine(root.FullName, "key.txt"));

            Assert.Equal(1, result.ExitCode);
            Assert.Empty(root.EnumerateFileSystemInfos());
        }
        finally
        {
            root.Delete(true);
        }
    }

    [Fact]
    public async Task InvalidRelayInvitationPrintsOneUsageLine()
    {
        var result = await RunAsync("openwave-relay", "--invite", "invalid");
        string usage = Assert.Single(result.Text.Split(Environment.NewLine, StringSplitOptions.RemoveEmptyEntries),
            line => line.Contains("--invite", StringComparison.Ordinal));

        Assert.Equal(2, result.ExitCode);
        Assert.Contains("--accept-uplink", usage);
    }

    [Theory]
    [InlineData("--port", "65536")]
    [InlineData("--directory", "http://example.org")]
    public async Task InvalidRelayConfigurationExitsBeforeJoining(string option, string value)
    {
        using var station = StationIdentity.Create();
        string invite = station.CreateInvite("127.0.0.1", 43120).ToUri().ToString();
        var result = await RunAsync("openwave-relay", "--invite", invite, "--host", "127.0.0.1", option, value);

        Assert.Equal(1, result.ExitCode);
        Assert.DoesNotContain("Ready.", result.Text);
    }

    private static async Task<(int ExitCode, string Text)> RunAsync(string application, params string[] arguments)
    {
        // Use the test output's dependency graph, which supplies the shared ASP.NET Core framework.
        string tests = Path.Combine(AppContext.BaseDirectory, typeof(HeadlessCommandTests).Assembly.GetName().Name!);
        var command = new ProcessStartInfo(Environment.GetEnvironmentVariable("DOTNET_HOST_PATH") ?? "dotnet")
        {
            UseShellExecute = false,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            ArgumentList =
            {
                "exec", "--runtimeconfig", $"{tests}.runtimeconfig.json",
                "--depsfile", $"{tests}.deps.json",
                Path.Combine(AppContext.BaseDirectory, $"{application}.dll")
            }
        };

        foreach (var argument in arguments)
        {
            command.ArgumentList.Add(argument);
        }

        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);

        timeout.CancelAfter(TimeSpan.FromSeconds(20));
        using var process = Process.Start(command) ?? throw new InvalidOperationException("Could not start the command.");
        var output = process.StandardOutput.ReadToEndAsync(timeout.Token);
        var error = process.StandardError.ReadToEndAsync(timeout.Token);

        try
        {
            await process.WaitForExitAsync(timeout.Token);

            return (process.ExitCode, await output + await error);
        }
        finally
        {
            if (!process.HasExited)
            {
                process.Kill(entireProcessTree: true);
            }
        }
    }
}
