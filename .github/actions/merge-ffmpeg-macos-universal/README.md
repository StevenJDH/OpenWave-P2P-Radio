# merge-ffmpeg-macos-universal

Merge verified thin macOS FFmpeg runtimes into a universal runtime for OpenWave P2P Radio.

## Inputs

| Input | Default | Description |
|---|---|---|
| `arm64-directory` | Required | ARM64 FFmpeg runtime directory. |
| `x64-directory` | Required | x64 FFmpeg runtime directory. |
| `output-directory` | Required | New or empty destination directory. |

## Usage

```yaml
- uses: ./.github/actions/merge-ffmpeg-macos-universal
  with:
    arm64-directory: artifacts/ffmpeg/osx-arm64/Native/FFmpeg
    x64-directory: artifacts/ffmpeg/osx-x64/Native/FFmpeg
    output-directory: publish/macos-universal/FFmpeg
```

Requires macOS. The inputs must be verified thin runtimes. See [Building FFmpeg](../../../docs/technical/FFMPEG-BUILD.md#macos-universal-runtime) for local usage and the runtime layout.

## Implementation

The action invokes `merge-ffmpeg-macos-universal.sh`, which calls the shell implementation of [merge-macos-universal](../merge-macos-universal/README.md) directly. The same script supports local execution without GitHub Actions.
