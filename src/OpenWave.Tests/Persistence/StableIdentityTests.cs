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

using OpenWave.Persistence;
using OpenWave.Protocol.Identity;
using OpenWave.Protocol.Wire;
using Xunit;

namespace OpenWave.Tests.Persistence;

public sealed class StableIdentityTests
{
    [Fact]
    public void LoadingPersistedIdentityKeepsStationIdAndPublicKey()
    {
        string root = CreateTestDirectory();

        try
        {
            var store = new StationIdentityStore(Path.Combine(root, "identity.txt"));
            Guid originalId;
            string originalKey;

            using (var created = store.LoadOrCreate())
            {
                originalId = created.StationId;
                originalKey = created.PublicKey;
            }

            using var restored = store.LoadOrCreate();

            Assert.Equal(originalId, restored.StationId);
            Assert.Equal(originalKey, restored.PublicKey);

            string invite = restored.CreateInvite("192.168.1.8", 43120).ToUri().ToString();

            Assert.True(StationInvite.TryParse(invite, out var parsed));
            Assert.Equal(originalId, parsed!.StationId);
            Assert.Equal(originalKey, parsed.PublicKey);
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public void RegeneratingIdentityChangesStationAndVerificationKey()
    {
        string root = CreateTestDirectory();

        try
        {
            var store = new StationIdentityStore(Path.Combine(root, "identity.txt"));
            using var original = store.LoadOrCreate();
            using var regenerated = store.Regenerate();

            Assert.NotEqual(original.StationId, regenerated.StationId);
            Assert.NotEqual(original.PublicKey, regenerated.PublicKey);

            using var loaded = store.LoadOrCreate();

            Assert.Equal(regenerated.StationId, loaded.StationId);
            Assert.Equal(regenerated.PublicKey, loaded.PublicKey);
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public void NewUpstreamConnectionStartsFreshReplayWindow()
    {
        var replay = new SequenceWindow();

        Assert.True(replay.Accept(10_000));
        Assert.False(replay.Accept(0));
        replay.Reset();
        Assert.True(replay.Accept(0));
        Assert.False(replay.Accept(0));
    }

    private static string CreateTestDirectory()
    {
        string root = Path.Combine(Path.GetTempPath(), $"openwave-identity-{Guid.NewGuid():N}");

        Directory.CreateDirectory(root);

        return root;
    }
}
