# syntax=docker/dockerfile:1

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

# Use the exact prebuilt Caster runtime for the target architecture. The full
# runtime-deps image is used only to prepare fixtures and a writable data directory.
FROM mcr.microsoft.com/dotnet/runtime-deps:10.0-resolute AS fixtures
ARG TARGETARCH
USER root
COPY src/OpenWave.Caster/publish/${TARGETARCH}/ /app/

# Verify the executable and its build record before generating fixtures.
# No distribution FFmpeg, copied system libraries or loader modifications are needed.
RUN set -eu; \
    runtime=/app/FFmpeg; \
    test -x "$runtime/openwave-ffmpeg"; \
    case "$TARGETARCH" in amd64) rid=linux-x64 ;; arm64) rid=linux-arm64 ;; *) exit 1 ;; esac; \
    for name in BUILD-CONFIG.txt licenses/FFMPEG-LICENSE.txt licenses/LAME-LICENSE.txt licenses/SOURCE.txt; do \
        test -s "$runtime/$name"; \
    done; \
    grep -Fx "RID: $rid" "$runtime/BUILD-CONFIG.txt"; \
    digest="$(sed -n 's/^Executable SHA-512: //p' "$runtime/BUILD-CONFIG.txt")"; \
    printf '%s  %s\n' "$digest" "$runtime/openwave-ffmpeg" | sha512sum -c -; \
    mkdir -p /runtime/data /test-audio; \
    chmod 700 /runtime/data

# Generate fixtures using raw PCM rather than a lavfi source: the audio-only
# FFmpeg profile does not enable lavfi or the null muxer. Fixtures stay in this stage.
RUN set -eu; \
    dd if=/dev/zero of=/test-audio/input.pcm bs=176400 count=1; \
    ffmpeg=/app/FFmpeg/openwave-ffmpeg; \
    "$ffmpeg" -hide_banner -loglevel error -nostdin -f s16le -ar 44100 -ac 2 -i /test-audio/input.pcm -c:a libmp3lame -f mp3 /test-audio/test.mp3; \
    "$ffmpeg" -hide_banner -loglevel error -nostdin -f s16le -ar 44100 -ac 2 -i /test-audio/input.pcm -c:a aac -metadata title="OpenWave Caster build check" -f ipod /test-audio/test.m4a; \
    "$ffmpeg" -hide_banner -loglevel error -nostdin -f s16le -ar 44100 -ac 2 -i /test-audio/input.pcm -c:a alac -f ipod /test-audio/test-alac.m4a; \
    "$ffmpeg" -hide_banner -loglevel error -nostdin -f s16le -ar 44100 -ac 2 -i /test-audio/input.pcm -c:a pcm_s24le -f wav /test-audio/test.wav; \
    "$ffmpeg" -hide_banner -loglevel error -nostdin -f s16le -ar 44100 -ac 2 -i /test-audio/input.pcm -c:a flac -f flac /test-audio/test.flac; \
    rm /test-audio/input.pcm; \
    "$ffmpeg" -hide_banner -loglevel error -nostdin -i /test-audio/test.m4a -map_metadata 0 -f ffmetadata pipe:1 > /tmp/ffmpeg-tags; \
    grep -Fx 'title=OpenWave Caster build check' /tmp/ffmpeg-tags; \
    rm /tmp/ffmpeg-tags

# Image is based on Ubuntu 26.04, so it needs to align with the GitHub runner,
# which pre-builds the binaries to avoid issues with glibc.
FROM mcr.microsoft.com/dotnet/runtime-deps:10.0-resolute-chiseled

COPY --from=fixtures --chown=${APP_UID}:0 --chmod=0700 /runtime/data/ /data/
WORKDIR /app
COPY --from=fixtures /app/ ./

# Keep the normal shared application-data layout beneath a mountable directory.
ENV XDG_DATA_HOME=/data

# Caster listens on UDP port 43120 by default (can be overridden with --port).
EXPOSE 43120/udp

# Run as the built-in non-root user. Execute the exact application-local FFmpeg
# in the final chiseled environment; no PATH fallback or separate runtime exists.
USER $APP_UID
RUN ["/app/FFmpeg/openwave-ffmpeg", "-version"]

# Verify each supported input format and downmix/resample to the production PCM
# format. Use a raw PCM muxer with /dev/null, not the disabled null muxer.
RUN --mount=type=bind,from=fixtures,source=/test-audio,target=/test-audio \
    ["/app/FFmpeg/openwave-ffmpeg", "-hide_banner", "-loglevel", "error", "-nostdin", "-xerror", "-abort_on", "empty_output", "-y", \
     "-i", "/test-audio/test.mp3", "-f", "s16le", "-ac", "1", "-ar", "48000", "/dev/null"]
RUN --mount=type=bind,from=fixtures,source=/test-audio,target=/test-audio \
    ["/app/FFmpeg/openwave-ffmpeg", "-hide_banner", "-loglevel", "error", "-nostdin", "-xerror", "-abort_on", "empty_output", "-y", \
     "-i", "/test-audio/test.m4a", "-f", "s16le", "-ac", "1", "-ar", "48000", "/dev/null"]
RUN --mount=type=bind,from=fixtures,source=/test-audio,target=/test-audio \
    ["/app/FFmpeg/openwave-ffmpeg", "-hide_banner", "-loglevel", "error", "-nostdin", "-xerror", "-abort_on", "empty_output", "-y", \
     "-i", "/test-audio/test-alac.m4a", "-f", "s16le", "-ac", "1", "-ar", "48000", "/dev/null"]
RUN --mount=type=bind,from=fixtures,source=/test-audio,target=/test-audio \
    ["/app/FFmpeg/openwave-ffmpeg", "-hide_banner", "-loglevel", "error", "-nostdin", "-xerror", "-abort_on", "empty_output", "-y", \
     "-i", "/test-audio/test.wav", "-f", "s16le", "-ac", "1", "-ar", "48000", "/dev/null"]
RUN --mount=type=bind,from=fixtures,source=/test-audio,target=/test-audio \
    ["/app/FFmpeg/openwave-ffmpeg", "-hide_banner", "-loglevel", "error", "-nostdin", "-xerror", "-abort_on", "empty_output", "-y", \
     "-i", "/test-audio/test.flac", "-f", "s16le", "-ac", "1", "-ar", "48000", "/dev/null"]
RUN --mount=type=bind,from=fixtures,source=/test-audio,target=/test-audio \
    ["/app/FFmpeg/openwave-ffmpeg", "-hide_banner", "-loglevel", "error", "-nostdin", \
     "-i", "/test-audio/test.m4a", "-map_metadata", "0", "-f", "ffmetadata", "pipe:1"]
RUN ["/app/openwave-caster", "--version"]

# Caster requires --source at runtime; pass it after the image name.
ENTRYPOINT ["/app/openwave-caster"]
