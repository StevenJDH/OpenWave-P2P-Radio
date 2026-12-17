#!/usr/bin/env bash

# This file is part of OpenWave P2P Radio <https://github.com/StevenJDH/OpenWave-P2P-Radio>.
# Copyright (C) 2026-2027 Steven Jenkins De Haro.
#
# OpenWave P2P Radio is free software: you can redistribute it and/or modify
# it under the terms of the GNU General Public License as published by
# the Free Software Foundation, either version 3 of the License, or
# (at your option) any later version.
#
# OpenWave P2P Radio is distributed in the hope that it will be useful,
# but WITHOUT ANY WARRANTY; without even the implied warranty of
# MERCHANTABILITY or FITNESS FOR A PARTICULAR PURPOSE.  See the
# GNU General Public License for more details.
#
# You should have received a copy of the GNU General Public License
# along with OpenWave P2P Radio.  If not, see <http://www.gnu.org/licenses/>.

# Merge verified thin FFmpeg runtime directories without involving application binaries.
# Usage: bash merge-ffmpeg-macos-universal.sh <arm64-runtime> <x64-runtime> <output-runtime>
set -euo pipefail

if [[ "$#" -ne 3 || -z "$1" || -z "$2" || -z "$3" ]]; then
    echo 'Usage: merge-ffmpeg-macos-universal.sh <arm64-runtime> <x64-runtime> <output-runtime>' >&2
    exit 1
fi

ARM_DIR="$(cd "$1" && pwd -P)"
X64_DIR="$(cd "$2" && pwd -P)"
OUTPUT_DIR="$3"

for input in "$ARM_DIR" "$X64_DIR"; do
    test -s "$input/BUILD-CONFIG.txt"
    test -x "$input/openwave-ffmpeg"
    for notice in FFMPEG-LICENSE.txt LAME-LICENSE.txt SOURCE.txt; do
        test -s "$input/licenses/$notice"
    done
done

grep -qx 'RID: osx-arm64' "$ARM_DIR/BUILD-CONFIG.txt"
grep -qx 'RID: osx-x64' "$X64_DIR/BUILD-CONFIG.txt"
test "$(lipo -archs "$ARM_DIR/openwave-ffmpeg")" = arm64
test "$(lipo -archs "$X64_DIR/openwave-ffmpeg")" = x86_64

for notice in FFMPEG-LICENSE.txt LAME-LICENSE.txt SOURCE.txt; do
    cmp "$ARM_DIR/licenses/$notice" "$X64_DIR/licenses/$notice"
done

script_dir="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd -P)"
INPUT_ARM64_DIRECTORY="$ARM_DIR" \
    INPUT_X64_DIRECTORY="$X64_DIR" \
    INPUT_OUTPUT_DIRECTORY="$OUTPUT_DIR" \
    INPUT_EXECUTABLE_NAME=openwave-ffmpeg \
    INPUT_REMOVE_DEBUG_SYMBOLS=true \
    bash "$script_dir/../merge-macos-universal/merge-macos-universal.sh"

lipo "$OUTPUT_DIR/openwave-ffmpeg" -verify_arch arm64 x86_64
chmod +x "$OUTPUT_DIR/openwave-ffmpeg"
mv "$OUTPUT_DIR/BUILD-CONFIG.txt" "$OUTPUT_DIR/BUILD-CONFIG-osx-arm64.txt"
cp "$X64_DIR/BUILD-CONFIG.txt" "$OUTPUT_DIR/BUILD-CONFIG-osx-x64.txt"
printf '%s\n' 'macOS universal FFmpeg (arm64 and x86_64).' \
    'The per-RID build records identify the original thin executables, before merging and signing.' \
    'Both macOS configurations are included in the matching FFmpeg corresponding-source asset.' \
    > "$OUTPUT_DIR/BUILD-CONFIG.txt"
