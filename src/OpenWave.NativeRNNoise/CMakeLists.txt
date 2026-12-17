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
project(OpenWaveNativeRNNoise LANGUAGES C)

# Preparation always builds Release. Multi-config generators select it at
# build time. Single-config generators must select it during configuration.
option(OPENWAVE_RNNOISE_RELEASE_BUILD "Force Release for single-config generators" OFF)
get_property(is_multi_config GLOBAL PROPERTY GENERATOR_IS_MULTI_CONFIG)
if(OPENWAVE_RNNOISE_RELEASE_BUILD AND NOT is_multi_config)
    set(CMAKE_BUILD_TYPE Release CACHE STRING "Build configuration" FORCE)
endif()

# Keep the pinned upstream checkout unchanged. Use its neural kernels and
# RTCD tables, but supply an OS-aware x64 CPU selector in this overlay.
if(NOT DEFINED XIPH_RNNOISE_SOURCE OR NOT EXISTS "${XIPH_RNNOISE_SOURCE}/include/rnnoise.h")
    message(FATAL_ERROR "Prepare dependencies with .github/scripts/prepare-rnnoise.ps1 -Action Prepare, then use a CMake preset (or pass -DXIPH_RNNOISE_SOURCE=<pinned Xiph RNNoise checkout>)")
endif()
if(NOT EXISTS "${XIPH_RNNOISE_SOURCE}/src/rnnoise_data.c")
    message(FATAL_ERROR "RNNoise model weights missing; run .github/scripts/prepare-rnnoise.ps1 -Action Prepare first")
endif()

include(CTest)
include("${CMAKE_CURRENT_SOURCE_DIR}/cmake/Simd.cmake")
openwave_validate_rid()
if(WIN32 AND CMAKE_C_COMPILER_ID STREQUAL "MSVC" AND OPENWAVE_RNNOISE_RID STREQUAL "win-arm64")
    include("${CMAKE_CURRENT_SOURCE_DIR}/cmake/MsvcArm64Compatibility.cmake")
    # Shadow the prepared source path for this configuration only; the cache
    # still points to the original pinned checkout for subsequent configures.
    openwave_prepare_msvc_arm64_source("${XIPH_RNNOISE_SOURCE}" XIPH_RNNOISE_SOURCE)
endif()
set(CMAKE_C_STANDARD 99)
set(CMAKE_C_STANDARD_REQUIRED ON)
# No link-time inlining across ISA boundaries, even when the outer environment
# enables IPO. Keep test executables adjacent to the exact DLL they exercise.
set(CMAKE_INTERPROCEDURAL_OPTIMIZATION OFF)
set(CMAKE_RUNTIME_OUTPUT_DIRECTORY "${CMAKE_BINARY_DIR}/artifacts/$<CONFIG>")
set(CMAKE_LIBRARY_OUTPUT_DIRECTORY "${CMAKE_BINARY_DIR}/artifacts/$<CONFIG>")

set(baseline_sources
    "${XIPH_RNNOISE_SOURCE}/src/denoise.c"
    "${XIPH_RNNOISE_SOURCE}/src/rnn.c"
    "${XIPH_RNNOISE_SOURCE}/src/pitch.c"
    "${XIPH_RNNOISE_SOURCE}/src/kiss_fft.c"
    "${XIPH_RNNOISE_SOURCE}/src/celt_lpc.c"
    "${XIPH_RNNOISE_SOURCE}/src/nnet.c"
    "${XIPH_RNNOISE_SOURCE}/src/nnet_default.c"
    "${XIPH_RNNOISE_SOURCE}/src/parse_lpcnet_weights.c"
    "${XIPH_RNNOISE_SOURCE}/src/rnnoise_data.c"
    "${XIPH_RNNOISE_SOURCE}/src/rnnoise_tables.c"
    src/simd_guard.c
)
add_library(rnnoise SHARED ${baseline_sources})
target_include_directories(rnnoise PRIVATE
    "${XIPH_RNNOISE_SOURCE}/include"
    "${XIPH_RNNOISE_SOURCE}/src"
)
target_compile_definitions(rnnoise PRIVATE RNNOISE_BUILD DLL_EXPORT DISABLE_DEBUG_FLOAT)
if(WIN32)
    target_compile_definitions(rnnoise PRIVATE WIN32)
endif()
if(MSVC)
    target_compile_definitions(rnnoise PRIVATE _USE_MATH_DEFINES _CRT_SECURE_NO_WARNINGS)
endif()
if(UNIX AND NOT APPLE)
    target_link_libraries(rnnoise PRIVATE m)
endif()
openwave_configure_simd(rnnoise "${baseline_sources}")

if(BUILD_TESTING)
    add_executable(rnnoise_smoke tests/rnnoise_smoke.c)
    target_include_directories(rnnoise_smoke PRIVATE "${XIPH_RNNOISE_SOURCE}/include")
    target_link_libraries(rnnoise_smoke PRIVATE rnnoise)
    openwave_baseline_options(rnnoise_smoke)
    add_test(NAME rnnoise_api_smoke COMMAND rnnoise_smoke)
    set_tests_properties(rnnoise_api_smoke PROPERTIES TIMEOUT 60)
    if(OPENWAVE_RNNOISE_RID MATCHES "-x64$")
        add_executable(rnnoise_dispatch_test tests/cpu_dispatch_test.c src/cpu_dispatch.c)
        target_include_directories(rnnoise_dispatch_test PRIVATE "${CMAKE_CURRENT_SOURCE_DIR}/src")
        openwave_baseline_options(rnnoise_dispatch_test)
        add_test(NAME rnnoise_cpu_dispatch COMMAND rnnoise_dispatch_test)
        set_tests_properties(rnnoise_cpu_dispatch PROPERTIES TIMEOUT 30)
    endif()
endif()
