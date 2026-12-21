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

using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using OpenWave.Network.Nodes;
using OpenWave.Protocol.Identity;
using OpenWave.Relay.Configuration;
using OpenWave.Relay.Infrastructure.Logging;
using OpenWave.Tests.Discovery;
using OpenWave.Tests.Headless;
using Xunit;
using RelayProgram = OpenWave.Relay.Program;

namespace OpenWave.Tests.Relay;

public sealed class RelaySessionTests
{
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task IdleRelaySharesItsOwnEndpointWithoutPublishingOrCreatingKeys(bool reverse)
    {
        var ct = TestContext.Current.CancellationToken;
        await using var directory = await LoopbackDirectory.StartAsync();
        using var identity = StationIdentity.Create();
        await using var caster = new RadioNode(identity);
        using var messages = new HeadlessServiceLog("Ready.");
        using var factory = LoggerFactory.Create(builder => builder.AddProvider(messages));
        var root = Directory.CreateTempSubdirectory("openwave-relay-");

        try
        {
            caster.Start();

            var options = new RelayStartupOptions
            {
                Invite = identity.CreateInvite("127.0.0.1", caster.Port),
                Host = "127.0.0.1",
                StationName = "Test station",
                MaxChildren = 3,
                PerPeerBytesPerSecond = 65536,
                AcceptUplink = reverse,
                DirectoryUrl = directory.Address.AbsoluteUri,
                IdentityPath = Path.Combine(root.FullName, "relay.txt")
            };

            await messages.RunUntilReadyAsync(token => RelayProgram.RunAsync(options, new RelayLog(factory), token), async () =>
            {
                const string prefix = "Relay invite: ";
                string line = Assert.Single(messages.Messages, text => text.StartsWith(prefix, StringComparison.Ordinal));

                Assert.True(StationInvite.TryParse(line[prefix.Length..], out var advertised));
                Assert.NotNull(advertised);
                Assert.InRange(advertised.Port, 1, 65535);
                Assert.NotEqual(caster.Port, advertised.Port);
                Assert.Equal(options.Invite with { Port = advertised.Port }, advertised);
                Assert.Empty((await directory.Client.ListPageAsync(null, null, 10, ct)).Items);
            });

            Assert.Contains("Shutting down", messages.Messages);
            Assert.Empty(root.EnumerateFiles());
        }
        finally
        {
            root.Delete(recursive: true);
        }
    }

    [Fact]
    public async Task RejectsInsecureNonLocalDirectoryBeforeConnecting()
    {
        using var identity = StationIdentity.Create();
        var options = new RelayStartupOptions
        {
            Invite = identity.CreateInvite("127.0.0.1", 43120),
            DirectoryUrl = "http://directory.example"
        };

        var error = await Assert.ThrowsAsync<ArgumentException>(() =>
            RelayProgram.RunAsync(options, new RelayLog(NullLoggerFactory.Instance), TestContext.Current.CancellationToken));

        Assert.Contains("HTTPS", error.Message);
    }
}
