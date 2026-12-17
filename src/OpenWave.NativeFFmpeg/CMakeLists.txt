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

cmake_minimum_required(VERSION 3.21)
# This is an orchestration project, not a second implementation of configure.
project(OpenWaveNativeFFmpeg LANGUAGES NONE)
include(CTest)
set(OPENWAVE_FFMPEG_RID "" CACHE STRING "FFmpeg target RID")
if(NOT OPENWAVE_FFMPEG_RID MATCHES "^(win|linux|osx)-(x64|arm64)$")
    message(FATAL_ERROR "Select a configure preset or set OPENWAVE_FFMPEG_RID.")
endif()
if(WIN32)
    find_program(OPENWAVE_POWERSHELL NAMES powershell pwsh REQUIRED)
else()
    find_program(OPENWAVE_POWERSHELL NAMES pwsh REQUIRED)
endif()
set(script "${CMAKE_CURRENT_SOURCE_DIR}/../../.github/scripts/prepare-ffmpeg.ps1")
add_custom_target(ffmpeg ALL
    COMMAND "${OPENWAVE_POWERSHELL}" -NoProfile -NonInteractive -File "${script}"
        -Rid "${OPENWAVE_FFMPEG_RID}" -Action Build
    USES_TERMINAL VERBATIM)
if(BUILD_TESTING)
    add_test(NAME ffmpeg_runtime_smoke COMMAND "${OPENWAVE_POWERSHELL}" -NoProfile
        -NonInteractive -File "${script}" -Rid "${OPENWAVE_FFMPEG_RID}" -Action Test)
    set_tests_properties(ffmpeg_runtime_smoke PROPERTIES TIMEOUT 300)
endif()
