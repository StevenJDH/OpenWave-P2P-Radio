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

# The pinned RNNoise vec_neon.h uses four vector casts rejected by MSVC ARM64
# (C2440). ACLE reinterpret intrinsics preserve the original 128-bit bit pattern.
# Keep all changes in the RID's build tree, never in the upstream checkout.
function(openwave_prepare_msvc_arm64_source source out)
    set(header_file "${source}/src/vec_neon.h")
    set_property(DIRECTORY APPEND PROPERTY CMAKE_CONFIGURE_DEPENDS "${header_file}")
    file(READ "${header_file}" header)

    # Fail closed when the pinned implementation changes: every expected load
    # must occur exactly once, with no additional casts of this form.
    string(REGEX MATCHALL "\\(int8x16_t\\)vld1q_dup_s32" casts "${header}")
    list(LENGTH casts count)
    if(NOT count EQUAL 4)
        message(FATAL_ERROR "RNNoise MSVC ARM64 compatibility: expected four vector casts, found ${count}. Review src/vec_neon.h and the compatibility overlay before building.")
    endif()
    foreach(load IN ITEMS "vx0:j" "vx1:j+4" "vx:j" "vx:pos")
        string(REPLACE ":" ";" parts "${load}")
        list(GET parts 0 variable)
        list(GET parts 1 index)
        set(expression "vld1q_dup_s32((int*)(void*)&x[${index}])")
        set(before "${variable} = (int8x16_t)${expression};")
        set(after "${variable} = vreinterpretq_s8_s32(${expression});")
        string(FIND "${header}" "${before}" position)
        if(position EQUAL -1)
            message(FATAL_ERROR "RNNoise MSVC ARM64 compatibility: expected expression not found: ${before}. Review the upstream header and compatibility overlay.")
        endif()
        string(REPLACE "${before}" "${after}" header "${header}")
    endforeach()

    # Quoted includes search the including file's directory first. Mirror the
    # source and public headers so every translation unit, including the SIMD
    # guard, resolves the same corrected header (rather than the original).
    set(local "${CMAKE_CURRENT_BINARY_DIR}/msvc-arm64-source")
    file(GLOB_RECURSE source_files RELATIVE "${source}" CONFIGURE_DEPENDS
        "${source}/src/*" "${source}/include/*")
    file(GLOB_RECURSE previous_files RELATIVE "${local}"
        "${local}/src/*" "${local}/include/*")
    foreach(relative IN LISTS previous_files)
        if(NOT relative IN_LIST source_files)
            file(REMOVE "${local}/${relative}")
        endif()
    endforeach()
    foreach(relative IN LISTS source_files)
        if(NOT relative STREQUAL "src/vec_neon.h")
            # COPYONLY tracks changes and avoids rewriting unchanged files.
            configure_file("${source}/${relative}" "${local}/${relative}" COPYONLY)
        endif()
    endforeach()

    set(generated_header "${local}/src/vec_neon.h")
    set(previous "")
    if(EXISTS "${generated_header}")
        file(READ "${generated_header}" previous)
    endif()
    if(NOT previous STREQUAL header)
        file(MAKE_DIRECTORY "${local}/src")
        file(WRITE "${generated_header}" "${header}")
    endif()
    message(STATUS "RNNoise: MSVC ARM64 NEON compatibility applied (four vector reinterpretations)")
    set(${out} "${local}" PARENT_SCOPE)
endfunction()
