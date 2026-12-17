# This file is part of GitHub-Actions <https://github.com/StevenJDH/GitHub-Actions>.
# Copyright (C) 2026-2027 Steven Jenkins De Haro.
#
# GitHub-Actions is free software: you can redistribute it and/or modify
# it under the terms of the GNU General Public License as published by
# the Free Software Foundation, either version 3 of the License, or
# (at your option) any later version.
#
# GitHub-Actions is distributed in the hope that it will be useful,
# but WITHOUT ANY WARRANTY; without even the implied warranty of
# MERCHANTABILITY or FITNESS FOR A PARTICULAR PURPOSE.  See the
# GNU General Public License for more details.
#
# You should have received a copy of the GNU General Public License
# along with GitHub-Actions.  If not, see <https://www.gnu.org/licenses/>.

# Derived from OpenWave's tag-docker-architectures.sh.
set -Eeuo pipefail

report_error() {
  local message="$*"
  message="${message//%/%25}"
  message="${message//$'\r'/%0D}"
  message="${message//$'\n'/%0A}"
  printf '::error::%s\n' "$message" >&2
}

# Preserve the original exit status and native diagnostics on unexpected failures.
report_command_failure() {
  local status="$1" line="$2"

  # A failed command substitution is reported by its parent assignment.
  if (( BASH_SUBSHELL == 0 )); then
    report_error "Command failed at line $line (exit code $status). See preceding output for details."
  fi
}

trap 'report_command_failure "$?" "$LINENO"' ERR

fail() {
  report_error "$*"
  exit 1
}

[[ "$#" -eq 2 ]] || fail 'Expected index digest and newline-separated tags.'
index_digest="$1"
[[ "$index_digest" =~ ^sha256:[a-f0-9]{64}$ ]] || fail 'Missing or invalid published image index digest.'

repository=""
base_tags=()

while IFS= read -r reference; do
  [[ -n "$reference" ]] || continue
  [[ "$reference" =~ ^(ghcr\.io/[a-z0-9._/-]+):([A-Za-z0-9_][A-Za-z0-9_.-]{0,127})$ ]] || fail "Invalid GHCR image tag: $reference"
  image="${BASH_REMATCH[1]}"
  tag="${BASH_REMATCH[2]}"
  [[ -n "$repository" ]] || repository="$image"

  [[ "$image" == "$repository" ]] || fail 'Expected tags for a single GHCR repository.'
  [[ "$tag" != *-amd64 && "$tag" != *-arm64 ]] || fail "Reserved architecture suffix: $tag"
  (( ${#tag} <= 122 )) || fail 'Architecture suffix would exceed tag limit.'
  base_tags+=("$reference")
done <<< "$2"
[[ -n "$repository" ]] || fail 'No image tags supplied by Docker metadata.'

# Inspect the immutable build digest, not a moving release tag.
index_json="$(docker buildx imagetools inspect --raw "${repository}@${index_digest}")"

platform_digest() {
  jq -er --arg arch "$1" '
    [.manifests[] | select(.platform.os == "linux" and .platform.architecture == $arch)]
    | if length != 1 then error("Expected one linux/" + $arch + " manifest") else .[0] end
    | if .mediaType != "application/vnd.oci.image.manifest.v1+json"
          and .mediaType != "application/vnd.docker.distribution.manifest.v2+json"
      then error("Expected a direct image manifest for linux/" + $arch) else .digest end
    | select(type == "string" and test("^sha256:[a-f0-9]{64}$"))
  ' <<< "$index_json"
}

# Validate both platform manifests before creating any aliases.
amd64_digest="$(platform_digest amd64)" || fail 'Invalid linux/amd64 manifest.'
arm64_digest="$(platform_digest arm64)" || fail 'Invalid linux/arm64 manifest.'
[[ "$amd64_digest" != "$arm64_digest" ]] || fail 'Both architectures reference the same image manifest.'

publish_aliases() {
  local arch="$1" digest="$2" reference alias actual
  local tag_args=()
  local aliases=()

  for reference in "${base_tags[@]}"; do
    alias="${reference}-${arch}"
    aliases+=("$alias")
    tag_args+=(--tag "$alias")
  done

  # Retain the direct child manifest instead of creating another index.
  docker buildx imagetools create --prefer-index=false "${tag_args[@]}" "${repository}@${digest}"

  for alias in "${aliases[@]}"; do
    actual="$(docker buildx imagetools inspect --format '{{json .Manifest.Digest}}' "$alias" | jq -er '.')"
    [[ "$actual" == "$digest" ]] || fail "Architecture tag $alias resolved to $actual, expected $digest."
    echo "Verified linux/$arch tag: $alias -> $digest"
  done
}

publish_aliases amd64 "$amd64_digest"
publish_aliases arm64 "$arm64_digest"
