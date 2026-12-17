# Audio Implementation

## Capture and DSP

The LIVE path uses OwnAudioSharp capture at the device rate and channel count, selects the strongest channel, bridges the input clock to 48 kHz mono, and emits 960-sample blocks. The pre-processing L/R peak and RMS meters are independent of effects. The processing order in `AudioEngine.CaptureAsync` is RNNoise, `MicrophoneLeveler`, `MicrophoneNoiseGate`, optional recording, and Concentus Opus encoding. RECAST and playback paths bypass microphone effects.

![LIVE capture processing order, meter locations, and recording and encoding branches](../images/live-audio-pipeline.svg)

`MicrophoneNoiseGate` is a managed sample-envelope processor rather than an OwnAudioSharp effect. The detector is post-gain smoothed RMS. Disabled processing is transparent. The following constants are fixed:

| Policy | Value |
|---|---|
| RMS rise / fall time constant | 15 / 60 ms |
| Attack | 10 ms exponential envelope |
| Hold | 150 ms below the close threshold |
| Release | 200 ms exponential envelope |
| Hysteresis | Close threshold 3 dB below the open threshold |
| Zero-input detector floor | Reset residual RMS at or below −120 dBFS only for an all-zero block with the gate already closed |

The microphone Input diagnostic is measured after optional RNNoise and before automatic gain, whereas the Gate reading is post-gain and smoothed. The first is sampled approximately once per second, and the second approximately 30 times per second. The Gate meter has no additional smoothing or peak hold. Zero detector RMS displays −∞, and finite readings below the graphical range remain available numerically.

## RNNoise

`MicrophoneRnnoiseSuppressor` owns one native recurrent-model state per LIVE session. It splits each 960-sample frame into two 480-sample calls. The RNNoise ABI uses float samples at PCM16 scale rather than normalized −1 to 1 values. Clamp the output to `short` and blend with the original PCM according to the selected wet/dry strength. Disabled or zero-strength suppression requires no native load. Loading, architecture, and entry-point failures bypass suppression without interrupting capture.

The [Native RNNoise Project](../../src/OpenWave.NativeRNNoise/README.md) builds the pinned official model into a single library per RID, with OS-aware x64 dispatch and ARM64 NEON. `make build-rnnoise` prepares the host target. Staging includes the native library and `RNNOISE-LICENSE.txt` under `src/OpenWave.Desktop/Native/RNNoise/<RID>/`. Preserve BSD 3-Clause notices and review model provenance before changing the pin.

## Playout and timing

`AdaptiveJitterBuffer` starts with six 20 ms frames, reorders packets within its window, raises its target after loss, and gradually lowers it during stability. `Take()` returns `PlayoutKind.Frame`, `Conceal`, or `Buffering`. `AudioEngine` decodes normal frames or asks Opus for local PLC on a missing deadline. `PlayoutCounters` increments after PCM submission. Buffering increments neither counter. Starvation re-primes the buffer, and large sequence jumps resynchronize it. The 20 ms periodic clock is not locked to physical output hardware, so long-run clock drift and actual output underruns require measurement.

Windows output-device transitions invalidate the cached device identifiers through `OwnaudioNet.Engine.OutputDeviceChanged`. The backend handles fallback to an available device. An OS default-device change alone may not cause a transition. Tuner visualizers consume decoded playback PCM, update at about 30 FPS, and remain independent of recording and network forwarding.

## Media and recording

`AudioInputFormats` defines input extensions, `AudioRecordingFormats` owns encoder and quality choices, and `FfmpegRuntime` resolves the application-local child executable. Decoder reads, process exit, and metadata probes have bounded deadlines. Metadata extraction is read-only and output-limited. See [Audio Files and Recording](../AUDIO-FILE-FORMATS.md) for file formats, playlist behavior, and recovery.

The recorder queues PCM with bounded capacity and evicts old frames under overload instead of blocking audio. It stages audio in same-directory partial files and publishes the final file after successful encoder exit. M4A uses one-second fragments with `empty_moov` and `default_base_moof`, followed by a lossless remux with `-c:a copy -movflags +faststart`. The temporary source is removed only after final publication. Recording sidecars use the atomic persistence helper.

The optional `Tracks` array includes `OffsetMilliseconds`, `Title`, `Artist`, `Album`, and standby markers where observed. Track offsets measure submitted PCM, not wall-clock time or verified song boundaries. Repeated announcements do not duplicate entries, but later plays may add entries. The timeline is bounded to 4,096 entries, with `TrackTimelineTruncated` set when exceeded. Queue drops and metadata timing can cause offset drift. LIVE-only recordings omit the optional timeline. `WasRecast` remains true after any RECAST interval. Standby uses the signed frame mode, with concealment inheriting the last verified playout mode, and pauses submitted PCM without closing the recorder.

For origin signatures and metadata wire encoding, see [Network Protocol](NETWORK-PROTOCOL.md). For native FFmpeg builds, see [FFmpeg Build](FFMPEG-BUILD.md).
