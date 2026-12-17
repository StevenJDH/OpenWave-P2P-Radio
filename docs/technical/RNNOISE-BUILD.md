# Building RNNoise

The [OpenWave.NativeRNNoise Project](../../src/OpenWave.NativeRNNoise/README.md) builds a native RNNoise library for the desktop application. The same PowerShell entry point and CMake configuration are used for developer builds and the Native AOT release workflow. Normal managed builds do not require the native toolchain.

## Pinned source and model

The pinned upstream revision and expected model SHA-256 are defined in [prepare-rnnoise.ps1](../../.github/scripts/prepare-rnnoise.ps1). The script checks out the official repository, reads the pinned `model_version`, downloads the corresponding archive from `https://media.xiph.org/rnnoise/models/`, verifies its SHA-256, and extracts the generated `src/rnnoise_data.c/.h`. This is the official regular (larger) pretrained model, not the optional `rnnoise_data_little.c` variant described in the [pinned upstream README](https://github.com/xiph/rnnoise/blob/70f1d256acd4b34a572f999a05c87bf00b67730d/README). The regular model is used on every RID. No model training, separate weights file, or runtime download is required. The upstream checkout, downloaded archive, and compiled artifacts are not committed.

See [THIRD-PARTY-NOTICES.md](../../THIRD-PARTY-NOTICES.md) for upstream attribution, the BSD 3-Clause license, and the separate model licensing caution. Confirm the rights to the embedded model before public redistribution.

## Building and staging

Prerequisites: Windows PowerShell 5.1 (`powershell`) or PowerShell 7 (`pwsh`) on Windows, PowerShell 7 on Linux/macOS, `git`, `cmake` (3.21 or newer, including `ctest`), `tar`, and a suitable C compiler/toolchain. GNU Make is optional. Network access is required for the first source/model download. On Windows, install Visual Studio with Desktop development with C++ and the appropriate x64/ARM64 MSVC components. CMake must support the installed Visual Studio generator (e.g. CMake 4.2 or newer for Visual Studio 2026). On Apple Silicon, install Rosetta to run the macOS x64 validation executable.

Ordinary Windows PowerShell or Command Prompt is sufficient for the script and Make commands: a Developer PowerShell session is not required when using Visual Studio generators. The script prefers a compatible `cmake` on PATH with a matching `ctest` beside it. If unavailable or incompatible, it discovers Visual Studio (including Build Tools and previews) through Microsoft's `vswhere.exe` and checks the bundled CMake/CTest installation. Install the **C++ CMake tools for Windows** component in Visual Studio Installer if needed. The script prints the selected CMake path, checks the version and (for Build and Rebuild) the requested/cached generator, and does not change PATH. CMake itself discovers MSVC and the SDK. The appropriate target compiler and SDK still need to be installed. On Linux/macOS a compatible pair must be on PATH.

Tool discovery runs before source/model downloads or rebuild cleanup. Prepare needs Git and tar for extraction, but not CMake. Clean needs neither. Test and Stage use the matched CTest installation, and Stage also checks Git provenance. Check needs only Git and network access. It does not require a RID or CMake. For raw `cmake` or `ctest` commands in the examples below, use Developer PowerShell, add the CMake bin directory to PATH, or invoke the full executable path printed by the script. `make test-rnnoise` needs no manual PATH adjustment on Windows.

From a Windows PowerShell session at the repository root:

```powershell
.\.github\scripts\prepare-rnnoise.ps1
# Or from another shell on Windows:
powershell -NoProfile -File .github/scripts/prepare-rnnoise.ps1 -Rid win-x64
dotnet build src/OpenWave.Desktop/OpenWave.Desktop.csproj -c Release
```

On Linux and macOS, invoke `pwsh -NoProfile -File .github/scripts/prepare-rnnoise.ps1`. The script defaults to `Build` and detects the host RID when `-Rid` is omitted. Use an explicit RID if running in an emulated environment or targeting a non-native architecture. The release workflow passes explicit RIDs.

## Makefile and script operations

Run from the repository root. Every Make target calls the same PowerShell script. No Docker or second build definition is involved.

| Make target | Script `-Action` | Behavior |
|---|---|---|
| `make prepare-rnnoise` | `Prepare` | Download, pin, verify, and extract dependencies only |
| `make build-rnnoise` | `Build` | Prepare, configure, compile Release, test, and stage |
| `make rebuild-rnnoise` | `Rebuild` | Clean the selected RID, then perform Build |
| `make clean-rnnoise` | `Clean` | Remove the selected RID build directory and staged library/license |
| `make test-rnnoise` | `Test` | Run CTest for an existing Release build, without downloading or compiling |
| `make stage-rnnoise` | `Stage` | Check prepared dependencies, test and stage an existing Release build |
| `make check-rnnoise` | `Check` | Compare pinned source and model with upstream without updating either |

Make defaults to `powershell` on Windows and `pwsh` elsewhere. For example:

```bash
make build-rnnoise
make rebuild-rnnoise rid=win-arm64
make test-rnnoise rid=win-x64 POWERSHELL=pwsh
```

The corresponding direct script operation on Windows is:

```powershell
.\.github\scripts\prepare-rnnoise.ps1 -Action Rebuild -Rid win-x64
```

`Clean` and `Rebuild` preserve `.cache/` and every other RID's build and staged files. They do not delete managed `bin/` or `obj/` output. Clean or rebuild the Desktop project separately if its output contains an older copy of the library. Stop any app using the DLL before replacing or deleting it on Windows. Run native operations sequentially, not concurrently against the shared source/model checkout or the same RID's CMake directory.

## CMake presets and IDE development

The configure, build, and test presets share the six RID names:

| Preset/RID | Target | Native filename |
|---|---|---|
| `win-x64` | Windows x64 | `rnnoise.dll` |
| `win-arm64` | Windows ARM64 | `rnnoise.dll` |
| `linux-x64` | Linux x64 | `librnnoise.so` |
| `linux-arm64` | Linux ARM64 | `librnnoise.so` |
| `osx-x64` | macOS Intel | `librnnoise.dylib` |
| `osx-arm64` | macOS Apple Silicon | `librnnoise.dylib` |

Configure presets are filtered by host OS. Windows uses CMake's normal Visual Studio generator discovery and explicitly selects the target platform (x64 or ARM64). Do not set `CMAKE_GENERATOR` to Ninja for these Windows presets because they use an IDE-generator architecture setting. Linux uses the configured compiler (native by default). Use a suitable cross toolchain explicitly if cross-compiling. macOS sets `CMAKE_OSX_ARCHITECTURES`. Selecting a RID does not install a compiler or guarantee the target can execute on the host. CMake and compile-time architecture checks apply to every target.

### Prepare dependencies (all IDEs)

From the repository root, run `make prepare-rnnoise` or invoke the shared PowerShell script with `-Action Prepare`. This downloads, pins, and verifies upstream source/model dependencies without configuring or compiling CMake. Open the `src/OpenWave.NativeRNNoise` folder itself in the IDE, rather than the repository root or the managed `.slnx`. The native project is a separate workspace. Neither IDE is required for ordinary managed builds.

### Visual Studio (Windows)

1. In Visual Studio Installer, modify the installed Visual Studio instance. Select **Desktop development with C++** and verify **C++ CMake tools for Windows**, the MSVC x64/x86 tools, a Windows SDK and, for ARM64 targets, the MSVC ARM64 tools under Individual components. Visual Studio 2026 requires CMake 4.2 or newer for its generator.
2. Select **File > Open > Folder** and open `src/OpenWave.NativeRNNoise`. In **Tools > Options > CMake > General**, enable `CMakePresets.json` integration if needed and allow automatic configuration or configure manually. Accept any CMake activation prompt for this workspace.
3. Select **Local Machine**, the `win-x64` or `win-arm64` configure preset, and the corresponding Release build preset. Wait for configuration to succeed. **Project > Configure Cache** can trigger it manually.
4. Select **Build > Build All** to compile the library and tests. Switch Solution Explorer to **CMake Targets View** to browse or build individual targets (`rnnoise`, `rnnoise_smoke` and, on x64, `rnnoise_dispatch_test`). IntelliSense uses the active CMake configuration. No separate include paths or compiler definitions are necessary. Executable test targets can also be selected as startup items for native debugging (Release builds may have limited debug information).
5. Run the matching tests using CTest/Test Explorer if available, or the `make test-rnnoise` command. Stage the library separately.

If the IDE only displays a normal folder or lacks build commands, verify the installed CMake component, workspace activation, and preset settings, then close and reopen the folder. Inspect **View > Output** for CMake configuration errors. Enable verbose CMake diagnostics under Tools > Options > CMake if needed. Check that the upstream source and model were prepared successfully. See [CMake projects in Visual Studio](https://learn.microsoft.com/en-us/cpp/build/cmake-projects-in-visual-studio) and [CMake presets in Visual Studio](https://learn.microsoft.com/en-us/cpp/build/cmake-presets-vs).

### Visual Studio Code (Windows, Linux, and macOS)

Install the Microsoft [CMake Tools](https://marketplace.visualstudio.com/items?itemName=ms-vscode.cmake-tools) extension for configuration, building, and testing. The Microsoft [C/C++](https://marketplace.visualstudio.com/items?itemName=ms-vscode.cpptools) extension is recommended for IntelliSense, navigation, and native debugging. The extensions do not install or replace the required native compiler, CMake, or CTest. The same platform toolchain prerequisites above still apply.

From a terminal with the `code` command available:

```bash
code --install-extension ms-vscode.cmake-tools
code --install-extension ms-vscode.cpptools
code src/OpenWave.NativeRNNoise
```

Run the last command from the repository root after preparing dependencies. Alternatively, open the native folder through **File > Open Folder**. The tracked `.vscode/extensions.json` recommends both extensions, and `.vscode/settings.json` enables presets and selects CMake Tools as the C/C++ IntelliSense configuration provider. These settings apply when the native folder is opened as a workspace. They do not change the managed solution or require contributors to use VS Code.

Open the Command Palette (Ctrl+Shift+P on Windows/Linux, Cmd+Shift+P on macOS):

| Command | Selection or operation |
|---|---|
| CMake: Select Configure Preset | Matching host/target RID, e.g. `win-x64` |
| CMake: Configure | Generate the build tree and IntelliSense information |
| CMake: Select Build Preset | Same RID (Release) |
| CMake: Build | Build the default targets, including the test executables |
| CMake: Select Test Preset | Same RID (Release) |
| CMake: Run Tests | Execute CTest, or use the Make test command |

The CMake Tools view also exposes the targets and project status. For native source navigation, ensure the C/C++ extension is enabled and configuration has succeeded. Use **C/C++: Change Configuration Provider** and select CMake Tools if IntelliSense is not receiving the active target's settings.

The PowerShell script's automatic CMake discovery does not configure VS Code. If the extension cannot find a compatible executable on PATH, run `make build-rnnoise` from the repository root to identify the working CMake installation. In VS Code **User Settings (JSON)**, set `cmake.cmakePath` to its full path and, if CTest is not found, `cmake.ctestPath` to the matching CTest executable. For example (replace both paths with the actual installation):

```json
{
    "cmake.cmakePath": "C:/path/to/cmake/bin/cmake.exe",
    "cmake.ctestPath": "C:/path/to/cmake/bin/ctest.exe"
}
```

Keep machine-specific paths in user settings, not in the tracked workspace settings. Alternatively, expose the compatible tool pair on PATH before starting VS Code. Inspect the CMake Tools output if configuration fails. See [CMake Tools documentation](https://github.com/microsoft/vscode-cmake-tools) and [C/C++ IntelliSense configuration](https://code.visualstudio.com/docs/cpp/configure-intellisense).

### Other CMake-compatible IDEs

CLion and other IDEs with CMake preset support can use the same native folder, prepared dependencies, and RID presets. Select the matching compiler, Release build, and test configurations. No IDE-specific build definition is required.

### Shared generator, testing, and staging rules

On Windows, the shared presets intentionally use Visual Studio generator architecture selection, not Ninja. If an IDE chooses Ninja or another incompatible generator, configure it to use the same Visual Studio generator as the command line (e.g. `Visual Studio 18 2026`), through its local settings or an appropriate ignored `CMakeUserPresets.json`. Do not change shared presets to fix one workstation. If using a differently named local configure preset, explicitly set `OPENWAVE_RNNOISE_RID` and `binaryDir` to the intended RID and build directory. The shared defaults derive these from the preset name. To stage with the script, the build must use the standard `build/<RID>/` location, Release configuration, and enabled native tests. Never reuse a CMake cache with a different generator: close the IDE build first and run `make clean-rnnoise rid=win-x64` (replace the RID as needed). This removes that RID's build and staged files but preserves the dependencies.

After building in any IDE, return to the repository root and run the matching native tests, then stage the validated library (Stage runs the tests again):

```bash
make test-rnnoise rid=win-x64
make stage-rnnoise rid=win-x64
dotnet build src/OpenWave.Desktop/OpenWave.Desktop.csproj -c Release
```

Replace `win-x64` with the selected RID. If GNU Make is not installed, use the corresponding PowerShell actions `-Action Test` and `-Action Stage` with `-Rid win-x64` (or the selected RID). The IDE build itself does not stage the native library for the desktop application. Run native operations sequentially and use the same generator and compatible toolchain in a shared build tree.

### Command-line development

The Makefile and PowerShell commands above require no IDE. The corresponding raw CMake/CTest commands (after preparation, using a compatible tool pair on PATH) are shown below for Windows x64. Substitute the intended RID on other platforms:

```bash
cd src/OpenWave.NativeRNNoise
cmake --list-presets
cmake --preset win-x64
cmake --build --preset win-x64 --parallel
ctest --preset win-x64 --verbose
```

The shared presets request Release using `OPENWAVE_RNNOISE_RELEASE_BUILD=ON`. Single-configuration generators set `CMAKE_BUILD_TYPE=Release`, while multi-config ones select Release via the build and test presets. Direct custom CMake configurations may disable the option and build Debug in a separate directory. Use ignored `CMakeUserPresets.json` for personal overrides. If a custom preset inherits a shared one under a different name, explicitly set its RID and binary directory (the shared defaults derive both from the preset name). If switching generators in a shared build directory, clean that RID first.

## Cache and staged files

Build and Stage validate the library before copying it and the upstream `COPYING` (as `RNNOISE-LICENSE.txt`) to `src/OpenWave.Desktop/Native/RNNoise/<RID>/`. The Desktop project copies the matching RID files at build/publish time. For universal macOS releases, stage both `osx-arm64` and `osx-x64`.

The project-local `src/OpenWave.NativeRNNoise/.cache/` contains the pinned `rnnoise-xiph-source/` checkout and verified `rnnoise_data-<SHA-256>.tar.gz`. `src/OpenWave.NativeRNNoise/build/<RID>/` contains the CMake cache, test logs, and build outputs. The native library is under the RID build directory in `artifacts/Release/`. Both generated directories are ignored by Git. Preparation downloads the pinned source and model files if they are not already cached.

## CPU optimization and automatic selection

Each RID uses one native library and one embedded model. CPU selection occurs within the native library without changing the managed audio pipeline, Native AOT packaging, or RNNoise C ABI. No manual CPU mode selection or additional SIMD-specific libraries are required.

| Target RID | Native neural-network implementation |
|---|---|
| `win-x64`, `linux-x64`, `osx-x64` | SSE2 baseline, with SSE4.1 or AVX2 + FMA selected at runtime |
| `win-arm64`, `linux-arm64`, `osx-arm64` | ARMv8-A NEON baseline, with no optional dot-product extension required |

On x64, RNNoise's runtime CPU dispatch (RTCD) selects the highest supported implementation when a denoising state is created. SSE2 is guaranteed by the x64 architecture. The SSE4.1 tier requires CPUID support for SSE3, SSSE3, and SSE4.1. The advanced tier requires AVX, AVX2, FMA, XSAVE, OSXSAVE, and XCR0 bits 1 and 2 (the OS must preserve both XMM and YMM register state). The selector checks the available CPUID leaves before reading them and never executes XGETBV without XSAVE and OSXSAVE. It also conservatively checks SSE4.2, MOVBE, POPCNT, F16C, BMI1, BMI2, and LZCNT because MSVC's AVX2 compiler mode can emit additional instructions. A missing feature results in a safe downgrade, including on VMs and translated environments.

Only the SSE4.1 and AVX2 neural implementation files receive specialized compiler flags. The dispatch table, CPU detection, and all other x64 sources remain baseline SSE2, and cross-ISA link-time optimization is disabled. On ARM64, NEON is part of the baseline architecture. The Windows MSVC overlay supplies RNNoise's expected NEON macro and header name. A compile-time guard rejects an incorrect target architecture, unexpected SIMD baseline, or scalar build. Do not add global `-march=native`, `/arch:AVX2`, fast-math, or other custom ISA flags to this portable build.

MSVC does not expose the GCC/Clang SSE2 macro on Windows x64, which can cause RNNoise to select scalar kernels. The CMake overlay explicitly enables the SSE2 baseline and builds the upstream higher-tier kernels. SIMD selection affects inference performance, not microphone processing order or suppression controls. Floating-point rounding can differ slightly across SIMD paths. Bit-identical audio and a specific CPU saving are not guaranteed. Benchmark with representative live microphone audio if measuring latency or CPU usage.

Reference: [Microsoft compiler ISA options](https://learn.microsoft.com/en-us/cpp/build/reference/arch-x64) and [MSVC ARM64 NEON intrinsics](https://learn.microsoft.com/en-us/cpp/intrinsics/arm64-intrinsics).

### MSVC ARM64 NEON compatibility

The pinned `src/vec_neon.h` contains four C-style casts of duplicated 32-bit vector loads to `int8x16_t`, rejected by MSVC on Windows ARM64 (`C2440`). The CMake overlay replaces those casts with the ACLE `vreinterpretq_s8_s32` intrinsic, preserving the register bits without changing the neural kernels, model, baseline NEON instruction set, or public API.

Only the `win-arm64` target using the Microsoft C compiler activates this compatibility step, regardless of the host CPU. CMake mirrors upstream `src/` and `include/` into `build/win-arm64/msvc-arm64-source/` and compiles from that copy, ensuring quoted includes and the SIMD guard use the corrected header. The original checkout in `.cache/` is not modified. The other five RIDs compile directly from it. The mirror is an ignored temporary build artifact, removed with the RID's build directory. Unchanged files are not rewritten on subsequent configurations.

The overlay checks that the four expected casts occur in the pinned header before writing the corrected copy. An unexpected count or expression causes configuration to fail explicitly instead of silently changing an unfamiliar upstream implementation or falling back to scalar kernels. When upgrading RNNoise, review `src/OpenWave.NativeRNNoise/cmake/MsvcArm64Compatibility.cmake` against the new `vec_neon.h` and remove the overlay if upstream already provides portable reinterpretations.

## Native build validation

The preparation script runs the CTest suite before copying the newly built library into the Desktop project's native directory. A failed test aborts preparation. No newly built library is staged. Existing staged files are not removed on failure, so do not publish using them after a failed preparation. The test programs stay in the build cache, not in the release package.

* `rnnoise_cpu_dispatch` (x64): tests synthetic CPUID/XCR0 feature combinations, including missing SSE4.1, missing AVX2/FMA, disabled OSXSAVE, missing saved register state, unavailable CPUID leaves, and additional AVX2 prerequisites. It also reports the real host-selected tier, from 0 (SSE2) through 2 (AVX2).
* `rnnoise_api_smoke` (all RIDs): links the actual built shared library, checks the 480-sample native API, initializes the embedded model, processes 32 deterministic PCM16-scale frames, checks finite samples and valid VAD probabilities, and releases the state. The signal must not remain all zero.

Run the native tests again without downloading or rebuilding:

```bash
ctest --test-dir src/OpenWave.NativeRNNoise/build/win-x64 -C Release --no-tests=error --verbose
```

For a true cross-build whose target cannot run on the build host, pass `-SkipRuntimeValidation` explicitly with Build or Rebuild. Stage and Test always run the tests. Compile-time checks still apply, but the runtime tests are skipped with a warning. Do not use this switch to bypass a failing native build or release validation. Execute the tests on a compatible runner before distributing that RID. On macOS, test the x64 slice on Intel hardware as well as under Rosetta where possible. Synthetic selector tests do not prove actual inference on older hardware. Exercise SSE2-only, SSE4.1-only, and AVX2-capable hosts/VMs as part of release compatibility testing.

To run just the selector regression test (x64 only) or the API smoke test:

```bash
ctest --test-dir src/OpenWave.NativeRNNoise/build/win-x64 -C Release -R '^rnnoise_cpu_dispatch$' --no-tests=error --verbose
ctest --test-dir src/OpenWave.NativeRNNoise/build/win-x64 -C Release -R '^rnnoise_api_smoke$' --no-tests=error --verbose
```

Replace `win-x64` in the path with the built RID. These commands require a previous successful CMake build for that RID, and the target must be executable on the host. For ARM64, only `rnnoise_api_smoke` is registered. The dispatch regression test reports the host-selected tier: 0 = SSE2, 1 = SSE4.1, 2 = AVX2 + FMA. A lower tier is expected when any prerequisite is missing. This is a compatibility safeguard, not a build failure.

Managed microphone tests are in `OpenWave.Tests` and can be run separately:

```bash
dotnet test OpenWave.P2P.Radio.slnx -c Release
```

## Troubleshooting

| Symptom | Action |
|---|---|
| CMake reports a source-directory mismatch | Run `make clean-rnnoise rid=<RID>` and configure/build again. Do not move configured CMake caches. |
| Model checksum mismatch | Delete the named model archive and rerun preparation. Do not bypass SHA-256 validation. |
| `cmake` or `ctest` not found / no usable installation | On Windows install C++ CMake tools for Windows or a compatible standalone CMake/CTest pair. On Linux/macOS install CMake 3.21+ and put the pair on PATH. See the reported candidate errors. VS 2026 requires CMake 4.2+. |
| Incompatible Windows generator | Unset `CMAKE_GENERATOR` if it selects a non-Visual-Studio generator. If the RID cache uses an incompatible generator, run `make clean-rnnoise rid=<RID>` and build again. |
| Missing compiler or wrong architecture | Install the target compiler/toolchain and use the matching RID. Check CMake configuration output. |
| MSVC ARM64 `vec_neon.h` C2440 or compatibility check failure | Confirm the pinned source and configure the `win-arm64` preset. Review the four expected expressions against the upstream header before updating the overlay. Rebuild rather than editing the cached checkout or disabling NEON. |
| macOS x64 execution fails on Apple Silicon | Verify Rosetta is installed and x64 executables can run. |
| CTest failure | Inspect verbose output and `Testing/Temporary/LastTest.log` under the RID build directory. Do not publish using a previously staged binary. |
| RNNoise unavailable in the desktop app | Confirm the matching library was staged, rebuild/publish the desktop app, and check the in-app diagnostic. See [Audio Implementation](AUDIO.md) and [Microphone Audio Processing](../MICROPHONE-AUDIO-PROCESSING.md). |

## Updating the pinned RNNoise revision

Paths in the review table below are relative to the upstream checkout or `src/OpenWave.NativeRNNoise/`, according to the component being reviewed. All shell examples run from the repository root unless a different directory is specified.

RNNoise is deliberately pinned to a reviewed source commit and the corresponding pretrained model archive SHA-256. Do not automatically advance either pin. The native CMake overlay and CPU selector must remain compatible with upstream.

### 1. Find and review an upstream candidate

The primary upstream repository is [Xiph.Org GitLab](https://gitlab.xiph.org/xiph/rnnoise). OpenWave P2P Radio builds from the [GitHub mirror](https://github.com/xiph/rnnoise), so the selected revision must be available there. Browse the mirror's commit history (using its default branch) or [tagged releases](https://github.com/xiph/rnnoise/releases).

From the repository root, run:

```bash
make check-rnnoise
```

Or run the script directly in Windows PowerShell (on Linux and macOS, use `pwsh -File` with the same script and action):

```powershell
.\.github\scripts\prepare-rnnoise.ps1 -Action Check
```

The Check action uses an isolated temporary bare Git clone of the upstream default branch and removes it on completion, including on failure. It needs Git and network access but does not require prepared dependencies, CMake, or a compiler. The RID is irrelevant. It reports the full pinned and candidate commits, default branch, both model checksums, whether the checksum changed, up to 30 upstream-only commits, and a changed-file summary. A warning indicates the pin is not an ancestor of the candidate. Investigate before upgrading. No output changes the pinned revision, model archive, prepared source checkout, build cache, or staged files. A new upstream commit is a review candidate, not an automatically approved upgrade.

For a more detailed manual review, first prepare dependencies if needed, then use the existing detached checkout from the repository root:

```bash
source_dir='src/OpenWave.NativeRNNoise/.cache/rnnoise-xiph-source'
git -C "$source_dir" fetch origin --tags
git -C "$source_dir" remote show origin
```

Use the actual default branch name reported by Git (for example `main`), not a hardcoded assumption. Replace the example branch if upstream changes it:

```bash
git -C "$source_dir" log --oneline HEAD..origin/main
git -C "$source_dir" rev-parse origin/main
git -C "$source_dir" show origin/main:model_version
```

These commands do not check out a different revision. Select a reviewed commit or tag (not necessarily the latest), then resolve it to its full SHA and read its exact model hash:

```bash
revision=$(git -C "$source_dir" rev-parse 'origin/main^{commit}')
# Or replace origin/main with the selected tag or commit SHA above.
git -C "$source_dir" show "${revision}:model_version"
git -C "$source_dir" diff HEAD "$revision" -- Makefile.am include/rnnoise.h src/x86 src/vec.h src/vec_avx.h src/vec_neon.h COPYING model_version README
```

### 2. Update the pins and review the integration

In [prepare-rnnoise.ps1](../../.github/scripts/prepare-rnnoise.ps1), set `$sourceRevision` to the selected full Git commit SHA and `$expectedModelHash` to the 64-character SHA-256 in that commit's `model_version`. These are two independent values. The model checksum can stay unchanged across source updates. The script downloads and verifies the matching archive from Xiph.Org and uses its regular pretrained weights. Do not substitute the optional little model or bypass verification. If upstream changes the model format or download process, review the preparation logic before changing the pins.

| Review area | What to check |
|---|---|
| `Makefile.am` and upstream source files | Required translation units and build definitions against the native project `CMakeLists.txt` |
| `include/rnnoise.h` | Native ABI and managed interoperability compatibility |
| Upstream `src/x86/x86cpu.c` and dispatch tables | CPU/OS detection and SIMD tier changes against `src/cpu_dispatch.c` and `.h` |
| SIMD kernels and headers | Compiler compatibility, per-file ISA flags, and baseline guards in `cmake/Simd.cmake`, `cmake/MsvcArm64Compatibility.cmake`, and `src/simd_guard.c` |
| `COPYING`, model, and upstream README | Code and model redistribution rights, notices, and model variant |
| Native and managed tests | New assumptions about API, model, and CPU features |

If upstream CPU/OS detection covers the safeguards used by OpenWave P2P Radio, consider retiring the local selector rather than retaining redundant code. Update [THIRD-PARTY-NOTICES.md](../../THIRD-PARTY-NOTICES.md) with the new revision, model checksum, and any license changes. Update the pinned upstream README link in this guide and the [Implementation Ownership Table](../../src/OpenWave.NativeRNNoise/README.md#implementation-ownership-and-provenance) as needed.

### 3. Clean, rebuild, and validate

Close running Desktop instances before replacing native libraries. From the repository root, remove the generated source/model cache, all existing native builds, and staged RID files when changing a pin, so old weights or DLLs cannot be reused (these directories are ignored by Git). The following cleanup script uses PowerShell:

```powershell
$generated = @('src/OpenWave.NativeRNNoise/.cache',
               'src/OpenWave.NativeRNNoise/build',
               'src/OpenWave.Desktop/Native/RNNoise')
foreach ($path in $generated) {
    if (Test-Path -LiteralPath $path) {
        Remove-Item -LiteralPath $path -Recurse -Force
    }
}
```

Build and test using the new pins:

```bash
make build-rnnoise
make test-rnnoise
dotnet clean src/OpenWave.Desktop/OpenWave.Desktop.csproj -c Release
dotnet build OpenWave.P2P.Radio.slnx -c Release
dotnet test OpenWave.P2P.Radio.slnx -c Release
```

Run native tests on all six target RIDs on compatible hosts, including older x64 CPUs/VMs where possible, plus representative audio and performance checks. Validate the Native AOT release workflow in artifacts-only mode before publishing. Synthetic detection tests cannot replace real audio inference or validation on representative target hardware. Commit the pin and corresponding integration/documentation changes only after review and validation.
