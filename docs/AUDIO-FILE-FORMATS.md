# Local Audio and Recording

The desktop Caster's RECAST mode, the headless Caster, and the Tuner's local audio player accept MP3, M4A (AAC or FFmpeg-decodable ALAC), PCM WAV, and FLAC. Sources can be single files, top-level folders, or local M3U/M3U8 playlists containing mixed formats. RECAST decodes to 48 kHz mono PCM and broadcasts signed Opus frames rather than the original file codecs.

## Playlists

Choose the source type, browse to a path, and optionally enable Shuffle or Repeat. The desktop application's `Preview track list` button displays the count and the first three entries. A UTF-8 M3U8 file may contain absolute paths or paths relative to the playlist:

```text
#EXTM3U
#EXTINF:214,Opening track
music/intro.mp3
#EXTINF:180,Second track
music/second.m4a
music/finale.flac
```

`#EXTINF` labels the next file occurrence. Blank lines and other comments are ignored. Folder sources are ordered by name, exclude hidden dot-prefixed files, and update during playback. Single files and M3U playlists retain their original paths until restarted. Shuffle randomizes unplayed entries at track boundaries, and Repeat determines whether another pass begins. Desktop controls can be changed while playing, whereas headless options are selected at startup. Completing a normal pass with Repeat off ends RECAST. The Tuner's offline playback finishes and can then be stopped.

### Folder updates and standby

Existing empty folders are valid Caster sources. If no playable files remain, the Caster maintains the station in standby with signed silence and resumes when playable audio becomes available, even with Repeat disabled. The Tuner's local audio player requires playable entries initially and waits for recovery if a repeating folder later becomes empty. Files added or removed during playback update the remaining queue without interrupting the current track. Missing, inaccessible, or corrupt entries are skipped during RECAST, and failed files become eligible again when changed. Offline playlists validate referenced paths before startup.

Filesystem notifications detect changes on local volumes. Network mounts, containers, uncertain volumes, and failed watchers use polling. Copy new files into an active folder with an unsupported temporary extension such as `song.mp3.uploading`, then rename after the copy completes to avoid exposing incomplete files. [Network Limits](NETWORK-LIMITS.md#local-playlist-monitoring-and-playback) lists the queue and timing bounds.

### Now playing and monitoring

The embedded title takes precedence over the M3U description and filename without its extension. The artist field uses the embedded artist, album artist, M3U artist, or parsed filename in that order. The album field uses embedded metadata and is hidden when it duplicates the displayed title or artist. A single `Artist - Title` separator can identify fallback fields. Unreadable tags do not stop playback. Titles are supplied by the Caster, and signed metadata identifies the source but does not independently verify the song. Local paths are not transmitted to peers or Discovery.

Desktop RECAST can be monitored locally without affecting the broadcast. The monitor may be switched on or off during playback, and an unavailable output device leaves the broadcast running. Separate file decoding can introduce short track-transition gaps. Gapless crossfading is not supported.

## Recording formats

The Caster records LIVE microphone audio only. The Tuner records received LIVE or RECAST audio, not offline playback. Recording can start or stop during a stream without interrupting it. Format and quality selections are independent for the Caster and Tuner and remain editable when no recording is active.

| Format | Encoder | Available quality settings | Default |
|---|---|---|---|
| MP3 | `libmp3lame` | 96, 128, 160, 192, 256, 320 kbps | 128 kbps |
| M4A/AAC | `aac` | 64, 96, 128, 160, 192 kbps | 128 kbps |
| WAV | `pcm_s16le`, `pcm_s24le` | 16-bit or 24-bit PCM, RF64 for large files | 16-bit |
| FLAC | `flac` | Compression levels 0, 5, 8 | 5 |

FLAC compression changes encoding work and file size, not decoded quality. OpenWave P2P Radio records 16-bit PCM, so 24-bit WAV does not add source precision. Recording a received Opus stream to WAV or FLAC cannot undo the loss from the broadcast. The Tuner pauses encoding during intentional signed RECAST standby and resumes with non-standby playout. A recording error clears the recording checkbox and displays a diagnostic without stopping the stream. Recording and rebroadcasting require appropriate content rights.

## Recording files and recovery

Completed recordings include a `<audio-file>.openwave.json` sidecar. A received RECAST may include observed track metadata and approximate offsets in the saved audio. Standby intervals contribute a timeline marker but do not add silent duration. Offsets are descriptive, not sample-accurate chapter positions. A recording containing any RECAST audio remains marked as such.

Audio is written to a hidden `*.partial.<extension>` file in the recording directory and published only after successful finalization. A clean M4A stop remuxes fragmented AAC into a conventional M4A file without re-encoding. WAV uses RF64 when necessary. Failed or interrupted source recordings are retained for possible recovery, while stale temporary sidecar files are removed. A failed sidecar write does not remove a completed audio file.

Use `Get-ChildItem -Force` (PowerShell) or `ls -la` (Linux and macOS) to find partial recordings. For a fragmented M4A with readable fragments, the bundled FFmpeg may recover audio into a different filename:

```bash
"/path/to/FFmpeg/openwave-ffmpeg" -hide_banner -i ".example.partial.m4a" -map 0:a:0 -c:a copy -movflags +faststart -f ipod "recovered.m4a"
```

Add `.exe` to the executable name on Windows. Some truncated WAV headers can be read with `-ignore_length 1`. FLAC and MP3 partials may retain valid frames. Recovery is not guaranteed, and renaming a partial file does not finalize it. Older players may not support RF64. See [FFmpeg format documentation](https://ffmpeg.org/ffmpeg-formats.html) for container details.

## FFmpeg runtime

FFmpeg is required for local file decoding, metadata extraction, and recording. Unrecorded LIVE broadcasts, unrecorded tuned stations, Relay, and Discovery do not require FFmpeg. Release packages for the desktop application and headless Caster include an audio-only executable under `FFmpeg/openwave-ffmpeg` (`.exe` on Windows). The macOS application bundle uses `Contents/Helpers/openwave-ffmpeg`, with notices under `Contents/Resources/FFmpeg`. The Caster container includes `/app/FFmpeg/openwave-ffmpeg`.

The bundled executable is checked first for `openwave-ffmpeg`. If missing, the application searches `PATH` for it and then for the standard `ffmpeg`. Only absolute directories listed in `PATH` are searched. The desktop application displays a warning the first time it uses standard FFmpeg, and the headless Caster logs a similar warning. Format support and audio quality may vary by version. Restart the application after changing the executable or `PATH`. If the selected executable fails to start, the application reports the error. Use only trusted executables and directories. For build instructions and corresponding source code, see [Building FFmpeg](technical/FFMPEG-BUILD.md).
