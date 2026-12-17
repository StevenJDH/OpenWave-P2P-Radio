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

set -euo pipefail
export LC_ALL=C

# MSYS2 must pass FFmpeg's pipe protocol literally to the native executable.
export MSYS2_ARG_CONV_EXCL='pipe:;/DEPENDENTS'

# Use only the isolated MSYS utilities selected by the PowerShell driver.
if [[ -n ${OPENWAVE_DUMPBIN:-} ]]; then
    export PATH=/usr/bin
fi

fail() {
    printf 'FFmpeg smoke test: %s\n' "$*" >&2
    exit 1
}

usage() {
    echo 'Usage: bash .github/scripts/test-ffmpeg.sh /path/to/openwave-ffmpeg[.exe] RID [--functional-only]'
}

check_machine() {
    local machine
    machine=$(file -b "$ffmpeg" | tr '[:upper:]' '[:lower:]')
    case "$rid" in
        win-x64) [[ $machine == *pe32+* && $machine == *x86-64* ]] ;;
        win-arm64) [[ $machine == *pe32+* && $machine == *aarch64* || $machine == *pe32+* && $machine == *arm64* ]] ;;
        linux-x64) [[ $machine == *elf* && $machine == *x86-64* ]] ;;
        linux-arm64) [[ $machine == *elf* && $machine == *aarch64* ]] ;;
        osx-x64) [[ $(lipo -archs "$ffmpeg") == x86_64 ]] ;;
        osx-arm64) [[ $(lipo -archs "$ffmpeg") == arm64 ]] ;;
        *) fail "Unsupported RID: $rid" ;;
    esac || fail "Executable architecture does not match $rid: $machine"
}

check_windows_dependencies() {
    local imports dependency
    [[ -n ${OPENWAVE_DUMPBIN:-} ]] || fail 'Set OPENWAVE_DUMPBIN to the MSVC dumpbin executable.'
    imports=$("$OPENWAVE_DUMPBIN" /DEPENDENTS "$ffmpeg" | tr -d '\r')
    printf '%s\n' "$imports" | grep -Ei '^[[:space:]]+[[:alnum:]_.-]+\.dll[[:space:]]*$' >/dev/null || fail 'No PE imports found.'
    while IFS= read -r dependency; do
        case "$dependency" in
            kernel32.dll|kernelbase.dll|ntdll.dll|msvcrt.dll|ucrtbase.dll|api-ms-win-*|ext-ms-win-*|\
            advapi32.dll|bcrypt.dll|crypt32.dll|ole32.dll|oleaut32.dll|psapi.dll|shell32.dll|\
            user32.dll|gdi32.dll|ws2_32.dll|secur32.dll|version.dll|winmm.dll|shlwapi.dll|normaliz.dll) ;;
            *) fail "Unexpected Windows DLL dependency: $dependency" ;;
        esac
    done < <(printf '%s\n' "$imports" | awk 'tolower($0) ~ /^[[:space:]]+[[:alnum:]_.-]+\.dll[[:space:]]*$/ {print tolower($1)}')
}

check_linux_dependencies() {
    local dependencies dependency
    dependencies=$(ldd "$ffmpeg")
    printf '%s\n' "$dependencies"
    [[ $dependencies != *'not found'* ]] || fail 'Unresolved Linux shared library.'
    while IFS= read -r dependency; do
        case "$dependency" in
            linux-vdso.so.*|ld-linux*|/lib*/ld-linux*|libc.so.*|libm.so.*|libpthread.so.*|libdl.so.*|librt.so.*|libgcc_s.so.*) ;;
            *) fail "Unexpected Linux shared library: $dependency" ;;
        esac
    done < <(printf '%s\n' "$dependencies" | awk 'NF {print $1}')
}

check_macos_dependencies() {
    local dependencies dependency
    dependencies=$(otool -L "$ffmpeg")
    printf '%s\n' "$dependencies"
    while IFS= read -r dependency; do
        case "$dependency" in
            /usr/lib/*|/System/Library/*) ;;
            *) fail "Unexpected macOS shared library: $dependency" ;;
        esac
    done < <(printf '%s\n' "$dependencies" | awk 'NR > 1 {print $1}')
}

check_dependencies() {
    case "$rid" in
        win-*) check_windows_dependencies ;;
        linux-*) check_linux_dependencies ;;
        osx-*) check_macos_dependencies ;;
    esac
}

check_configuration() {
    local configuration
    configuration=$("$ffmpeg" -version)
    printf '%s\n' "$configuration"
    [[ $configuration == *--enable-libmp3lame* && $configuration == *--disable-network* ]] || fail 'Missing required build options.'
    local license
    license=$("$ffmpeg" -L 2>&1)
    [[ $license == *'Lesser General Public License'* ]] || fail 'Expected an LGPL FFmpeg build.'
    local encoders decoders protocols
    encoders=$("$ffmpeg" -hide_banner -encoders 2>&1)
    decoders=$("$ffmpeg" -hide_banner -decoders 2>&1)
    protocols=$("$ffmpeg" -hide_banner -protocols 2>&1 | tr -d '\r')

    if grep -Eq '^ V[^ ]* +[^= ]' <<< "$encoders"; then
        fail 'Unexpected video encoder.'
    fi

    if grep -Eq '^ V[^ ]* +[^= ]' <<< "$decoders"; then
        fail 'Unexpected video decoder.'
    fi

    if awk '/^  / && $1 !~ /^(file|pipe|fd)$/ { bad=1 } END { exit !bad }' <<< "$protocols"; then
        fail 'Unexpected enabled protocol.'
    fi
}

run() {
    "$ffmpeg" -hide_banner -loglevel error -nostdin "$@"
}

check_decode() {
    local source=$1 bytes
    # Same command as AudioFileReader; exact output length varies with codec priming.
    run -i "$source" -f s16le -ac 1 -ar 48000 pipe:1 > decoded.pcm
    bytes=$(wc -c < decoded.pcm)
    (( bytes >= 180000 && bytes <= 210000 && bytes % 2 == 0 )) || fail "Unexpected decoded PCM length for $source: $bytes"
}

check_metadata() {
    local source=$1
    # Same command as AudioTrackMetadataReader; verify the mapped global tags.
    run -i "$source" -map_metadata 0 -f ffmetadata pipe:1 > tags.txt
    # Native Windows stdout may use CRLF; normalize line endings only.
    tr -d '\r' < tags.txt > normalized-tags.txt
    grep -Fxi 'title=OpenWave smoke test' normalized-tags.txt >/dev/null || fail "Missing title in $source"
    grep -Fxi 'artist=Smoke artist' normalized-tags.txt >/dev/null || fail "Missing artist in $source"
    grep -Fxi 'album=Smoke album' normalized-tags.txt >/dev/null || fail "Missing album in $source"
    if [[ $source != *.wav ]]; then
        grep -Fxi 'album_artist=Smoke album artist' normalized-tags.txt >/dev/null || fail "Missing album artist in $source"
    fi
}

record() {
    local output=$1
    shift
    # Feed the production recording input format through stdin, not an external codec.
    run -n -f s16le -ar 48000 -ac 1 -i pipe:0 "$@" "$output" < mono.pcm
    test -s "$output" || fail "Empty recording: $output"
    check_decode "$output"
}

check_recording_qualities() {
    local rate level
    for rate in 96 128 160 192 256 320; do
        record "mp3-$rate.mp3" -c:a libmp3lame -b:a "${rate}k" -f mp3
    done
    for level in 0 5 8; do
        record "flac-$level.flac" -c:a flac -compression_level "$level" -f flac
        cmp mono.pcm decoded.pcm || fail "FLAC level $level changed PCM samples."
    done
    record pcm16.wav -c:a pcm_s16le -rf64 auto -f wav
    cmp mono.pcm decoded.pcm || fail '16-bit WAV changed PCM samples.'
    record pcm24.wav -c:a pcm_s24le -rf64 auto -f wav
    cmp mono.pcm decoded.pcm || fail '24-bit WAV changed PCM samples.'
    record forced-rf64.wav -c:a pcm_s16le -rf64 always -f wav
    cmp mono.pcm decoded.pcm || fail 'RF64 changed PCM samples.'
    [[ $(od -An -tx1 -N4 forced-rf64.wav | tr -d ' \n') == 52463634 ]] || fail 'Missing RF64 header.'
}

check_m4a_recording() {
    local rate partial final
    for rate in 64 96 128 160 192; do
        partial="partial-$rate.m4a"
        final="final-$rate.m4a"

        record "$partial" -c:a aac -b:a "${rate}k" -movflags +empty_moov+default_base_moof -frag_duration 1000000 -f ipod
        run -n -i "$partial" -map 0:a:0 -c:a copy -movflags +faststart -f ipod "$final"
        check_decode "$final"
    done
}

check_input_formats() {
    local source
    # Generate independent input fixtures from stereo 44.1 kHz PCM to exercise downmixing/resampling.
    local tags=(-metadata 'title=OpenWave smoke test' -metadata 'artist=Smoke artist' -metadata 'album=Smoke album' -metadata 'album_artist=Smoke album artist')
    local input=(-f s16le -ar 44100 -ac 2 -i stereo.pcm)
    run "${input[@]}" "${tags[@]}" -c:a libmp3lame -b:a 128k -f mp3 'input song.mp3'
    run "${input[@]}" "${tags[@]}" -c:a aac -b:a 128k -f ipod 'input song.m4a'
    run "${input[@]}" "${tags[@]}" -c:a alac -f ipod 'input alac.m4a'
    run "${input[@]}" "${tags[@]}" -c:a pcm_s24le -f wav 'input song.wav'
    run "${input[@]}" "${tags[@]}" -c:a flac -f flac 'input song.flac'
    for source in 'input song.mp3' 'input song.m4a' 'input alac.m4a' 'input song.wav' 'input song.flac'; do
        check_decode "$source"
        check_metadata "$source"
    done
}

main() {
    if [[ ${1:-} == --help || ${1:-} == -h ]]; then
        usage
        return
    fi

    [[ $# -ge 2 && $# -le 3 ]] || fail 'Expected executable path and RID.'
    [[ $# -eq 2 || ${3:-} == --functional-only ]] || fail 'Unknown option.'
    rid=$2

    # Resolve before entering the temporary test directory.
    ffmpeg=$(cd "$(dirname "$1")" && pwd -P)/$(basename "$1")
    [[ -f $ffmpeg && -x $ffmpeg ]] || fail "Executable not found or not executable: $ffmpeg"
    check_machine

    if [[ ${3:-} != --functional-only ]]; then
        check_dependencies
        check_configuration
    fi

    work=$(mktemp -d /tmp/openwave-ffmpeg-test.XXXXXXXX)
    trap 'rm -rf -- "$work"' EXIT
    cd "$work"

    # Nonzero, deterministic, signed 16-bit little-endian samples. Two seconds each.
    awk 'BEGIN { for (i=0;i<96000;i++) printf "%c%c", 1, (int(i/48)%2 ? 240 : 16) }' > mono.pcm
    awk 'BEGIN { for (i=0;i<88200;i++) printf "%c%c%c%c", 1, (int(i/44)%2 ? 240 : 16), 1, (int(i/55)%2 ? 248 : 8) }' > stereo.pcm
    [[ $(wc -c < mono.pcm) -eq 192000 && $(wc -c < stereo.pcm) -eq 352800 ]] || fail 'PCM fixture generation failed.'
    check_input_formats
    check_recording_qualities
    check_m4a_recording

    printf 'not an audio file' > invalid.mp3
    if run -i invalid.mp3 -f s16le -ac 1 -ar 48000 pipe:1 > decoded.pcm 2> invalid-error.txt; then
        fail 'Invalid MP3 unexpectedly decoded successfully.'
    fi
    printf 'FFmpeg functional smoke tests passed for %s.\n' "$rid"
}

main "$@"
