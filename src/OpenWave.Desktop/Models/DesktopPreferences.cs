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

using OpenWave.Network.Nodes;

namespace OpenWave.Desktop.Models;

/// <summary>
/// Per-user, non-secret UI preferences. Window position is intentionally not persisted:
/// an old monitor coordinate must not leave OpenWave outside the visible desktop.
/// </summary>
public sealed class DesktopPreferences
{
    // Null follows the operating system's default recording device.
    public string? AudioInputDeviceId { get; set; }
    public bool MicrophoneNoiseGateEnabled { get; set; }
    public int MicrophoneNoiseGateThresholdDb { get; set; } = -40;
    public bool MicrophoneNoiseSuppressionEnabled { get; set; }
    public int MicrophoneNoiseSuppressionStrengthPercent { get; set; } = 80;
    public string StartupWindowMode { get; set; } = "Maximized";
    public string StationName { get; set; } = "My OpenWave Station";
    public string DirectoryUrl { get; set; } = string.Empty;
    public bool RegisterInDirectory { get; set; }
    public string RegistrationDirectoryUrl { get; set; } = string.Empty;
    // Existing Caster registration consent must not silently publish a listener.
    public bool RegisterTunerRelays { get; set; }
    public int CasterMaxPeers { get; set; } = RadioNodeLimits.DefaultDesktopPeers;
    public int CasterPeerKiBPerSecond { get; set; } = RadioNodeLimits.DefaultPeerKiBPerSecond;
    public int TunerRelayMaxPeers { get; set; } = RadioNodeLimits.DefaultDesktopPeers;
    public int TunerRelayPeerKiBPerSecond { get; set; } = RadioNodeLimits.DefaultPeerKiBPerSecond;
    // Null follows the current network's automatically detected LAN address.
    public string? TunerRelayAdvertisedHost { get; set; }
    // Null follows the current network's automatically detected LAN address.
    public string? AdvertisedHostOverride { get; set; }
    // Caster RECAST options: source 0 = file, 1 = folder, 2 = M3U/M3U8.
    public int RecastSourceIndex { get; set; }
    public string RecastSourcePath { get; set; } = string.Empty;
    public bool ShuffleRecast { get; set; }
    public bool RepeatRecast { get; set; }
    public bool MonitorRecastLocally { get; set; }
    public bool CasterRecordEnabled { get; set; }
    // Tuner offline-player options use the same source indexes.
    public int LocalPlaybackSourceIndex { get; set; }
    public string LocalPlaybackSourcePath { get; set; } = string.Empty;
    public bool ShuffleLocalPlayback { get; set; }
    public bool RepeatLocalPlayback { get; set; }
    public bool TunerRecordEnabled { get; set; }
    // Preserve the existing LAN-scan and Discover page-size defaults.
    public bool FavoritesIncludeLanScan { get; set; } = true;
    public int DiscoverPageSizeIndex { get; set; } = 1;
    // 0 = MP3, 1 = M4A/AAC, 2 = WAV/PCM, 3 = FLAC. Old settings default to MP3.
    public int CasterRecordingFormatIndex { get; set; }
    public int TunerRecordingFormatIndex { get; set; }
    // Keys are file extensions so new formats do not shift existing quality settings.
    public Dictionary<string, int> CasterRecordingQualities { get; set; } = new(StringComparer.OrdinalIgnoreCase);
    public Dictionary<string, int> TunerRecordingQualities { get; set; } = new(StringComparer.OrdinalIgnoreCase);
    // 0 = Spectrum, 1 = Neon waveform, 2 = Amber pulse, 3 = Dancing sheep.
    public int AudioVisualizationStyle { get; set; }
}
