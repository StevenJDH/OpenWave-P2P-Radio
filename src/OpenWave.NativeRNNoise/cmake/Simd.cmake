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

# Source-specific flags prevent the compiler from introducing AVX into the
# baseline, selector or dispatch table. Do not use global -march=native,
# /arch:AVX2 or link-time optimization for this library.
function(openwave_validate_rid)
    if(WIN32)
        set(os win)
    elseif(APPLE)
        set(os osx)
    elseif(CMAKE_SYSTEM_NAME STREQUAL "Linux")
        set(os linux)
    else()
        message(FATAL_ERROR "Unsupported RNNoise target OS: ${CMAKE_SYSTEM_NAME}")
    endif()
    if(NOT OPENWAVE_RNNOISE_RID MATCHES "^${os}-(x64|arm64)$")
        message(FATAL_ERROR "Pass the matching -DOPENWAVE_RNNOISE_RID=${os}-x64 or ${os}-arm64")
    endif()
    if(NOT CMAKE_C_COMPILER_ID MATCHES "^(MSVC|GNU|Clang|AppleClang)$")
        message(FATAL_ERROR "Unsupported RNNoise C compiler: ${CMAKE_C_COMPILER_ID}")
    endif()
    if(MSVC AND NOT CMAKE_C_COMPILER_ID STREQUAL "MSVC")
        message(FATAL_ERROR "Use the Visual Studio MSVC C toolchain or a GNU-style compiler")
    endif()
endfunction()

function(openwave_get_baseline_options out)
    if(MSVC)
        set(flags /GL- /fp:precise)
        if(OPENWAVE_RNNOISE_RID MATCHES "-x64$")
            list(APPEND flags /arch:SSE2)
        endif()
    elseif(OPENWAVE_RNNOISE_RID MATCHES "-x64$")
        set(flags -fno-lto -fno-fast-math -march=x86-64 -mtune=generic
            -mno-avx -mno-avx2 -mno-fma -mno-sse3 -mno-ssse3
            -mno-sse4.1 -mno-sse4.2 -mno-bmi -mno-bmi2)
    else()
        set(flags -fno-lto -fno-fast-math -march=armv8-a)
    endif()
    set(${out} "${flags}" PARENT_SCOPE)
endfunction()

function(openwave_baseline_options target)
    openwave_get_baseline_options(flags)
    target_compile_options(${target} PRIVATE ${flags})
endfunction()

function(openwave_configure_x64 target)
    set(x86 "${XIPH_RNNOISE_SOURCE}/src/x86")
    set(sse41 "${x86}/nnet_sse4_1.c")
    set(avx2 "${x86}/nnet_avx2.c")
    target_sources(${target} PRIVATE "${x86}/x86_dnn_map.c" src/cpu_dispatch.c ${sse41} ${avx2})
    target_compile_definitions(${target} PRIVATE RNN_ENABLE_X86_RTCD OPENWAVE_X64)

    openwave_get_baseline_options(flags)
    set_property(SOURCE "${x86}/x86_dnn_map.c" src/cpu_dispatch.c APPEND PROPERTY COMPILE_OPTIONS ${flags})
    if(MSVC)
        # MSVC supports the SSE4.1 intrinsics with the baseline /arch option.
        # Only the two specialized translation units get higher ISA macros.
        target_compile_definitions(${target} PRIVATE __SSE2__)
        set_property(SOURCE ${sse41} APPEND PROPERTY COMPILE_OPTIONS ${flags})
        set_property(SOURCE ${sse41} APPEND PROPERTY COMPILE_DEFINITIONS __SSE4_1__ __SSSE3__)
        set_property(SOURCE ${avx2} APPEND PROPERTY COMPILE_OPTIONS /GL- /fp:precise /arch:AVX2)
        set_property(SOURCE ${avx2} APPEND PROPERTY COMPILE_DEFINITIONS __FMA__ __SSE4_1__ __SSSE3__)
    else()
        set_property(SOURCE ${sse41} APPEND PROPERTY COMPILE_OPTIONS
            -fno-lto -fno-fast-math -march=x86-64 -mtune=generic -msse4.1 -mno-avx -mno-fma)
        set_property(SOURCE ${avx2} APPEND PROPERTY COMPILE_OPTIONS
            -fno-lto -fno-fast-math -march=x86-64 -mtune=generic -mavx2 -mfma)
    endif()
    message(STATUS "RNNoise: x64 SSE2 / SSE4.1 / AVX2+FMA runtime dispatch")
endfunction()

function(openwave_configure_simd target baseline_sources)
    openwave_get_baseline_options(flags)
    set_property(SOURCE ${baseline_sources} APPEND PROPERTY COMPILE_OPTIONS ${flags})
    if(OPENWAVE_RNNOISE_RID MATCHES "-x64$")
        openwave_configure_x64(${target})
    else()
        target_compile_definitions(${target} PRIVATE OPENWAVE_ARM64)
        if(MSVC)
            # The MSVC ARM64 SDK calls its NEON header arm64_neon.h.
            target_include_directories(${target} PRIVATE "${CMAKE_CURRENT_SOURCE_DIR}/src/msvc-arm64")
            target_compile_definitions(${target} PRIVATE __ARM_NEON)
        endif()
        message(STATUS "RNNoise: ARM64 baseline NEON")
    endif()
endfunction()
