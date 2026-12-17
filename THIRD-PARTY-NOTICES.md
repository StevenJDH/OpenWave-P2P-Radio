# Third-party notices

This file documents third-party components used by OpenWave P2P Radio.
OpenWave P2P Radio's own licensing remains governed by the repository's `LICENSE` file.
This file does not replace the third-party license files distributed with
native dependencies.

## FFmpeg and LAME — local audio processing

- **FFmpeg source:** <https://github.com/FFmpeg/FFmpeg/tree/n9.1> (9.1)
- **LAME source:** <https://sourceforge.net/projects/lame/files/lame/4.1/> (4.1)
- **Native build recipes:** Microsoft vcpkg, pinned revision `a883d1219da1209e38c5bec577673ae309788a89` (MIT).
- **Purpose:** File decoding, metadata extraction, resampling, recording, and M4A remuxing.
- **Licenses:** FFmpeg's LGPL configuration and LAME's upstream LGPL license.

OpenWave P2P Radio applies its audio-only configuration to a generated copy of the
pinned vcpkg FFmpeg port and supplies an encoder-only LAME 4.1 overlay.
The LAME overlay uses upstream encoder source and MSVC configuration with an
OpenWave CMake definition and ARM64 header adapter. FFmpeg and LAME are linked statically into the
standalone FFmpeg executable, not the OpenWave P2P Radio process.

The OpenWave-specific integration, audio-only build configuration, encoder-only
LAME CMake overlay, ARM64 compatibility adapter, build and release orchestration,
and regression tests are copyright of Steven Jenkins De Haro and are governed
by OpenWave P2P Radio's GNU General Public License v3.0. The upstream FFmpeg,
LAME, and Microsoft vcpkg components retain their respective licenses and
copyright notices.

The preparation script stages upstream license notices, build configuration,
verified source archives, pinned build recipes, and OpenWave P2P Radio build
and test scripts. Retain the notices and
make complete corresponding source and required relinking material available
with each redistributed executable. Desktop and Caster Native AOT release packages
include the runtime notices, and a single matching
`openwave-ffmpeg-source-<version>.tar.gz` asset is published alongside them. It
retains shared upstream sources and all six target-specific build configurations.
The Caster container uses the same Linux FFmpeg bundle, with runtime notices
and a build record but without a source archive inside the image. Obtain the
matching `openwave-ffmpeg-source-<version>.tar.gz` from
[GitHub Releases](https://github.com/StevenJDH/OpenWave-P2P-Radio/releases).
See [OpenWave.NativeFFmpeg](src/OpenWave.NativeFFmpeg/README.md),
[Building the FFmpeg Runtime](docs/technical/FFMPEG-BUILD.md), and
[FFmpeg's licensing guidance](https://ffmpeg.org/legal.html).

## RNNoise — optional microphone noise suppression

- **Project:** RNNoise, by Xiph.Org and contributors
- **Source used for OpenWave builds:** <https://github.com/xiph/rnnoise> (official Xiph.Org repository)
- **Pinned source revision:** `70f1d256acd4b34a572f999a05c87bf00b67730d`
- **Pinned pretrained-model SHA-256:** `0a8755f8e2d834eff6a54714ecc7d75f9932e845df35f8b59bc52a7cfe6e8b37`
- **Pretrained model variant:** Official regular (larger) default model, not the optional little model.
- **Native code license:** BSD 3-Clause (see the source repository's `COPYING`)
- **Purpose:** Optional real-time noise suppression for live microphone broadcasts.
  MP3 recasts and listener playback do not use RNNoise.

OpenWave P2P Radio builds the pinned native source with `.github/scripts/prepare-rnnoise.ps1`.
The CMake overlay leaves upstream files unchanged, includes the upstream x64
SIMD kernels and dispatch table, and replaces the upstream CPU selector with
an OpenWave-owned, OS-aware implementation. ARM64 builds use baseline NEON,
with a build-local compiler compatibility mechanism for MSVC ARM64.

The OpenWave-specific integration, CPU feature detection, compiler compatibility
mechanisms, build configuration, and regression tests are copyright of
Steven Jenkins De Haro and are governed by OpenWave P2P Radio's GNU General
Public License v3.0. The original RNNoise implementation retains its upstream
BSD 3-Clause license and copyright notices.

See [OpenWave.NativeRNNoise](src/OpenWave.NativeRNNoise/README.md) for the
implementation ownership table and the
[RNNoise Build Guide](docs/technical/RNNOISE-BUILD.md) for native build and test
instructions.

The script stages the platform's `rnnoise.dll`, `librnnoise.so`, or
`librnnoise.dylib` and copies the source's `COPYING` verbatim as
`RNNOISE-LICENSE.txt`. **Keep that license notice with every distributed
package containing the RNNoise native library.** The native code's BSD
license permits use and redistribution subject to the notices and conditions
reproduced below. Do not imply endorsement by Xiph.Org or its contributors.

### Pretrained model included in the native library

The official Xiph.Org Git checkout does **not** contain the trained weights.
During native preparation, `.github/scripts/prepare-rnnoise.ps1` downloads the model
archive corresponding to upstream `model_version` from `media.xiph.org`,
verifies its SHA-256 digest against the pinned value, and extracts generated
`src/rnnoise_data.c` and `.h`. The project's CMake overlay compiles these weights
into the shared RNNoise library. Users therefore need **no separate weights
file or download at runtime**. OpenWave P2P Radio requests that built-in model by
passing a null model pointer to `rnnoise_create`.

**Model licensing caution:** The license status of the embedded pretrained
model weights has not been independently established from a separate model
license notice. The BSD notice reproduced here is the native source's
`COPYING`. This file does not assert that the weights are separately licensed
under identical terms. Confirm the rights for the model included in this
pinned model archive before publicly redistributing native builds.

### RNNoise BSD 3-Clause copyright and license notice

Reproduced from `COPYING` in the pinned build source:

```text
Copyright (c) 2007-2017, 2024 Jean-Marc Valin
Copyright (c) 2023 Amazon
Copyright (c) 2017, Mozilla
Copyright (c) 2005-2017, Xiph.Org Foundation
Copyright (c) 2003-2004, Mark Borgerding

Redistribution and use in source and binary forms, with or without
modification, are permitted provided that the following conditions are
met:

- Redistributions of source code must retain the above copyright
notice, this list of conditions and the following disclaimer.

- Redistributions in binary form must reproduce the above copyright
notice, this list of conditions and the following disclaimer in the
documentation and/or other materials provided with the distribution.

- Neither the name of the Xiph.Org Foundation nor the names of its
contributors may be used to endorse or promote products derived from
this software without specific prior written permission.

THIS SOFTWARE IS PROVIDED BY THE COPYRIGHT HOLDERS AND CONTRIBUTORS
``AS IS'' AND ANY EXPRESS OR IMPLIED WARRANTIES, INCLUDING, BUT NOT
LIMITED TO, THE IMPLIED WARRANTIES OF MERCHANTABILITY AND FITNESS FOR
A PARTICULAR PURPOSE ARE DISCLAIMED.  IN NO EVENT SHALL THE FOUNDATION
OR CONTRIBUTORS BE LIABLE FOR ANY DIRECT, INDIRECT, INCIDENTAL,
SPECIAL, EXEMPLARY, OR CONSEQUENTIAL DAMAGES (INCLUDING, BUT NOT
LIMITED TO, PROCUREMENT OF SUBSTITUTE GOODS OR SERVICES; LOSS OF USE,
DATA, OR PROFITS; OR BUSINESS INTERRUPTION) HOWEVER CAUSED AND ON ANY
THEORY OF LIABILITY, WHETHER IN CONTRACT, STRICT LIABILITY, OR TORT
(INCLUDING NEGLIGENCE OR OTHERWISE) ARISING IN ANY WAY OUT OF THE USE
OF THIS SOFTWARE, EVEN IF ADVISED OF THE POSSIBILITY OF SUCH DAMAGE.
```
