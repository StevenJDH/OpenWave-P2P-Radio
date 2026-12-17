# Building FFmpeg

The native preparation project builds an application-local LGPL audio-only FFmpeg executable for the desktop application and headless Caster. The shared entry point is `.github/scripts/prepare-ffmpeg.ps1`. The following procedures also apply to reconstructed corresponding-source trees.

## Pinned sources and build configuration

| Component | Pin | Source |
|---|---|---|
| FFmpeg | 9.1 | [Official tagged source](https://github.com/FFmpeg/FFmpeg/tree/n9.1) |
| LAME | 4.1 | [Official release archive](https://sourceforge.net/projects/lame/files/lame/4.1/) |
| Microsoft vcpkg | `a883d1219da1209e38c5bec577673ae309788a89` | [Pinned recipes and tools](https://github.com/microsoft/vcpkg/tree/a883d1219da1209e38c5bec577673ae309788a89) |

The pinned vcpkg revision provides FFmpeg 9.1, with an encoder-only LAME 4.1 overlay. `src/OpenWave.NativeFFmpeg/cmake/pins.json` records the FFmpeg SHA-512 from the pinned vcpkg recipe and the LAME SHA-256 published for the official release archive (also recorded by the MSYS2 LAME 4.1 package and Fossies). Preparation checks the Git revision, rejects modified tracked vcpkg files, and verifies both source archives. The LAME overlay verifies its archive again before extraction. vcpkg acquires auxiliary tools using pinned tool and package recipes. It does not install a system-wide package manager or compiler. Compiler/SDK versions are not pinned, so byte-for-byte identical builds are not promised. Review FFmpeg/LAME security releases and vcpkg changes before upgrading.

The OpenWave P2P Radio profile is added to a generated copy of the vcpkg FFmpeg port. The profile enables only MP3, AAC, ALAC, FLAC, and PCM audio codecs, MP3/M4A/WAV/RF64/FLAC/raw audio containers, FFmetadata, local file/pipe protocols, resampling, and internal CLI dependencies. ALAC encoding is retained for generating test fixtures. Video codecs, network streaming, device capture, FFplay, FFprobe, GPL, and nonfree components are excluded. FFmpeg's own runtime CPU dispatch remains enabled. The unstable video scaling backend is disabled, including for MSVC ARM64, using the upstream configure option and pinned port. The RNNoise-specific NEON header is not reused. On Windows, the LAME overlay uses CMake with MSVC, upstream `configMS.h`, and the encoder translation units from the 4.1 Visual Studio property sheet. Its x64 SIMD kernels use upstream CPU/OS-state dispatch, without a global AVX baseline or IPO. ARM64 adds the upstream NEON encoder kernel and a separate `arm_neon.h` adapter to MSVC's `arm64_neon.h`. A compiler-architecture probe and the actual kernel compilation must succeed. No scalar fallback silently replaces a failed ARM64 build. On Linux and macOS, the upstream configure/Make build selects the supported SIMD tiers. `--disable-native` prevents host-specific tuning. The LAME decoder, command-line frontend, and optional mpg123/libsndfile dependencies are not needed by FFmpeg and are excluded.

## Prerequisites and compiler selection

| RID | Compiler | Validation host |
|---|---|---|
| win-x64 | MSVC x64 | Windows x64 or ARM64 with x64 execution support |
| win-arm64 | MSVC ARM64 | Windows ARM64 |
| linux-x64 | Native C/C++ compiler | Linux x64 |
| linux-arm64 | Native C/C++ compiler | Linux ARM64 |
| osx-x64 | Apple Clang | Intel Mac or Apple Silicon with Rosetta |
| osx-arm64 | Apple Clang | Apple Silicon |

Windows needs Windows PowerShell 5.1 (powershell) or PowerShell 7 (pwsh), Git, Visual Studio with Desktop development with C++, the matching x64/ARM64 compiler tools, and the Windows SDK. Ordinary Command Prompt or PowerShell is sufficient. The script uses `vswhere.exe` (including previews and Build Tools) and selects an instance with the target MSVC component, or honors an explicitly provided `VCPKG_VISUAL_STUDIO_PATH`. vcpkg initializes the developer environment for MSVC and builds LAME and FFmpeg with it. Install the host compiler as well when cross-compiling. There is no need to manually install MinGW, MSYS2, or NASM: MSYS shell utilities, NASM, CMake/Ninja as required by vcpkg, and other build helpers are acquired and cached automatically. On Windows ARM64, the cached x64 MSYS utilities require Windows x64 emulation. The delivered FFmpeg is ARM64. The static CRT is selected and unexpected imported DLLs are rejected using MSVC `dumpbin.exe`.

Linux and macOS need PowerShell 7, Git, Bash, GNU Make, a suitable native compiler, standard build utilities, and network access on the first preparation. For Debian/Ubuntu, install `build-essential curl zip unzip tar pkg-config file autoconf automake libtool` (and `nasm` on x64). On macOS, install Xcode Command Line Tools and the Homebrew packages `autoconf automake libtool pkg-config` (and `nasm` for Intel builds). Intel builds on Apple Silicon need Rosetta. macOS targets use a 12.0 deployment target. For IDE/CMake wrappers, use CMake 3.21 or newer (Visual Studio 2026 generator requires 4.2+). The PowerShell/Make entry point does not require separately installed CMake when the backend can acquire it.

Linux builds retain the system glibc and loader. Build on a compatible baseline and test the actual deployment environment. The standalone executable is not a fully static OS binary. macOS universal merging and signing are handled by the release workflow. The Caster chiseled container uses the same verified Linux executable and checks its compatibility with the final image as the non-root user.

## Makefile and script operations

| Command | Action | Behavior |
|---|---|---|
| `make prepare-ffmpeg` | Prepare | Fetch pinned recipes and verify/download FFmpeg and LAME sources without compilation |
| `make build-ffmpeg` | Build | Prepare, build Release, test, and stage |
| `make rebuild-ffmpeg` | Rebuild | Clean the selected RID, then Build |
| `make clean-ffmpeg` | Clean | Remove selected RID build and staged files. Keep shared downloads |
| `make test-ffmpeg` | Test | Validate and exercise an existing built executable without downloads |
| `make stage-ffmpeg` | Stage | Recheck source/build provenance, test, and stage an existing build |
| `make check-ffmpeg` | Check | Compare pinned vcpkg revision and FFmpeg/LAME port versions against upstream vcpkg without updates |

The Check action reports the available vcpkg ports (including the upstream LAME port, which may be older than the project's overlay), not necessarily the latest independent upstream FFmpeg or LAME release. Pins remain unchanged.

Aggregate targets `make build-native`, `make rebuild-native`, `make test-native`, and `make clean-native` invoke RNNoise and then FFmpeg sequentially, respecting `rid=` and `POWERSHELL=`. A failed operation stops the sequence.

```powershell
make build-ffmpeg rid=win-x64
make build-native
.\.github\scripts\prepare-ffmpeg.ps1 -Action Rebuild -Rid win-x64
```

On Linux and macOS, invoke `pwsh -NoProfile -File .github/scripts/prepare-ffmpeg.ps1`. The `-Rid` argument is optional and defaults to the host OS/CPU architecture. Cross-OS builds and Linux cross-architecture builds are rejected. The target executable must be runnable for the Build, Test, and Stage actions. In `src/OpenWave.NativeFFmpeg`, CMake provides six presets using the same script, e.g. `cmake --preset win-x64`, `cmake --build --preset win-x64`, and `ctest --preset win-x64`. The wrapper does not replace the official FFmpeg configure/Make build. LAME uses the MSVC CMake overlay or upstream configure/Make on Unix.

### Cache and staged files

The default native cache is `%LOCALAPPDATA%/OpenWave/ffmpeg/<repository-key>` on Windows or `~/.cache/OpenWave/ffmpeg/<repository-key>` elsewhere. It is separate from the repository to avoid spaces in upstream build paths. Set `OPENWAVE_FFMPEG_CACHE` to an absolute, writable, whitespace-free directory if needed (for example `C:\OpenWaveNativeCache\ffmpeg`). Use a dedicated cache for this checkout. Run native operations sequentially. The cache holds the pinned revision-specific vcpkg checkout, download/tool cache, and RID-specific buildtrees, installed packages, and diagnostics. `OPENWAVE_FFMPEG_JOBS` controls concurrency (default 4).

Cached source archives are always checked. Copy verified archives into the cache's `downloads/` directory to avoid downloading them again. A fully cached backend can reuse its downloaded tools and build dependencies, while initial preparation and new tool acquisition need network access. The script does not use a system vcpkg installation or binary package cache. A change to the audio profile or a build input invalidates that RID's previous build. Rebuild deletes only that RID's build and staged output, not the shared downloads or other RIDs. A native compilation or smoke test failure does not replace the last staged result. Each successful runtime stage replaces its destination directory. A failed stage must be retried before publishing. Clean removes the selected RID from central staging and both projects, not the existing managed build or publish output directories. Clean or republish those outputs separately. A change to the preparation script invalidates the local build identity and may require rebuilding the selected RID once, but local source and tool downloads remain cached. In GitHub Actions, changes to source preparation scripts also invalidate the source and tool cache key and the compiled cache key.

### Release workflow caches

All release modes use the same GitHub Actions cache preparation action. It sets `OPENWAVE_FFMPEG_CACHE` to `openwave-ffmpeg` under the runner's temporary root and restores two independent cache layers before preparing each RID:

| Cache | Contents | Identity |
|---|---|---|
| Sources and tools | Download directory and pinned vcpkg checkout | Host RID, runner OS family, cache path, pins, and source preparation scripts |
| Compiled native packages | RID-specific installed packages, generated ports and triplets, `inputs.txt` and `binary.sha512` | Target RID, source cache identity, build profile, LAME overlay, native preparation and test scripts, CI fingerprint helper, and native toolchain |

The native toolchain fingerprint covers the selected Visual Studio installation, MSVC compiler versions, and Windows SDK versions on Windows. Linux uses compiler, linker, distribution, and glibc/header package versions. macOS uses the operating system, Xcode, SDK, and compiler versions. NASM is fingerprinted where it is installed as a system prerequisite. The complete runner image revision, application version, application source, documentation, and RNNoise inputs are not cache keys. Routine application changes therefore need not rebuild FFmpeg. Compiler/SDK version changes can still cause cache misses.

Only exact compiled cache matches are eligible for reuse. If both layers are available, the action invokes `Stage`, not `Build`: source pins, build identity, executable digest, versions, architecture, dependency imports, and functional smoke tests are still checked. Fresh runtime files, build records, and corresponding source are staged for the current release. If either layer is missing, `Rebuild` compiles and validates the selected RID from the pinned sources. This also handles a compiled cache whose source/tool cache was evicted (for example, the Windows tests need cached MSYS tools). Failed verification on a hit fails the job rather than silently accepting or replacing that cache. Delete the affected cache entry in Actions before retrying.

The two thin macOS targets have separate compiled cache entries and share the source/tool cache within their sequential job. Validated entries are saved immediately after staging each target, so failures later in packaging do not require native recompilation on the next run. Buildtrees, temporary packages, compilation logs, staged/published applications, release archives, and signed executables are not cached. Compile logs are staged when available from a fresh build. A cache hit has no new compile logs. Universal merging, signing, source archive generation, and release/Docker verification still run normally.

GitHub's cache access scopes, retention, and storage limits apply. A cache miss or eviction is not a release prerequisite failure. It triggers a normal build. The cache is an acceleration mechanism, not the corresponding-source archive or an independent provenance guarantee. Keep cache writes restricted to trusted builds, and inspect cache sizes and timings after the first successful runs.

### Source download failures

Some SourceForge mirrors can return an HTML page or an incomplete transfer instead of the archive. Preparation prefers the existing native `curl` executable (`curl.exe` on Windows), follows HTTPS redirects, and tries named SourceForge mirrors as well as the normal project download URLs. If curl is not available, PowerShell's `Invoke-WebRequest` is used. No additional compiler or download tool installation is required. Every attempt must match the same pinned SHA-256. Failed partial downloads are discarded. Diagnostics include the actual digest and file size when a downloaded archive has the wrong hash. An invalid existing cached archive is rejected, not silently replaced.

If all URLs fail, download `lame-4.1.tar.gz` from the official [SourceForge release directory](https://sourceforge.net/projects/lame/files/lame/4.1/) using a browser (select another mirror via Problems Downloading if necessary). The LAME 4.1 release archive is 3,113,779 bytes. The checksum, not file size, is the acceptance criterion. Verify its SHA-256 against `src/OpenWave.NativeFFmpeg/cmake/pins.json` (for example, `Get-FileHash -Algorithm SHA256 <archive>` in PowerShell), then copy the verified archive into the cache's `downloads/` directory and rerun `make prepare-ffmpeg`. Do not change the pinned digest to match a failed download.

```text
artifacts/ffmpeg/<RID>/
  Native/FFmpeg/
    openwave-ffmpeg[.exe]
    BUILD-CONFIG.txt
    licenses/
      FFMPEG-LICENSE.txt
      LAME-LICENSE.txt
      SOURCE.txt
  source/
    ffmpeg-ffmpeg-n9.1.tar.gz
    lame-4.1.tar.gz
    SHA512SUMS                      FFmpeg archive
    SHA256SUMS                      LAME archive
    vcpkg-pinned.zip
    ffmpeg/                         Generated port with OpenWave audio profile
    mp3lame/                        Generated LAME 4.1 encoder-only port
    triplets/                       Actual RID build configuration
    .github/scripts/                Preparation and smoke-test scripts
    src/OpenWave.NativeFFmpeg/      CMake files and pins
    docs/technical/FFMPEG-BUILD.md
  diagnostics/                      Available build logs
```

The generated vcpkg port installs the audio-only executable as `openwave-ffmpeg` (`openwave-ffmpeg.exe` on Windows). The upstream build targets and FFmpeg version output are unchanged.

All generated runtime files are ignored by Git. Successful Build and Stage also copy the verified runtime to `src/OpenWave.Desktop/Native/FFmpeg/<RID>/` and `src/OpenWave.Caster/Native/FFmpeg/<RID>/`. The shared `FFmpeg.targets` selects the explicit target RID or the SDK host RID and copies the files into `FFmpeg` next to the application executable in build and publish outputs. No compiler tools or source archives are copied. Normal developer builds without a staged runtime can use PATH. An incomplete stage fails rather than falling back silently. Stop running applications before replacing executable files. Use `-p:RequireBundledFfmpeg=true` to require the complete bundle during a manual build or publish (release CI always sets it).

### Runtime verification

The `prepare-ffmpeg-release.ps1` script verifies each thin runtime during Native AOT release preparation. It compares all required published runtime files against the verified native stage by SHA-512, rejects bundles in Relay and Discovery, and prepares the corresponding-source input archive.

The `verify-ffmpeg-runtime` composite action invokes the same script in verification-only mode. This mode requires neither a native stage nor a release version, generates no source archives, and does not change the native build or cache identity.

Both modes require a matching RID, exactly one valid executable digest in `BUILD-CONFIG.txt`, the expected binary architecture, and nonempty build records and license notices. Unix executable permissions are restored and checked. Architecture inspection uses PE headers on Windows, `readelf` on Linux, and `lipo` on macOS, without executing the target binary. These checks complement the native smoke tests rather than replace them.

From the repository root, an extracted thin runtime can be checked independently on a suitable host. Either Linux target architecture can be verified on the same Linux runner:

```powershell
pwsh -File .github/scripts/prepare-ffmpeg-release.ps1 -Rid linux-arm64 -RuntimeDirectory src/OpenWave.Caster/publish/arm64/FFmpeg
```

The optional `-ReferenceDirectory` argument also compares each required file with an available verified native runtime. See [Validation](VALIDATION.md#native-runtimes-and-containers) for the regression tests.

### macOS universal runtime

The `merge-ffmpeg-macos-universal` composite action invokes the FFmpeg merger script, which calls the generic Mach-O merger script directly. The same entry point can assemble a universal runtime from verified thin runtimes on macOS without GitHub Actions. The corresponding-source archive contains both scripts at their repository-relative paths. The destination directory must be absent or empty:

```bash
bash .github/actions/merge-ffmpeg-macos-universal/merge-ffmpeg-macos-universal.sh \
  artifacts/ffmpeg/osx-arm64/Native/FFmpeg \
  artifacts/ffmpeg/osx-x64/Native/FFmpeg \
  artifacts/ffmpeg/macos-universal/Native/FFmpeg
```

The Desktop `.app` stores the universal executable in `Contents/Helpers/openwave-ffmpeg` and licenses and per-RID build records in `Contents/Resources/FFmpeg`, while universal Caster uses `FFmpeg` next to its executable. The merger requires matching notices, preserves both original build records, and verifies both Mach-O architectures. Sign the merged executable before distributing it.

### Corresponding-source assembly

In every release mode, the workflow uploads intermediate source inputs separately from the application packages and combines all six using the .NET 10 file-based application `.github/scripts/combine-ffmpeg-source.cs` on `ubuntu-latest`. It uses only the .NET base class library, without a separate project or package reference. The release verification script invokes the same application with `pack-input` to write the per-RID archives using a consistent PAX format, avoiding platform-specific tar extensions. This operation requires the .NET 10 SDK already used for publishing the applications. To run it locally with the six release inputs, invoke it from the repository root:

```bash
dotnet run --file .github/scripts/combine-ffmpeg-source.cs -- artifacts/ffmpeg-source-inputs release-assets 0.1.0.26121
```

Substitute the release version matching the six input archives. The single final asset is `openwave-ffmpeg-source-<release-version>.tar.gz`. Files present and byte-identical across all six inputs are stored once under `source/`. Other files retain their exact contents under `build-configurations/<RID>/source/`. Each RID also retains its original `Native/FFmpeg/BUILD-CONFIG.txt` and `licenses/` in its configuration directory. The aggregation verifies the pinned upstream archives and checks that every RID source tree is reconstructable. The archive's README explains reconstruction.

## Redistribution and relinking

FFmpeg and LAME are linked statically into the FFmpeg executable, not into the OpenWave P2P Radio process. The build targets the LGPL configuration. Preserve the upstream license files and `BUILD-CONFIG.txt` with distributed runtimes. The corresponding source payload contains the exact verified original archives, a snapshot of the pinned vcpkg recipes (including patches), both generated overlays and triplet, and OpenWave P2P Radio scripts. To reproduce from the consolidated release archive, copy `source/` into a fresh directory, then overlay the contents of `build-configurations/<RID>/source/` (including hidden files). Use the included scripts and a compatible compiler, seed `downloads/` with the two verified archives, and let Prepare obtain the pinned vcpkg checkout. The `vcpkg-pinned.zip` provides the same recipe sources and patches for inspection or manual relinking. Recreating the tool cache offline also requires the pinned auxiliary tools.

When distributing binaries, make the complete corresponding source, build scripts, and any required relinking material available under the applicable license terms, including the ability to rebuild with modified LGPL libraries. Do not rely solely on an upstream URL. Retain the exact materials matching each release. Before public distribution, review [FFmpeg's license checklist](https://ffmpeg.org/legal.html), LAME's license, and any local patent requirements. The consolidated source asset for all six RIDs is available alongside the matching version in [GitHub Releases](https://github.com/StevenJDH/OpenWave-P2P-Radio/releases). Caster images retain the executable, build record, and license notices, but not the source archive. Keep the source asset accessible for as long as the corresponding binaries are distributed. No legal compliance determination is made by the native preparation or packaging scripts.
