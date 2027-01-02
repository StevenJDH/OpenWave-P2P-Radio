# Build and Release Workflow

The build workflow runs on Windows, Linux, and macOS for main-branch pushes, pull requests, and manual dispatch. The separate Native AOT release workflow runs manually and produces all application packages for six RIDs. Artifacts have a one-day retention period. All release modes publish Caster, Relay, and Discovery container images. See [Container Tags](../CONTAINER-LOCAL-TESTING.md#image-tags) for the public tag convention.

## Running the workflow

Open GitHub Actions, select the release workflow, and choose Run workflow.

| Input | Default | Use |
|---|---|---|
| `release_mode` | `artifacts-only` | Always publish artifacts and GHCR images and optionally create a stable or preview GitHub Release |
| `version` | empty | Use project versions, or override with a four-part version such as `0.1.1.26111` |
| `release_notes_file` | empty | Override the Markdown notes file relative to the repository root |

With `release_mode: artifacts-only`, the workflow creates no GitHub Release or Git tag. Native AOT packages are still uploaded under Actions → workflow run → Artifacts, with a 1-day retention period. In all three modes, all three GHCR images are published using the tags in [The Container Guide](../CONTAINER-LOCAL-TESTING.md#image-tags).

## Versioned release notes

The release job looks for `.github/release-notes/<version>.md`. For example, a resolved version `0.1.0.26111` uses `.github/release-notes/0.1.0.26111.md` and Git tag `0.1.0.26111`. A specified `release_notes_file` takes priority. If neither is available, GitHub generates release notes automatically. An explicitly provided file path must exist, or publishing fails.

The release notes typically have sections for Highlights, Fixes, Known issues, and Notes. The workflow refuses to overwrite an existing GitHub Release. A stable release can be marked Latest. A prerelease is never marked Latest.

The optional fourth version component sets `AssemblyVersion`/`FileVersion` without making the NuGet `Version` a four-part version. The default version is set in `Directory.Build.props` and can be bumped deliberately with each release.

## Native AOT matrix

| Operating system | Native builds | Platform ZIPs |
|---|---|---|
| Windows | `win-x64`, `win-arm64` | One per architecture |
| Linux | `linux-x64`, `linux-arm64` | One per architecture |
| macOS | `osx-x64`, `osx-arm64` | One universal ZIP (`macos-universal`) |

All three release modes upload five packages named `openwave-<version>-<platform>.zip` to GitHub Actions. Each ZIP contains `Caster`, `Relay`, and `Discovery` folders. Windows and Linux packages also include the `OpenWave P2P Radio` folder, while the macOS package contains the universal DMG at the root of the ZIP. Stable and preview [GitHub Releases](https://github.com/StevenJDH/OpenWave-P2P-Radio/releases) publish the same ZIPs without repackaging. FFmpeg is built and smoke-tested on the same runners as RNNoise. The `macos-latest` Apple Silicon job builds and tests ARM64 and Intel (via Rosetta), then uses the `merge-ffmpeg-macos-universal` composite action to produce a shared universal runtime before signing. A separate aggregation job combines six verified RID source inputs into one `openwave-ffmpeg-source-<version>.tar.gz` asset, including in artifacts-only mode. Identical source files are stored once, while architecture-specific files and build records are retained separately. `SHA256SUMS.txt` lists the checksums for the five ZIPs and the separate FFmpeg source archive. Source assets are retained for every distributed version. Native AOT requires the SDK, native compilers, and platform-compatible native dependencies. Linux prerequisites include native AOT and FFmpeg build utilities. Some runner architectures may require compatible GitHub plan entitlements.

The .NET 10 `global.json` selects Microsoft.Testing.Platform. Its settings and the `src/OpenWave.Tests/` path are respected by both workflows.

## macOS bundle and application icons

Windows embeds `src/OpenWave.Desktop/Assets/OpenWave.ico` through `ApplicationIcon`. The desktop application embeds the PNG logo as an Avalonia resource for the masthead and window icon. The macOS package uses `src/OpenWave.Desktop/Assets/OpenWave.icns`. The release workflow combines the two thin builds into a universal application bundle, including all Mach-O native components. The bundle identifier is `io.github.stevenjdh.openwave-p2p-radio`, and `Info.plist` contains the URL scheme and microphone permission description.

```text
OpenWave P2P Radio.app/
  Contents/
    Info.plist
    macOS/openwave-p2p-radio
    Helpers/openwave-ffmpeg
    Resources/OpenWave.icns
    Resources/FFmpeg/
    Resources/LICENSE
```

The workflow verifies universal architectures, signs the nested helper before signing the bundle, verifies signatures, and creates the DMG with bundle metadata preserved. Ad-hoc signing does not provide Developer ID signing or notarization. Windows PE icons do not provide Authenticode signing. Linux releases are archives.

## Container publication

Each container job extracts its application folder from both Linux ZIPs and checks the executable architecture. The Caster job calls `verify-ffmpeg-runtime` separately for Linux x64 and ARM64 before invoking `publish-container`. The latter checks the Dockerfile and builds the images. See [FFmpeg Runtime Verification](FFMPEG-BUILD.md#runtime-verification) for the shared validation logic.

The local `publish-container` action publishes a multi-platform index and creates architecture-specific aliases from its immutable digest. The alias script checks both manifest digests without duplicating layers. A publishing failure does not roll back tags already pushed. Reserve branch names ending in `-amd64` or `-arm64` for architecture aliases. Do not remove untagged manifests referenced by retained indexes. Release tags are the unsuffixed resolved version, while preview container tags include `-preview`. Stable and preview releases require distinct Git tags.

[Building FFmpeg](FFMPEG-BUILD.md) describes source preparation and corresponding-source assembly. [Validation](VALIDATION.md) consolidates the release smoke tests, native architecture checks, and outstanding release requirements. Release status should distinguish executed checks from planned ones and avoid production claims without hardware, security, and deployment validation.
