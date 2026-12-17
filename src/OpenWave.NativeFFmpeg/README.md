# OpenWave.NativeFFmpeg

![Maintenance](https://img.shields.io/badge/yes-4FCA21?label=maintained&style=flat)
![GitHub](https://img.shields.io/github/license/StevenJDH/OpenWave-P2P-Radio)

OpenWave.NativeFFmpeg provides the cross-platform native integration of official [FFmpeg](https://ffmpeg.org/) and [LAME](https://lame.sourceforge.io/) for OpenWave P2P Radio, with pinned audio-only builds, runtime CPU dispatch, platform compatibility safeguards, and automated validation.

This is an internal supporting project for `OpenWave.Desktop` and `OpenWave.Caster`, not a separate OpenWave P2P Radio application. OpenWave Relay and OpenWave Discovery do not use it. The application communicates with the executable through a separate process. Normal managed builds do not need FFmpeg's native build tools.

[![Buy me a coffee](https://img.shields.io/static/v1?label=Buy%20me%20a&message=coffee&color=important&style=flat&logo=buy-me-a-coffee&logoColor=white)](https://www.buymeacoffee.com/stevenjdh)

## Implementation ownership and provenance

The preparation script uses the pinned official Microsoft vcpkg build recipes, including their platform fixes, and applies an OpenWave P2P Radio audio profile to a build-local copy of the FFmpeg port. A separate encoder-only overlay builds LAME with MSVC or upstream configure/Make. The upstream checkout is not modified or forked. FFmpeg and LAME remain upstream implementations. Their static libraries are linked into the standalone FFmpeg executable.

| Component | Implementation origin |
|---|---|
| Audio decoding, encoding, demuxing, muxing, and metadata | FFmpeg and contributors |
| Audio resampling, downmixing, and CPU dispatch | FFmpeg and contributors |
| MP3 encoding | LAME project and contributors |
| Native build recipes and platform compatibility patches | Microsoft vcpkg and contributors |
| FFmpeg platform compatibility | FFmpeg and Microsoft vcpkg contributors |
| LAME encoder sources, CPU dispatch, and MSVC configuration | LAME project and contributors |
| LAME encoder-only CMake overlay and ARM64 header adapter | StevenJDH/OpenWave-P2P-Radio |
| Audio-only configure profile and target selection | StevenJDH/OpenWave-P2P-Radio |
| PowerShell, CMake, and Make orchestration | StevenJDH/OpenWave-P2P-Radio |
| Runtime dependency and audio smoke tests | StevenJDH/OpenWave-P2P-Radio |
| Staging, provenance, and release preparation | StevenJDH/OpenWave-P2P-Radio |

The upstream pins and archive digests are recorded in [cmake/pins.json](cmake/pins.json). See [Third-Party Notices](../../THIRD-PARTY-NOTICES.md) for attribution and licensing information.

## Project layout

```text
src/OpenWave.NativeFFmpeg/
  CMakeLists.txt           Native build orchestration and CTest target
  CMakePresets.json        Six RID configure/build/test presets
  FFmpeg.targets           Shared Desktop/Caster runtime copy and validation
  cmake/AudioProfile.cmake Audio-only configure allowlist
  cmake/pins.json          Pinned upstream sources and build backend
  cmake/ports/mp3lame/     LAME encoder-only overlay and MSVC ARM64 adapter
  build/<RID>/             Optional generated CMake workspace (ignored)
```

The shared entry point is `.github/scripts/prepare-ffmpeg.ps1`. CMake invokes the same script for IDE builds, while vcpkg supplies the pinned native build recipes.

## Building and staging

From the repository root:

```bash
make build-ffmpeg
make test-ffmpeg rid=win-x64
make build-native
```

Or invoke the script directly on Windows:

```powershell
.\.github\scripts\prepare-ffmpeg.ps1 -Rid win-x64
```

On Linux and macOS, invoke the script with `pwsh -NoProfile -File .github/scripts/prepare-ffmpeg.ps1`. The RID defaults to the host architecture. The Build action validates and stages the executable, notices, and build records for the desktop application and headless Caster, along with the corresponding-source payload.

See the [FFmpeg Build Guide](../../docs/technical/FFMPEG-BUILD.md) for toolchain requirements, all script actions, CMake development, build caching, runtime verification, macOS universal assembly, and corresponding-source distribution.

## Contributing
Thanks for your interest in contributing! There are many ways to contribute to this project. Get started [here](https://github.com/StevenJDH/.github/blob/main/docs/CONTRIBUTING.md).

## Do you have any questions?
Many commonly asked questions are answered in the FAQ:
[https://github.com/StevenJDH/OpenWave-P2P-Radio/wiki/FAQ](https://github.com/StevenJDH/OpenWave-P2P-Radio/wiki/FAQ)

## Want to show your support?

|Method          | Address                                                                                   |
|---------------:|:------------------------------------------------------------------------------------------|
|PayPal:         | [https://www.paypal.me/stevenjdh](https://www.paypal.me/stevenjdh "Steven's Paypal Page") |
|Cryptocurrency: | [Supported options](https://github.com/StevenJDH/StevenJDH/wiki/Donate-Cryptocurrency)    |
|GitHub:         | [Sponsor @StevenJDH](https://github.com/sponsors/StevenJDH "Sponsor @StevenJDH")          |


// Steven Jenkins De Haro ("StevenJDH" on GitHub)