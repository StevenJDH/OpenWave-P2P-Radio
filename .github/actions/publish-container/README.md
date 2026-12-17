# publish-container

Publish a Linux amd64/arm64 GHCR image with the established release-mode tags.

## Inputs

| Input | Default | Description |
|---|---|---|
| `image` | Required | Fully qualified GHCR image name without tag. |
| `dockerfile` | Required | Dockerfile path. |
| `context` | `.` | Docker build context. |
| `version` | Required | Release version for version tag. |
| `release-mode` | Required | `artifacts-only`, `preview-release`, or `stable-release`. |
| `registry-token` | Required | Caller-provided GHCR token with packages: write. |
| `registry-username` | Empty | GHCR username, defaulting to the repository owner. |
| `build-args` | Empty | Newline-separated Docker build arguments. |
| `architecture-aliases` | `true` | Publish verified -amd64 and -arm64 aliases. |

## Outputs

- `digest`: Immutable published image index digest.
- `tags`: Newline-separated base image tags.

## Usage

```yaml
- uses: ./.github/actions/publish-container
  with:
    image: <value>
    dockerfile: <value>
    version: <value>
    release-mode: <value>
    registry-token: <value>
```

Requires a Linux runner. The caller must grant `packages: write` and `contents: read` as appropriate. The action pushes images in all three modes, including artifacts-only (branch and branch-SHA tags). Preview tags have a `-preview` suffix, but stable tags are unsuffixed. Architecture aliases append `-amd64` or `-arm64` after the base tag. The action uses immutable child digests, not moving tags. It requires trusted workflow inputs and GHCR credentials, and does not stage project binaries or download artifacts. Its scope is intentionally limited to GHCR and the two supported Linux architectures.

## Implementation

The action invokes `tag-docker-architectures.sh` and `validate-container-inputs.sh` through `github.action_path`. These scripts use the inputs supplied by the composite action. The workflow interface is defined in `action.yml`.
