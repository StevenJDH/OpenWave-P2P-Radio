# Architecture

OpenWave P2P Radio separates device-independent media, signed wire messages, and UDP networking from platform-specific applications. All four executables target .NET 10 Native AOT. The desktop application combines Caster and Tuner within a retained Avalonia shell. A Tuner Relay forwards verified audio during network listening. The headless Caster originates RECAST audio, the headless Relay forwards verified datagrams without transcoding, and Discovery hosts an optional in-memory HTTP directory. Discovery never carries media.

## Project boundaries

All managed and native projects, including `OpenWave.Tests`, reside under `src/`. The solution and shared MSBuild configuration remain at the repository root.

| Project | Responsibility |
|---|---|
| `OpenWave.Protocol` | Wire formats, invitations, signing, station identity, and verification. No project references. |
| `OpenWave.Persistence` | Application paths, atomic storage, and persistent identities. References Protocol. |
| `OpenWave.Network` | UDP peer sessions, route selection, LAN discovery, and directory clients. References Protocol. |
| `OpenWave.Media` | Local audio decoding, playlists, metadata, paced RECAST, and Concentus Opus encoding. No audio-device dependency. |
| `OpenWave.Audio` | Device capture, processing, jitter buffering, Opus decoding, and playback. References Media and Protocol. |
| `OpenWave.Recording` | Recording formats, encoder subprocesses, and metadata sidecars. References Media, Protocol, and Persistence. |
| `OpenWave.Logging` | Shared source-generated console logging support and safe text rendering. No network or audio dependency. |
| `OpenWave.Desktop` | Avalonia workspaces, view models, session orchestration, and platform integration. |
| `OpenWave.Caster` | Headless source playback, signed broadcasting, and optional reverse uplink. |
| `OpenWave.Relay` | Headless upstream recovery and verified packet forwarding. |
| `OpenWave.Discovery` | HTTP registration, grouped browsing, and bounded in-memory admission. |
| `OpenWave.NativeRNNoise`, `OpenWave.NativeFFmpeg` | Native preparation, tests, and staged runtime files. |

Dependencies point toward lower-level capabilities. Media does not reference Audio, Recording, or an executable. Relay and Discovery need neither FFmpeg nor an audio engine. Application metadata is obtained from the explicitly selected assembly by `ApplicationMetadata`, with Desktop-specific identifiers in `DesktopApplicationMetadata`.

## Data flow

![Runtime topology showing the Caster, Relay, Tuner Relay, downstream Tuners, and optional Discovery](../images/architecture-overview.svg)

Microphone capture processing and FFmpeg file decoding produce PCM for Opus encoding. The Caster signs audio and metadata once. Receiving nodes verify the origin signature and apply replay protection. Tuner Relays and Relays forward the verified datagrams unchanged, while the Tuner independently buffers and decodes received audio for playback and optional recording. See [Audio Implementation](AUDIO.md), [Network Protocol](NETWORK-PROTOCOL.md), and [Discovery API](DISCOVERY-API.md) for each layer.

## Extensibility

Keep wire serialization independent of UI and persistence. Use source-generated JSON metadata, bounded input and queues, cancellation-aware operations, and platform-safe Native AOT dependencies. New settings belong to the owning application or library. Prefer deterministic policy tests for timing and resource bounds, with actual hardware and native deployment covered by [Validation](VALIDATION.md).
