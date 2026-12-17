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

[[ "$INPUT_IMAGE" =~ ^ghcr\.io/[A-Za-z0-9._/-]+$ ]] || {
  report_error 'Expected a GHCR image name without tag.'
  exit 1
}
[[ -f "$INPUT_DOCKERFILE" ]] || {
  report_error 'Missing Dockerfile.'
  exit 1
}
[[ -d "$INPUT_CONTEXT" ]] || {
  report_error 'Missing local Docker context.'
  exit 1
}

case "$INPUT_RELEASE_MODE" in
  artifacts-only|preview-release|stable-release)
    ;;
  *)
    report_error 'Invalid release mode.'
    exit 1
    ;;
esac

[[ "$INPUT_VERSION" =~ ^[A-Za-z0-9_][A-Za-z0-9_.-]{0,113}$ ]] || {
  report_error 'Invalid release version for Docker tag.'
  exit 1
}
[[ "$INPUT_ARCHITECTURE_ALIASES" == true || "$INPUT_ARCHITECTURE_ALIASES" == false ]] || {
  report_error 'Invalid architecture-aliases value.'
  exit 1
}
