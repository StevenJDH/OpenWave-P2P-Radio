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


// Ignore Spelling: Backoff

namespace OpenWave.Network.Nodes;

/// <summary>
/// Shared node defaults, supported configuration ranges and resource safety limits.
/// </summary>
public static class RadioNodeLimits
{
    public const int MinimumConfiguredPeers = 1;
    public const int MaximumDownstreamPeers = 128;
    public const int DefaultDesktopPeers = 3;
    public const int DefaultRelayPeers = 5;

    public const int BytesPerKiB = 1024;
    public const int MinimumPeerKiBPerSecond = 16;
    public const int DefaultPeerKiBPerSecond = 64;
    public const int MaximumPeerKiBPerSecond = 1024;
    public const int MinimumPeerBytesPerSecond = MinimumPeerKiBPerSecond * BytesPerKiB;
    public const int DefaultPeerBytesPerSecond = DefaultPeerKiBPerSecond * BytesPerKiB;
    public const int MaximumPeerBytesPerSecond = MaximumPeerKiBPerSecond * BytesPerKiB;

    public const int AutomaticPort = 0;
    public const int MinimumPort = 1;
    public const int MaximumPort = 65535;
    public const int DefaultCasterPort = 43120;
    public const int DefaultRelayPort = 43122;
    public const int DefaultStunPort = 3478;

    public const int OutboundQueueCapacity = 8;
    public static readonly TimeSpan OutboundMaxFrameAge = TimeSpan.FromMilliseconds(250);
    internal const int OutboundBurstSeconds = 2;
    // 128 kbit/s planning allowance includes IPv4/UDP framing.
    public const int PlanningBytesPerStream = 16_000;

    /// <summary>
    /// Shared sustained media budget, including the Caster's reverse-uplink allowance.
    /// </summary>
    public static int GetAggregateMediaBytesPerSecond(int maxDownstreamPeers, bool isCaster)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(maxDownstreamPeers);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(maxDownstreamPeers, MaximumDownstreamPeers);

        return (maxDownstreamPeers + (isCaster ? 1 : 0)) * PlanningBytesPerStream;
    }

    internal const int Ipv4UdpHeaderBytes = 28;
    internal const int AdmissionRecoverySamples = 5;
    internal static readonly TimeSpan ReferralFreshness = TimeSpan.FromMinutes(2);

    public const int JoinRequestsPerMinute = 30;
    public const int JoinTrackingThreshold = 2048;
    internal static readonly TimeSpan JoinRateWindow = TimeSpan.FromMinutes(1);
    public const int AudioVerificationsPerSecond = 120;
    public const int AudioVerificationCapacity = 240;
    public const int DescriptorVerificationsPerSecond = 2;
    public const int DescriptorVerificationCapacity = 4;
    public const int MetadataVerificationsPerSecond = 4;
    public const int MetadataVerificationCapacity = 8;
    public const int MaximumReverseChallenges = 64;
    internal const int ReverseChallengeLifetimeSeconds = 6;
    internal static readonly TimeSpan ReverseSessionTimeout = TimeSpan.FromSeconds(10);

    public const int MaximumUpstreamCandidates = 64;
    public static readonly TimeSpan LearnedCandidateLifetime = TimeSpan.FromMinutes(5);
    internal static readonly TimeSpan FailedCandidateCooldown = TimeSpan.FromSeconds(5);
    internal static readonly TimeSpan LostParentCooldown = TimeSpan.FromSeconds(15);
    internal static readonly TimeSpan JoinTimeout = TimeSpan.FromSeconds(2);
    public static readonly TimeSpan VerifiedAudioLifetime = TimeSpan.FromSeconds(9);
    internal static readonly TimeSpan ChildLifetime = TimeSpan.FromSeconds(16);
    internal static readonly TimeSpan MaintenanceInterval = TimeSpan.FromSeconds(2);
    internal const int MaximumUpstreamDnsSources = MaximumUpstreamCandidates;
    internal const int UpstreamDnsBatchSize = 8;
    internal static readonly TimeSpan UpstreamDnsRefreshInterval = TimeSpan.FromSeconds(10);
    internal static readonly TimeSpan UpstreamDnsResolutionTimeout = TimeSpan.FromSeconds(3);
    internal static readonly TimeSpan RetryFastRecovery = TimeSpan.FromSeconds(30);
    internal static readonly TimeSpan RetryFastInterval = TimeSpan.FromSeconds(2);
    internal static readonly TimeSpan RetryMaximumInterval = TimeSpan.FromSeconds(30);
    internal const int RetrySlowInitialSeconds = 4;
    internal const double RetryJitterFraction = 0.1;

    public static readonly TimeSpan RegistrationInterval = TimeSpan.FromSeconds(12);
    public static readonly TimeSpan HealthyCandidateInterval = TimeSpan.FromSeconds(60);
    public static readonly TimeSpan SearchingCandidateInterval = TimeSpan.FromSeconds(12);
    public static readonly TimeSpan CandidateMaximumBackoff = TimeSpan.FromMinutes(2);
    internal static readonly TimeSpan CandidatePollInterval = TimeSpan.FromSeconds(1);
    public static readonly TimeSpan CandidateQueryTimeout = TimeSpan.FromSeconds(10);
}
