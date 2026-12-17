# Technical Documentation

Developer references describe the application structure, protocol implementation, build tooling, and validation. Operational instructions and configuration are indexed in the [User Documentation](../README.md). The [Terminology Reference](../TERMINOLOGY.md) defines application names and network roles.

| Document | Scope |
|---|---|
| [Architecture](ARCHITECTURE.md) | Project dependencies and application boundaries |
| [Desktop Implementation](DESKTOP.md) | MVVM, lifecycle, persistence, platform integration, and scrolling |
| [Audio Implementation](AUDIO.md) | Capture, RNNoise, jitter buffering, metadata, and recording |
| [Network Protocol](NETWORK-PROTOCOL.md) | Signed wire formats, peer control, retry policy, and congestion containment |
| [Discovery API](DISCOVERY-API.md) | HTTP contract, publisher ownership, registration, and grouped queries |
| [RNNoise Build](RNNOISE-BUILD.md) | Native toolchain, CMake and IDE development, CPU dispatch, validation, and pin updates |
| [FFmpeg Build](FFMPEG-BUILD.md) | Native toolchain, build cache, staging, and corresponding source |
| [Release Workflow](RELEASES.md) | Native AOT packaging, macOS bundle, icons, and image publication |
| [Validation](VALIDATION.md) | Automated tests, manual regression scenarios, and release requirements |
| [Mobile Application Design](MOBILE-DESIGN.md) | Design considerations for future Android and iOS support |
