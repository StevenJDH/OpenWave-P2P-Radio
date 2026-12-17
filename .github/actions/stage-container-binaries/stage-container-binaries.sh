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

set -Eeuo pipefail
export LC_ALL=C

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

name="$INPUT_EXECUTABLE_NAME"
version="$INPUT_VERSION"
prefix="$INPUT_ARTIFACT_PREFIX"

for value in "$name" "$version"; do
  [[ "$value" =~ ^[a-zA-Z0-9][a-zA-Z0-9._-]*$ ]] || fail 'Invalid executable name or version.'
done
[[ "$prefix" =~ ^[a-zA-Z0-9._-]+$ && "$prefix" != . && "$prefix" != .. ]] || fail 'Invalid artifact prefix.'

artifacts="$(cd "$INPUT_ARTIFACT_DIRECTORY" && pwd -P)"
[[ -n "$INPUT_OUTPUT_DIRECTORY" && ! -L "$INPUT_OUTPUT_DIRECTORY" ]] || fail 'Invalid output directory.'
base="$(basename "$INPUT_OUTPUT_DIRECTORY")"
[[ "$base" != . && "$base" != .. && "$base" != / ]] || fail 'Invalid output directory.'
mkdir -p "$(dirname "$INPUT_OUTPUT_DIRECTORY")"
output="$(cd "$(dirname "$INPUT_OUTPUT_DIRECTORY")" && pwd -P)/$base"
case "$output/" in
  "$artifacts/"*)
    fail 'Output overlaps artifact input.'
    ;;
esac
case "$artifacts/" in
  "$output/"*)
    fail 'Output overlaps artifact input.'
    ;;
esac
[[ ! -e "$output" || ( -d "$output" && -z "$(ls -A "$output")" ) ]] || fail 'Output directory must be absent or empty.'

stage="$(mktemp -d "$(dirname "$output")/.container-stage.XXXXXX")"
trap 'rm -rf "$stage"' EXIT

for rid in linux-x64 linux-arm64; do
  case "$rid" in
    linux-x64)
      arch=amd64
      machine='Advanced Micro Devices X86-64'
      ;;
    linux-arm64)
      arch=arm64
      machine=AArch64
      ;;
  esac

  archive="$artifacts/$prefix$rid/$name-$version-$rid.tar.gz"
  [[ -f "$archive" ]] || fail "Missing archive: $archive"
  mkdir "$stage/$arch"
  # The archive is produced by a trusted caller's build job, not arbitrary downloads.
  tar -xzf "$archive" -C "$stage/$arch" --no-same-owner --no-same-permissions

  binary="$stage/$arch/$name"
  [[ -f "$binary" && ! -L "$binary" ]] || fail "Missing executable: $binary"
  actual="$(readelf -h "$binary" | sed -n 's/^[[:space:]]*Machine:[[:space:]]*//p')"
  [[ "$actual" == "$machine" ]] || fail "Unexpected ELF architecture: $binary ($actual, expected $machine)"

  chmod +x "$binary"
  file "$binary"
done

# Publish the staging directory only after both architecture checks pass.
if [[ -d "$output" ]]; then
  rmdir "$output"
fi
mv "$stage" "$output"
echo "Staged both Linux architectures in $output"
