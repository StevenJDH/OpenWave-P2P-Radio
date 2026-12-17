# Microphone Audio Processing

The Caster's microphone processing controls affect LIVE capture only. RECAST, local monitoring, offline playback, and received radio audio bypass them. RNNoise suppression and the noise gate are independent and disabled by default. Both can be adjusted during a LIVE session.

| Control | Default | Range / effect |
|---|---|---|
| Noise suppression | Off | RNNoise reduces background noise in speech |
| Suppression strength | 80% | 0–100% processed-signal blend, with 0% bypass |
| Noise gate | Off | Attenuates the signal below the RMS threshold |
| Gate threshold | −40 dBFS | −60 to −10 dBFS |

The left and right meters show the input before processing. The optional Gate meter shows gain-adjusted mono RMS and has a draggable threshold marker. Gate hold and release prevent abrupt changes, so the gate can remain open briefly below its threshold. Automatic microphone gain operates between suppression and gating.

Processed capture feeds both the broadcast and optional LIVE recording. RNNoise is speech-oriented, not acoustic echo cancellation, and strong settings may alter music or quiet speech. A missing or incompatible native RNNoise library is reported in the status area, while capture continues without suppression. Release packages include the matching native library. Developer builds can stage it with `make build-rnnoise` as described in the [RNNoise Build Guide](technical/RNNOISE-BUILD.md).

Settings persist on normal shutdown. See [Audio Files and Recording](AUDIO-FILE-FORMATS.md) for recording choices and [Technical Audio Processing](technical/AUDIO.md) for signal flow and implementation details.
