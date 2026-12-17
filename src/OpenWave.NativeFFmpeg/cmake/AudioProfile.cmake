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

# Applied to a generated copy of the pinned vcpkg FFmpeg port, not upstream source.
# The FFmpeg CLI still needs its internal graph helpers, including swscale.
string(APPEND OPTIONS " --disable-everything --disable-network --disable-autodetect --disable-unstable --disable-gpl --disable-nonfree --disable-version3 --disable-doc --disable-debug --disable-avdevice --disable-ffplay --disable-ffprobe --enable-ffmpeg --enable-libmp3lame")
if(VCPKG_TARGET_IS_WINDOWS)
    string(APPEND OPTIONS " --disable-d3d11va --disable-d3d12va --disable-dxva2 --disable-mediafoundation")
elseif(VCPKG_TARGET_IS_OSX)
    string(APPEND OPTIONS " --disable-appkit --disable-avfoundation --disable-coreimage --disable-audiotoolbox --disable-videotoolbox")
endif()
string(APPEND OPTIONS " --enable-protocol=file,pipe --enable-demuxer=mp3,mov,wav,flac,aac,pcm_s16le,ffmetadata --enable-muxer=mp3,ipod,wav,flac,pcm_s16le,ffmetadata")
string(APPEND OPTIONS " --enable-decoder=mp3,mp3float,aac,aac_fixed,alac,flac,pcm_* --enable-encoder=libmp3lame,aac,alac,flac,pcm_s16le,pcm_s24le --enable-parser=mpegaudio,aac,flac --enable-bsf=aac_adtstoasc --enable-filter=aresample")
