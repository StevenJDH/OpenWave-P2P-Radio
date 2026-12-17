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

# The driver copies the authoritative pins into this build-local overlay.
file(READ "${CURRENT_PORT_DIR}/pins.json" pins)
string(JSON version GET "${pins}" lame version)
string(JSON filename GET "${pins}" lame file)
string(JSON expected GET "${pins}" lame sha256)
if(NOT VERSION STREQUAL version OR NOT VCPKG_LIBRARY_LINKAGE STREQUAL "static")
    message(FATAL_ERROR "LAME overlay requires the pinned encoder version and static linking.")
endif()
set(archive "${DOWNLOADS}/${filename}")
file(SHA256 "${archive}" actual)
if(NOT actual STREQUAL expected)
    message(FATAL_ERROR "LAME archive SHA-256 mismatch: ${archive}")
endif()
vcpkg_extract_source_archive(SOURCE_PATH ARCHIVE "${archive}")

if(VCPKG_TARGET_IS_WINDOWS)
    vcpkg_cmake_configure(
        SOURCE_PATH "${CURRENT_PORT_DIR}"
        OPTIONS "-DLAME_SOURCE=${SOURCE_PATH}" "-DLAME_ARCH=${VCPKG_TARGET_ARCHITECTURE}"
    )
    vcpkg_cmake_install()
    # FFmpeg uses -lmp3lame, translated to libmp3lame.lib by its MSVC toolchain.
    if(NOT EXISTS "${CURRENT_PACKAGES_DIR}/lib/libmp3lame.lib")
        message(FATAL_ERROR "Missing MSVC LAME archive: lib/libmp3lame.lib")
    endif()
    vcpkg_copy_pdbs()
else()
    vcpkg_make_configure(
        SOURCE_PATH "${SOURCE_PATH}"
        OPTIONS --disable-decoder --disable-frontend --disable-mp3x --disable-mp3rtp
                --disable-native --enable-static --disable-shared --with-pic=yes
    )
    vcpkg_make_install()
    vcpkg_fixup_pkgconfig()
endif()
file(REMOVE_RECURSE "${CURRENT_PACKAGES_DIR}/debug/include" "${CURRENT_PACKAGES_DIR}/debug/share"
    "${CURRENT_PACKAGES_DIR}/share/man" "${CURRENT_PACKAGES_DIR}/share/doc")
vcpkg_install_copyright(FILE_LIST "${SOURCE_PATH}/COPYING" "${SOURCE_PATH}/LICENSE")
