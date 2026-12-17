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

using OpenWave.Desktop.ViewModels;
using Xunit;

namespace OpenWave.Tests.Desktop;

public sealed class PlaybackSourceSelectionTests
{
    [Theory]
    [InlineData(0, 1)]
    [InlineData(1, 2)]
    [InlineData(2, 0)]
    public void RecastSourceChangeClearsPathAndPreview(int initial, int next)
    {
        var caster = new CasterViewModel
        {
            RecastSourceIndex = initial,
            RecastPath = "source",
            RecastQueueInfoText = "Old preview",
            ShuffleRecast = true,
            RepeatRecast = true
        };
        var revision = caster.RecastSourceRevision;

        caster.RecastSourceIndex = next;
        Assert.Null(caster.RecastPath);
        Assert.Equal("Choose a source, then preview the track list.", caster.RecastQueueInfoText);
        Assert.Equal(revision + 1, caster.RecastSourceRevision);
        Assert.True(caster.ShuffleRecast);
        Assert.True(caster.RepeatRecast);
    }

    [Theory]
    [InlineData(0, 1)]
    [InlineData(1, 2)]
    [InlineData(2, 0)]
    public void OfflineSourceChangeClearsPath(int initial, int next)
    {
        var tuner = new TunerViewModel
        {
            LocalSourceIndex = initial,
            LocalFilePath = "source",
            ShuffleLocal = true,
            RepeatLocal = true
        };
        var revision = tuner.LocalSourceRevision;

        tuner.LocalSourceIndex = next;
        Assert.Null(tuner.LocalFilePath);
        Assert.Equal(revision + 1, tuner.LocalSourceRevision);
        Assert.True(tuner.ShuffleLocal);
        Assert.True(tuner.RepeatLocal);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(2)]
    public void RestoredPathsSurviveAssigningTheSameSource(int source)
    {
        // Preferences restore the source index before the path.
        var caster = new CasterViewModel
        {
            RecastSourceIndex = source,
            RecastPath = "saved recast",
            RecastQueueInfoText = "Existing preview"
        };
        var tuner = new TunerViewModel { LocalSourceIndex = source, LocalFilePath = "saved offline" };
        var casterRevision = caster.RecastSourceRevision;
        var tunerRevision = tuner.LocalSourceRevision;

        caster.RecastSourceIndex = source;
        tuner.LocalSourceIndex = source;
        Assert.Equal("saved recast", caster.RecastPath);
        Assert.Equal("Existing preview", caster.RecastQueueInfoText);
        Assert.Equal("saved offline", tuner.LocalFilePath);
        Assert.Equal(casterRevision, caster.RecastSourceRevision);
        Assert.Equal(tunerRevision, tuner.LocalSourceRevision);
    }
}
