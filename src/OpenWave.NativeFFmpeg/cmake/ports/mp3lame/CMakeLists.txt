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

# Encoder-only adaptation of LAME 4.1's vc_solution/vs_libmp3lame_files.props.
cmake_minimum_required(VERSION 3.21)
project(OpenWaveLame VERSION 4.1 LANGUAGES C)
if(NOT MSVC OR NOT LAME_ARCH MATCHES "^(x64|arm64)$")
    message(FATAL_ERROR "This overlay is for MSVC x64/ARM64 only.")
endif()
if(NOT EXISTS "${LAME_SOURCE}/configMS.h")
    message(FATAL_ERROR "Missing pinned LAME MSVC configuration.")
endif()
include(CheckCSourceCompiles)
if(LAME_ARCH STREQUAL "arm64")
    set(arch_macro "_M_ARM64")
else()
    set(arch_macro "_M_X64")
endif()
check_c_source_compiles("#ifndef ${arch_macro}\n#error Wrong target architecture\n#endif\nint main(void) { return 0; }" LAME_TARGET_MATCHES)
if(NOT LAME_TARGET_MATCHES)
    message(FATAL_ERROR "MSVC compiler does not target ${LAME_ARCH}.")
endif()
# Keep advanced instruction sets isolated in upstream kernel translation units.
# LAME's MSVC header enables the x86 intrinsics and upstream dispatch checks
# CPUID and XCR0. Do not set /arch:AVX2 or /arch:AVX512 globally or enable IPO.
set(CMAKE_INTERPROCEDURAL_OPTIMIZATION OFF)
set(CMAKE_C_STANDARD 11)
set(CMAKE_C_STANDARD_REQUIRED ON)
configure_file("${LAME_SOURCE}/configMS.h" "${CMAKE_CURRENT_BINARY_DIR}/config.h" COPYONLY)
set(core
    bitstream.c encoder.c fft.c gain_analysis.c id3tag.c lame.c mpglib_interface.c
    newmdct.c presets.c psymodel.c quantize.c quantize_pvt.c reservoir.c set_get.c
    tables.c takehiro.c util.c vbrquantize.c VbrTag.c version.c)
if(LAME_ARCH STREQUAL "x64")
    list(APPEND core vector/xmm_quantize_sub.c vector/xmm_choose_table.c
        vector/avx2_choose_table.c vector/xmm_quantize_lines.c
        vector/avx2_quantize_lines.c vector/xmm_calc_sfb_noise.c
        vector/avx512_quantize_lines.c)
else()
    list(APPEND core vector/neon_choose_table.c)
endif()
list(TRANSFORM core PREPEND "${LAME_SOURCE}/libmp3lame/")
add_library(mp3lame STATIC ${core})
target_include_directories(mp3lame PRIVATE "${CMAKE_CURRENT_BINARY_DIR}"
    "${LAME_SOURCE}" "${LAME_SOURCE}/include" "${LAME_SOURCE}/libmp3lame")
target_compile_definitions(mp3lame PRIVATE HAVE_CONFIG_H WIN32 _WINDOWS)
# Match the library name used by the pinned FFmpeg MSVC link probe.
set_target_properties(mp3lame PROPERTIES
    OUTPUT_NAME "libmp3lame"
    MSVC_RUNTIME_LIBRARY "MultiThreaded$<$<CONFIG:Debug>:Debug>"
    INTERPROCEDURAL_OPTIMIZATION FALSE)
target_compile_options(mp3lame PRIVATE /GS /guard:cf)
if(LAME_ARCH STREQUAL "arm64")
    # Windows ARM64 guarantees Advanced SIMD. LAME 4.1's configMS.h does not
    # enable the NEON kernel itself. The upstream kernel uses ACLE operations.
    # The header shim only changes the spelling, not the implementation.
    target_include_directories(mp3lame PRIVATE "${CMAKE_CURRENT_SOURCE_DIR}/msvc-arm64")
    target_compile_definitions(mp3lame PRIVATE HAVE_NEON_INTRINSICS=1)
endif()
install(TARGETS mp3lame ARCHIVE DESTINATION lib)
install(FILES "${LAME_SOURCE}/include/lame.h" DESTINATION include/lame)
