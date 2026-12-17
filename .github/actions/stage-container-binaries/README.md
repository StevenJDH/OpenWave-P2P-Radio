# stage-container-binaries

Stage and validate Linux x64 and ARM64 Native AOT release archives for Docker.

## Inputs

| Input | Default | Description |
|---|---|---|
| `artifact-directory` | Required | Downloaded artifact parent directory. |
| `artifact-prefix` | Required | Artifact folder prefix preceding the RID, for example `myapp-`. |
| `executable-name` | Required | Linux executable filename. |
| `version` | Required | Release version used in archive filenames. |
| `output-directory` | Required | New or empty directory containing amd64 and arm64 folders. |

## Usage

```yaml
- uses: ./.github/actions/stage-container-binaries
  with:
    artifact-directory: <value>
    artifact-prefix: <value>
    executable-name: <value>
    version: <value>
    output-directory: <value>
```

Requires Linux, `tar`, `readelf`, and `file`. The action expects `<artifact-directory>/<artifact-prefix><rid>/<executable-name>-<version>-<rid>.tar.gz` from trusted build jobs. It preserves the complete archive contents and executable mode. An existing nonempty destination is rejected. Project-specific runtime validation (for example, FFmpeg) belongs in a subsequent caller step.

## Implementation

The action invokes `stage-container-binaries.sh` through `github.action_path`. The script uses the inputs supplied by the composite action. The workflow interface is defined in `action.yml`.
