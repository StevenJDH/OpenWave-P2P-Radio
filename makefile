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

# Variables
DOCKER := docker
DOCKER_COMPOSE := $(DOCKER) compose
PROJECT_NAME := openwave-local-test
COMPOSE_FILE := ./docker-compose.yaml
COMPOSE := $(DOCKER_COMPOSE) --project-name $(PROJECT_NAME) -f $(COMPOSE_FILE)
COMPOSE_ALL := $(COMPOSE) --profile relay --profile stun

ifeq ($(OS),Windows_NT)
BLANK_LINE = cmd /c echo.
POWERSHELL ?= powershell
else
BLANK_LINE = printf '\n'
POWERSHELL ?= pwsh
endif

# Native build target override: make build-rnnoise rid=win-arm64
# With no RID, the PowerShell script detects the host platform.
rid ?=
RNNOISE_SCRIPT := .github/scripts/prepare-rnnoise.ps1
RNNOISE_ARGS := $(if $(strip $(rid)),-Rid "$(rid)")
RNNOISE_TARGETS := prepare-rnnoise build-rnnoise rebuild-rnnoise clean-rnnoise test-rnnoise stage-rnnoise check-rnnoise
FFMPEG_SCRIPT := .github/scripts/prepare-ffmpeg.ps1
FFMPEG_ARGS := $(if $(strip $(rid)),-Rid "$(rid)")
FFMPEG_TARGETS := prepare-ffmpeg build-ffmpeg rebuild-ffmpeg clean-ffmpeg test-ffmpeg stage-ffmpeg check-ffmpeg
NATIVE_TARGETS := build-native rebuild-native test-native clean-native

# Optional service name for logs: make logs name=relay
name ?=

.DEFAULT_GOAL := help
.PHONY: help start start-stun start-all logs ps pull stop cleanup $(RNNOISE_TARGETS) $(FFMPEG_TARGETS) $(NATIVE_TARGETS)

# List available commands.
help:
	@$(BLANK_LINE)
	@echo OpenWave P2P Radio makefile commands:
	@$(BLANK_LINE)
	@echo   make start             Start Discovery only.
	@echo   make start-stun        Start Coturn STUN server only.
	@echo   make start-all         Start Discovery, Relay and Coturn.
	@echo   make logs              Stream logs for all running services.
	@echo   make logs name=relay   Stream Relay logs only.
	@echo   make ps                Show all container statuses.
	@echo   make pull              Pull Discovery, Relay and Coturn images.
	@echo   make stop              Stop and remove all Compose containers.
	@echo   make cleanup           Also remove volumes and service images.
	@$(BLANK_LINE)
	@echo   make prepare-rnnoise   Download and verify native dependencies.
	@echo   make build-rnnoise     Build, test and stage RNNoise.
	@echo   make rebuild-rnnoise   Clean, build, test and stage RNNoise.
	@echo   make clean-rnnoise     Remove build and staged files for the selected RID.
	@echo   make test-rnnoise      Test an existing RNNoise build.
	@echo   make stage-rnnoise     Validate and stage an existing IDE build.
	@echo   make check-rnnoise     Check upstream revision and model without updating.
	@$(BLANK_LINE)
	@echo   make prepare-ffmpeg    Download and verify pinned native dependencies.
	@echo   make build-ffmpeg      Build, test and stage FFmpeg.
	@echo   make rebuild-ffmpeg    Clean, build, test and stage FFmpeg.
	@echo   make clean-ffmpeg      Remove build and staged files for the selected RID.
	@echo   make test-ffmpeg       Test an existing FFmpeg build.
	@echo   make stage-ffmpeg      Validate and stage an existing build.
	@echo   make check-ffmpeg      Check upstream port versions without updating.
	@$(BLANK_LINE)
	@echo   make build-native      Build, test and stage RNNoise and FFmpeg.
	@echo   make rebuild-native    Rebuild RNNoise and FFmpeg.
	@echo   make test-native       Test both native projects.
	@echo   make clean-native      Clean both native projects.
	@echo   Optional: rid=win-arm64 or POWERSHELL=pwsh

# Start the services without optional profiles (Discovery by default).
start:
	$(COMPOSE) up -d

# Start Coturn without starting Discovery or Relay.
start-stun:
	$(COMPOSE) --profile stun up -d coturn

# Start every service. Configure Relay's --invite in compose.yaml first.
start-all:
	$(COMPOSE_ALL) up -d

# Stream logs for all services, or one service (make logs name=relay).
logs:
	$(COMPOSE_ALL) logs --follow $(name)

# Display container status, including the optional Relay and Coturn services.
ps:
	$(COMPOSE_ALL) ps -a

# Pull all service images.
pull:
	$(COMPOSE_ALL) pull

# Stop and remove the project containers without deleting images or volumes.
stop:
	$(COMPOSE_ALL) down --remove-orphans --timeout 20

# Remove containers, volumes, and images used by this Compose project.
cleanup:
	$(COMPOSE_ALL) down --volumes --remove-orphans --rmi all --timeout 20

# All native operations use the shared preparation script (no Docker required).
$(RNNOISE_TARGETS):
	$(POWERSHELL) -NoProfile -NonInteractive -File "$(RNNOISE_SCRIPT)" -Action $(@:-rnnoise=) $(RNNOISE_ARGS)

$(FFMPEG_TARGETS):
	$(POWERSHELL) -NoProfile -NonInteractive -File "$(FFMPEG_SCRIPT)" -Action $(@:-ffmpeg=) $(FFMPEG_ARGS)

# Execute sequentially, including under make -j; stop on the first failure.
$(NATIVE_TARGETS):
	$(MAKE) $(@:-native=-rnnoise)
	$(MAKE) $(@:-native=-ffmpeg)
