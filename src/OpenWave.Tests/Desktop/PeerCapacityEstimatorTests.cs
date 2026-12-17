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
using OpenWave.Network.Nodes;
using Xunit;

namespace OpenWave.Tests.Desktop;

public sealed class PeerCapacityEstimatorTests
{
    [Fact]
    public void EstimatesBandwidthAndAppliesOnlyOnRequest()
    {
        var caster = new CasterViewModel();
        var estimator = caster.CapacityEstimator;

        Assert.Equal((decimal?)100m, estimator.UploadMbps);
        Assert.True(estimator.Estimate.HasInput);
        Assert.True(estimator.Estimate.CanApply);
        Assert.Equal((decimal?)RadioNodeLimits.DefaultDesktopPeers, caster.MaxPeers);
        Assert.Equal(25m, estimator.Estimate.AllocatedMbps);
        Assert.Equal(195, estimator.Estimate.BandwidthPeers);
        Assert.Equal(128, estimator.Estimate.RecommendedPeers);
        Assert.Equal("195 peers", estimator.Estimate.BandwidthText);
        Assert.Equal("128 peers", estimator.Estimate.RecommendedText);
        Assert.Equal(12.8512m, estimator.Estimate.EstimatedUploadMbps);
        Assert.Equal(16.512m, estimator.Estimate.AggregateMediaBudgetMbps);
        Assert.Equal($"{16.512m:0.000} Mbps", estimator.Estimate.AggregateMediaBudgetText);
        Assert.Equal($"{12.8512m:0.000} Mbps", estimator.Estimate.EstimatedUploadText);
        Assert.Equal((decimal?)RadioNodeLimits.DefaultDesktopPeers, caster.MaxPeers);
        estimator.ApplyCommand.Execute(null);
        Assert.Equal((decimal?)128, caster.MaxPeers);
        Assert.Equal((decimal?)RadioNodeLimits.DefaultPeerKiBPerSecond, caster.PeerKiBPerSecond);
    }

    [Fact]
    public void AllocationAndCeilingRecalculateIndependently()
    {
        var relay = new RelayViewModel();
        var estimator = relay.CapacityEstimator;

        estimator.UploadMbps = 10m;
        estimator.AllocationPercent = 50;
        Assert.Equal(39, estimator.Estimate.BandwidthPeers);
        estimator.PeerCeiling = 16m;
        Assert.Equal(16, estimator.Estimate.RecommendedPeers);
        Assert.Equal(2.048m, estimator.Estimate.AggregateMediaBudgetMbps);
        estimator.ApplyCommand.Execute(null);
        Assert.Equal((decimal?)16, relay.MaxPeers);
        Assert.False(estimator.AllowReverseUplink);
    }

    [Fact]
    public void OptionalReverseUplinkConsumesOneStreamOfCapacity()
    {
        var estimator = new CasterViewModel().CapacityEstimator;

        estimator.UploadMbps = 1.024m;
        Assert.Equal(2, estimator.Estimate.RecommendedPeers);
        Assert.Equal(0.384m, estimator.Estimate.AggregateMediaBudgetMbps);
        estimator.ReserveReverseUplink = true;
        Assert.Equal(1, estimator.Estimate.BandwidthPeers);
        Assert.Equal(1, estimator.Estimate.RecommendedPeers);
        Assert.Equal("1 peer", estimator.Estimate.BandwidthText);
        Assert.Equal("1 peer", estimator.Estimate.RecommendedText);
        Assert.Equal(0.2008m, estimator.Estimate.EstimatedUploadMbps);
        Assert.Equal(0.256m, estimator.Estimate.AggregateMediaBudgetMbps);
    }

    [Fact]
    public void MaximumRelayBudgetHasNoReverseUplinkAllowance()
    {
        var estimator = new RelayViewModel().CapacityEstimator;

        Assert.Equal((decimal?)100m, estimator.UploadMbps);
        Assert.True(estimator.Estimate.HasInput);
        estimator.ReserveReverseUplink = true;
        Assert.False(estimator.ReserveReverseUplink);
        Assert.Equal(128, estimator.Estimate.RecommendedPeers);
        Assert.Equal(16.384m, estimator.Estimate.AggregateMediaBudgetMbps);
        Assert.Equal(12.8512m, estimator.Estimate.EstimatedUploadMbps);
    }

    [Fact]
    public void CasterWithoutApplicableRecommendationHasNoDisplayedBudget()
    {
        var estimator = new CasterViewModel().CapacityEstimator;

        estimator.UploadMbps = 0.1m;
        Assert.True(estimator.Estimate.HasInput);
        Assert.False(estimator.Estimate.CanApply);
        Assert.Equal(0m, estimator.Estimate.AggregateMediaBudgetMbps);
        Assert.Equal("0 peers", estimator.Estimate.BandwidthText);
        Assert.Equal("0 peers", estimator.Estimate.RecommendedText);
        Assert.Equal("—", estimator.Estimate.AggregateMediaBudgetText);
    }

    [Fact]
    public void ClearingUploadSpeedInvalidatesEstimateUntilReentered()
    {
        var relay = new RelayViewModel();
        var estimator = relay.CapacityEstimator;

        estimator.UploadMbps = null;
        Assert.False(estimator.Estimate.HasInput);
        Assert.False(estimator.Estimate.CanApply);
        Assert.Equal("—", estimator.Estimate.BandwidthText);
        Assert.Equal("—", estimator.Estimate.RecommendedText);
        Assert.Equal("—", estimator.Estimate.AggregateMediaBudgetText);
        estimator.ApplyCommand.Execute(null);
        Assert.Equal((decimal?)RadioNodeLimits.DefaultDesktopPeers, relay.MaxPeers);
        estimator.UploadMbps = 100m;
        Assert.True(estimator.Estimate.CanApply);
        Assert.Equal(16.384m, estimator.Estimate.AggregateMediaBudgetMbps);
    }

    [Fact]
    public void InvalidOrInsufficientInputDoesNotChangePeerLimit()
    {
        var relay = new RelayViewModel();
        var estimator = relay.CapacityEstimator;

        estimator.UploadMbps = 0.1m;
        Assert.True(estimator.Estimate.HasInput);
        Assert.False(estimator.Estimate.CanApply);
        Assert.Equal("—", estimator.Estimate.AggregateMediaBudgetText);
        estimator.ApplyCommand.Execute(null);
        estimator.UploadMbps = 100m;
        estimator.PeerCeiling = 128.5m;
        Assert.False(estimator.Estimate.HasInput);
        Assert.Equal("—", estimator.Estimate.AggregateMediaBudgetText);
        estimator.ApplyCommand.Execute(null);
        estimator.PeerCeiling = 128m;
        estimator.AllocationPercent = double.NaN;
        Assert.False(estimator.Estimate.HasInput);
        estimator.ApplyCommand.Execute(null);
        Assert.Equal((decimal?)RadioNodeLimits.DefaultDesktopPeers, relay.MaxPeers);
    }

    [Fact]
    public void ActiveSessionOptionsCannotBeChangedByEstimatorCommand()
    {
        var caster = new CasterViewModel { BroadcastOptionsEditable = false };
        var relay = new RelayViewModel { OptionsEditable = false };

        caster.CapacityEstimator.UploadMbps = 100m;
        relay.CapacityEstimator.UploadMbps = 100m;
        caster.CapacityEstimator.ApplyCommand.Execute(null);
        relay.CapacityEstimator.ApplyCommand.Execute(null);
        Assert.Equal((decimal?)RadioNodeLimits.DefaultDesktopPeers, caster.MaxPeers);
        Assert.Equal((decimal?)RadioNodeLimits.DefaultDesktopPeers, relay.MaxPeers);
    }
}
