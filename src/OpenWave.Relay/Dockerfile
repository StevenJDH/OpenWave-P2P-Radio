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

# Image is based on Ubuntu 26.04, so it needs to align with the GitHub runner,
# which pre-builds the binaries to avoid issues with glibc.
FROM mcr.microsoft.com/dotnet/runtime-deps:10.0-resolute-chiseled

# Docker Buildx supplies amd64 or arm64 for each target platform.
ARG TARGETARCH

WORKDIR /app

# The release workflow downloads and extracts the corresponding Linux AOT archive.
# The build context is the repository root (context: .).
COPY src/OpenWave.Relay/publish/${TARGETARCH}/ ./

# Relay listens on UDP port 43122 by default (can be overridden with --port).
EXPOSE 43122/udp

# Run as the built-in non-root user.
USER $APP_UID

# Relay requires --invite at runtime; pass it after the image name.
ENTRYPOINT ["/app/openwave-relay"]
