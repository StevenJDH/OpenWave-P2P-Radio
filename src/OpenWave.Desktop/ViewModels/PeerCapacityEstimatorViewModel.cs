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

using System.Windows.Input;
using OpenWave.Network.Nodes;

namespace OpenWave.Desktop.ViewModels;

/// <summary>
/// Optional pre-session bandwidth planning that never probes or changes a running node.
/// </summary>
public sealed class PeerCapacityEstimatorViewModel : ViewModelBase
{
    public const decimal DefaultUploadMbps = 100m;
    public const decimal MaximumUploadMbps = 1_000_000m;
    // 48 kbit/s Opus, 50 signed 103-byte headers/s and 50 IPv4/UDP 28-byte headers/s.
    public const decimal NominalKilobitsPerPeer = 100.4m;
    public const decimal PlanningKilobitsPerPeer = RadioNodeLimits.PlanningBytesPerStream * 8 / 1000m;

    private readonly Action<int> _apply;
    private decimal? _uploadMbps = DefaultUploadMbps;
    private double _allocationPercent = 25;
    private decimal? _peerCeiling = RadioNodeLimits.MaximumDownstreamPeers;
    private bool _reserveReverseUplink;
    private PeerCapacityEstimate _estimate = new(false, 25, 0, 0, 0, 0, 0);

    public PeerCapacityEstimatorViewModel(Action<int> apply, bool allowReverseUplink = false)
    {
        _apply = apply ?? throw new ArgumentNullException(nameof(apply));
        AllowReverseUplink = allowReverseUplink;
        ApplyCommand = new RelayCommand(Apply);
        Recalculate();
    }

    public bool AllowReverseUplink { get; }
    public static decimal UploadMaximum => MaximumUploadMbps;
    public static decimal MinimumPeers => RadioNodeLimits.MinimumConfiguredPeers;
    public static decimal MaximumPeers => RadioNodeLimits.MaximumDownstreamPeers;

    public decimal? UploadMbps
    {
        get => _uploadMbps;
        set
        {
            if (SetProperty(ref _uploadMbps, value))
            {
                Recalculate();
            }
        }
    }

    public double AllocationPercent
    {
        get => _allocationPercent;
        set
        {
            if (SetProperty(ref _allocationPercent, value))
            {
                Recalculate();
            }
        }
    }

    public decimal? PeerCeiling
    {
        get => _peerCeiling;
        set
        {
            if (SetProperty(ref _peerCeiling, value))
            {
                Recalculate();
            }
        }
    }

    public bool ReserveReverseUplink
    {
        get => _reserveReverseUplink;
        set
        {
            if (SetProperty(ref _reserveReverseUplink, value && AllowReverseUplink))
            {
                Recalculate();
            }
        }
    }

    public PeerCapacityEstimate Estimate
    {
        get => _estimate;
        private set => SetProperty(ref _estimate, value);
    }

    public ICommand ApplyCommand { get; }

    private void Recalculate()
    {
        if (!InputsValid())
        {
            Estimate = new(false, AllocationPercent, 0, 0, 0, 0, 0);

            return;
        }

        var allocated = UploadMbps!.Value * (decimal)AllocationPercent / 100m;
        var reserved = ReserveReverseUplink ? 1 : 0;
        var bandwidthPeers = Math.Max(0, (int)decimal.Floor(allocated * 1000m / PlanningKilobitsPerPeer) - reserved);
        var recommended = Math.Min(bandwidthPeers, (int)PeerCeiling!.Value);
        var estimatedUpload = (recommended + reserved) * NominalKilobitsPerPeer / 1000m;
        // The runtime reserves the Caster allowance even when planning does not reserve an uplink.
        var aggregateMediaBudget = recommended >= RadioNodeLimits.MinimumConfiguredPeers
            ? RadioNodeLimits.GetAggregateMediaBytesPerSecond(recommended, AllowReverseUplink) * 8 / 1_000_000m
            : 0m;

        Estimate = new(true, AllocationPercent, allocated, bandwidthPeers, recommended, estimatedUpload, aggregateMediaBudget);
    }

    private bool InputsValid()
        => UploadMbps is > 0 and <= MaximumUploadMbps && AllocationPercent is >= 5 and <= 90 &&
            PeerCeiling is >= RadioNodeLimits.MinimumConfiguredPeers and <= RadioNodeLimits.MaximumDownstreamPeers &&
            decimal.Truncate(PeerCeiling.GetValueOrDefault()) == PeerCeiling.GetValueOrDefault();

    private void Apply()
    {
        if (Estimate.CanApply)
        {
            _apply(Estimate.RecommendedPeers);
        }
    }
}

/// <summary>
/// One consistent result snapshot, including the zero-capacity and missing-input cases.
/// </summary>
public sealed record PeerCapacityEstimate(bool HasInput, double AllocationPercent, decimal AllocatedMbps,
    int BandwidthPeers, int RecommendedPeers, decimal EstimatedUploadMbps, decimal AggregateMediaBudgetMbps)
{
    public bool CanApply => HasInput && RecommendedPeers >= RadioNodeLimits.MinimumConfiguredPeers;
    public string AllocationText => $"{AllocationPercent:0}%";
    public string AllocatedText => HasInput ? $"{AllocatedMbps:0.###} Mbps" : "—";
    public string BandwidthText => HasInput ? FormatPeerCount(BandwidthPeers) : "—";
    public string RecommendedText => HasInput ? FormatPeerCount(RecommendedPeers) : "—";
    public string EstimatedUploadText => HasInput ? $"{EstimatedUploadMbps:0.000} Mbps" : "—";
    public string AggregateMediaBudgetText => CanApply ? $"{AggregateMediaBudgetMbps:0.000} Mbps" : "—";

    public string StatusText => this switch
    {
        { HasInput: false } => "Enter a valid measured upload speed and proposed application safety limit.",
        { CanApply: true } => "Apply the recommendation to the next session's maximum downstream peers.",
        _ => "No direct peers fit within this allocation. No setting will be applied."
    };

    private static string FormatPeerCount(int peers) => $"{peers:N0} {(peers == 1 ? "peer" : "peers")}";
}
