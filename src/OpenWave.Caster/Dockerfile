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

# Use the prebuilt Caster runtime for the target architecture. The full image
# prepares the fixtures and data directory and supplies the build-time shell.
FROM mcr.microsoft.com/dotnet/runtime-deps:10.0-resolute AS fixtures
ARG TARGETARCH
USER root
COPY src/OpenWave.Caster/publish/${TARGETARCH}/ /app/

# Verify the executable and its build record before generating fixtures.
# No distribution FFmpeg, copied system libraries or loader modifications are needed.
# Generate fixtures using raw PCM because the audio-only FFmpeg profile omits
# lavfi and the null muxer. Fixtures stay in this stage.
RUN set -eu; \
    runtime=/app/FFmpeg; \
    ffmpeg="$runtime/openwave-ffmpeg"; \
    printf 'Checking execute permission for %s\n' "$ffmpeg"; \
    test -x "$ffmpeg"; \
    printf 'Checking the FFmpeg build for %s\n' "$TARGETARCH"; \
    case "$TARGETARCH" in amd64) rid=linux-x64 ;; arm64) rid=linux-arm64 ;; *) exit 1 ;; esac; \
    for name in BUILD-CONFIG.txt licenses/FFMPEG-LICENSE.txt licenses/LAME-LICENSE.txt licenses/SOURCE.txt; do \
        printf 'Checking %s\n' "$name"; \
        test -s "$runtime/$name"; \
    done; \
    grep -Fx "RID: $rid" "$runtime/BUILD-CONFIG.txt"; \
    printf 'Verifying the FFmpeg executable SHA-512 digest\n'; \
    digest="$(sed -n 's/^Executable SHA-512: //p' "$runtime/BUILD-CONFIG.txt")"; \
    printf '%s  %s\n' "$digest" "$ffmpeg" | sha512sum -c -; \
    mkdir -p /runtime/data /test-audio; \
    chmod 700 /runtime/data; \
    printf 'Generating MP3, AAC, ALAC, WAV and FLAC fixtures from raw PCM\n'; \
    dd if=/dev/zero of=/test-audio/input.pcm bs=176400 count=1; \
    "$ffmpeg" -hide_banner -loglevel error -nostdin -f s16le -ar 44100 -ac 2 -i /test-audio/input.pcm -c:a libmp3lame -f mp3 /test-audio/test.mp3; \
    "$ffmpeg" -hide_banner -loglevel error -nostdin -f s16le -ar 44100 -ac 2 -i /test-audio/input.pcm -c:a aac -metadata title="OpenWave Caster build check" -f ipod /test-audio/test.m4a; \
    "$ffmpeg" -hide_banner -loglevel error -nostdin -f s16le -ar 44100 -ac 2 -i /test-audio/input.pcm -c:a alac -f ipod /test-audio/test-alac.m4a; \
    "$ffmpeg" -hide_banner -loglevel error -nostdin -f s16le -ar 44100 -ac 2 -i /test-audio/input.pcm -c:a pcm_s24le -f wav /test-audio/test.wav; \
    "$ffmpeg" -hide_banner -loglevel error -nostdin -f s16le -ar 44100 -ac 2 -i /test-audio/input.pcm -c:a flac -f flac /test-audio/test.flac; \
    rm /test-audio/input.pcm; \
    printf 'Verifying the embedded title in test.m4a\n'; \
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
# in the final chiseled environment. Mount the shell and fixtures only for this step.
USER $APP_UID

# Verify each supported input format and downmix/resample to the production PCM
# format. Use a raw PCM muxer with /dev/null because the null muxer is disabled.
RUN --mount=type=bind,from=fixtures,source=/usr/bin/dash,target=/bin/sh \
    --mount=type=bind,from=fixtures,source=/test-audio,target=/test-audio \
    set -eu; \
    ffmpeg=/app/FFmpeg/openwave-ffmpeg; \
    printf 'Checking the bundled FFmpeg version\n'; \
    "$ffmpeg" -version; \
    for input in test.mp3 test.m4a test-alac.m4a test.wav test.flac; do \
        printf 'Verifying FFmpeg decoding and resampling: %s\n' "$input"; \
        "$ffmpeg" -hide_banner -loglevel error -nostdin -xerror -abort_on empty_output -y \
            -i "/test-audio/$input" -f s16le -ac 1 -ar 48000 /dev/null; \
    done; \
    printf 'Verifying FFmpeg metadata extraction from test.m4a\n'; \
    "$ffmpeg" -hide_banner -loglevel error -nostdin -i /test-audio/test.m4a -map_metadata 0 -f ffmetadata pipe:1; \
    printf 'Checking the OpenWave Caster version\n'; \
    /app/openwave-caster --version

# Caster requires --source at runtime. Pass it after the image name.
ENTRYPOINT ["/app/openwave-caster"]
