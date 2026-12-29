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
SITE_COMPOSE := $(DOCKER_COMPOSE) --project-name openwave-link-gateway -f ./site/_local/docker-compose.yaml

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
.PHONY: start-site logs-site stop-site

# Let Make print the table so the shell cannot collapse the column spacing.
define HELP_TEXT

OpenWave P2P Radio makefile commands:

  make start                      Start Discovery only.
  make start-stun                 Start Coturn STUN server only.
  make start-all                  Start Discovery, Relay and Coturn.
  make logs [Options]             Stream logs for one or all services.
  make ps                         Show all container statuses.
  make pull                       Pull Discovery, Relay and Coturn images.
  make stop                       Stop and remove all Compose containers.
  make cleanup                    Also remove volumes and service images.

  make start-site [Options]       Start the Link Gateway (live reload, http://localhost:4000/).
  make logs-site                  Stream the Jekyll logs.
  make stop-site                  Stop and remove the Link Gateway container.

  make prepare-rnnoise            Download and verify native dependencies.
  make build-rnnoise [Options]    Build, test and stage RNNoise.
  make rebuild-rnnoise [Options]  Clean, build, test and stage RNNoise.
  make clean-rnnoise [Options]    Remove build and staged files for the selected RID.
  make test-rnnoise [Options]     Test an existing RNNoise build.
  make stage-rnnoise [Options]    Validate and stage an existing IDE build.
  make check-rnnoise              Check upstream revision and model without updating.

  make prepare-ffmpeg             Download and verify pinned native dependencies.
  make build-ffmpeg [Options]     Build, test and stage FFmpeg.
  make rebuild-ffmpeg [Options]   Clean, build, test and stage FFmpeg.
  make clean-ffmpeg [Options]     Remove build and staged files for the selected RID.
  make test-ffmpeg [Options]      Test an existing FFmpeg build.
  make stage-ffmpeg [Options]     Validate and stage an existing build.
  make check-ffmpeg               Check upstream port versions without updating.

  make build-native [Options]     Build, test and stage RNNoise and FFmpeg.
  make rebuild-native [Options]   Rebuild RNNoise and FFmpeg.
  make test-native [Options]      Test both native projects.
  make clean-native [Options]     Clean both native projects.

Options:

  name=relay                      Filter make logs by service (discovery, relay or coturn).
  clean=1                         Rebuild without cached layers for make start-site.
  rid=win-arm64                   Set the runtime ID for native targets marked [Options].

Environment variables:

  POWERSHELL=pwsh                 Set the shell for *-rnnoise, *-ffmpeg and *-native targets.
                                  Defaults to powershell on Windows and pwsh elsewhere.
endef

help:
	$(info $(HELP_TEXT))
	@$(BLANK_LINE)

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

# Local Link Gateway preview. Pass clean=1 to rebuild without cached layers.
start-site:
	$(SITE_COMPOSE) build $(if $(filter 1,$(clean)),--no-cache)
	$(SITE_COMPOSE) up -d

logs-site:
	$(SITE_COMPOSE) logs --follow

stop-site:
	$(SITE_COMPOSE) down --remove-orphans

# All native operations use the shared preparation script (no Docker required).
$(RNNOISE_TARGETS):
	$(POWERSHELL) -NoProfile -NonInteractive -File "$(RNNOISE_SCRIPT)" -Action $(@:-rnnoise=) $(RNNOISE_ARGS)

$(FFMPEG_TARGETS):
	$(POWERSHELL) -NoProfile -NonInteractive -File "$(FFMPEG_SCRIPT)" -Action $(@:-ffmpeg=) $(FFMPEG_ARGS)

# Execute sequentially, including under make -j; stop on the first failure.
$(NATIVE_TARGETS):
	$(MAKE) $(@:-native=-rnnoise)
	$(MAKE) $(@:-native=-ffmpeg)
