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

using OpenWave.Persistence.Infrastructure;
using OpenWave.Recording;

namespace OpenWave.Desktop.Services;

/// <summary>
/// Owns the published recorder. PCM callbacks read it without accessing UI state.
/// </summary>
internal sealed class SessionRecordingService
{
    private AudioRecorder? _current;

    public AudioRecorder? Current => Volatile.Read(ref _current);
    public void Publish(AudioRecorder recording) => Volatile.Write(ref _current, recording);
    public AudioRecorder? Detach() => Interlocked.Exchange(ref _current, null);

    internal static (AudioRecorder Recorder, string Description) Start(string name, Guid id, RecordingSource source,
        bool recast, int formatIndex, int qualityIndex)
    {
        var format = AudioRecordingFormats.GetRecordingFormat(formatIndex);
        var file = Path.Combine(ApplicationPaths.DesktopRecordingsDirectory,
            $"{DateTime.UtcNow:yyyyMMdd-HHmmss-fff}-{source}{format.Extension}");
        var quality = AudioRecordingFormats.GetRecordingQuality(format, qualityIndex);
        var recorder = AudioRecorder.Start(file, new RecordingInfo(id, name,
            DateTimeOffset.UtcNow, source, recast), qualityIndex);

        return (recorder, $"Saving {format.DisplayName} ({quality.DisplayName}) to {file}");
    }
}
