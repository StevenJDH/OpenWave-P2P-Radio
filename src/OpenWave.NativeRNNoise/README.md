# OpenWave.NativeRNNoise

![Maintenance](https://img.shields.io/badge/yes-4FCA21?label=maintained&style=flat)
![GitHub](https://img.shields.io/github/license/StevenJDH/OpenWave-P2P-Radio)

OpenWave.NativeRNNoise provides the cross-platform native integration of official [Xiph.Org RNNoise](https://github.com/xiph/rnnoise) for OpenWave P2P Radio, with enhanced runtime CPU dispatch, processor and operating system compatibility safeguards, pinned native builds, and automated validation.

This is an internal supporting project for `OpenWave.Desktop`, not a separate OpenWave P2P Radio application. OpenWave.Caster, OpenWave Relay, and OpenWave Discovery do not use it. The native project uses CMake independently of the managed solution. Standard CMake presets support IDEs, Make, scripting, and CI without a separate Visual Studio project or managed solution integration. Normal `dotnet build` and `dotnet test` operations do not require the native toolchain.

For microphone processing order, controls, and managed fail-open behavior, see [Microphone Audio Processing](../../docs/MICROPHONE-AUDIO-PROCESSING.md).

[![Buy me a coffee](https://img.shields.io/static/v1?label=Buy%20me%20a&message=coffee&color=important&style=flat&logo=buy-me-a-coffee&logoColor=white)](https://www.buymeacoffee.com/stevenjdh)

## Implementation ownership and provenance

The upstream Git checkout is not modified or forked. The OpenWave P2P Radio CMake overlay compiles the pinned upstream neural network code and dispatch tables with a replacement x64 CPU detector. That detector is project-specific code linked into the native library, not a change to the denoising algorithm or the public C API. For MSVC ARM64 only, the overlay also adapts four vector casts in a generated copy of the upstream sources. The pinned checkout and model remain unchanged.

| Component | Implementation origin |
|---|---|
| Noise suppression algorithm | Xiph.Org RNNoise and contributors |
| Pretrained neural network model | Xiph.Org RNNoise |
| SSE2 neural kernels | Xiph.Org RNNoise |
| SSE4.1 neural kernels | Xiph.Org RNNoise |
| AVX2 + FMA neural kernels | Xiph.Org RNNoise |
| ARM64 NEON neural kernels | Xiph.Org RNNoise |
| x64 runtime dispatch tables | Xiph.Org RNNoise |
| Public native C API | Xiph.Org RNNoise |
| Enhanced CPU feature detection and tier selection | StevenJDH/OpenWave-P2P-Radio |
| Operating system AVX-state compatibility checks | StevenJDH/OpenWave-P2P-Radio |
| Cross-platform CMake build definition | StevenJDH/OpenWave-P2P-Radio |
| Compiler compatibility and SIMD baseline guards | StevenJDH/OpenWave-P2P-Radio |
| CPU detection regression tests | StevenJDH/OpenWave-P2P-Radio |
| Native API smoke tests | StevenJDH/OpenWave-P2P-Radio |
| Build, staging, and release automation | StevenJDH/OpenWave-P2P-Radio |

The official regular pretrained model is embedded in the native library on every RID. The [Build Guide](../../docs/technical/RNNOISE-BUILD.md#pinned-source-and-model) describes the source and model pins and verification procedure.

See [THIRD-PARTY-NOTICES.md](../../THIRD-PARTY-NOTICES.md) for the pinned version, BSD 3-Clause license, attribution, and the separate model licensing caution. Keep the upstream `RNNOISE-LICENSE.txt` with distributed native binaries and confirm the rights to the embedded model before public redistribution.

## Project layout

```text
src/OpenWave.NativeRNNoise/
  .cache/                             Pinned source and model downloads (ignored)
  .vscode/                            Optional VS Code settings and extension recommendations
  CMakeLists.txt                      Native library and CTest targets
  CMakePresets.json                   Shared configure, build, and test presets
  cmake/Simd.cmake                    Target validation and per-source SIMD configuration
  cmake/MsvcArm64Compatibility.cmake  Build-local NEON portability overlay
  src/
    cpu_dispatch.c/.h                 OS-aware x64 CPU selector
    simd_guard.c                      Compile-time architecture and SIMD checks
    msvc-arm64/arm_neon.h             MSVC ARM64 header compatibility
  tests/
    cpu_dispatch_test.c               Synthetic and host CPU detection tests
    rnnoise_smoke.c                   Shared-library API and inference smoke test
  build/<RID>/                        Generated CMake artifacts and tests (ignored)
```

The shared entry point is `.github/scripts/prepare-rnnoise.ps1`. CMake defines the native build configuration for both local builds and the Native AOT release workflow.

## Building and staging

From the repository root:

```bash
make build-rnnoise
make test-rnnoise rid=win-x64
make build-native
```

Or invoke the script directly on Windows:

```powershell
.\.github\scripts\prepare-rnnoise.ps1 -Rid win-x64
```

On Linux and macOS, invoke the script with `pwsh -NoProfile -File .github/scripts/prepare-rnnoise.ps1`. The RID defaults to the host architecture. The Build action validates and stages the native library and license for the desktop application.

See the [RNNoise Build Guide](../../docs/technical/RNNOISE-BUILD.md) for toolchain requirements, all script actions, CMake and IDE development, CPU dispatch, native validation, troubleshooting, and pin updates.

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