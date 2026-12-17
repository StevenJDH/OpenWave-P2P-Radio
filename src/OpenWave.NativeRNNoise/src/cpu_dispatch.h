/*
 * This file is part of OpenWave P2P Radio <https://github.com/StevenJDH/OpenWave-P2P-Radio>.
 * Copyright (C) 2026-2027 Steven Jenkins De Haro.
 *
 * OpenWave P2P Radio is free software: you can redistribute it and/or modify
 * it under the terms of the GNU General Public License as published by
 * the Free Software Foundation, either version 3 of the License, or
 * (at your option) any later version.
 *
 * OpenWave P2P Radio is distributed in the hope that it will be useful,
 * but WITHOUT ANY WARRANTY; without even the implied warranty of
 * MERCHANTABILITY or FITNESS FOR A PARTICULAR PURPOSE.  See the
 * GNU General Public License for more details.
 *
 * You should have received a copy of the GNU General Public License
 * along with OpenWave P2P Radio.  If not, see <http://www.gnu.org/licenses/>.
 */

#ifndef OPENWAVE_RNNOISE_CPU_DISPATCH_H
#define OPENWAVE_RNNOISE_CPU_DISPATCH_H

#include <stdint.h>

// These values match the pinned upstream x86_dnn_map.c dispatch table.
typedef enum {
    RNNOISE_ARCH_SSE2 = 0,
    RNNOISE_ARCH_SSE41 = 1,
    RNNOISE_ARCH_AVX2 = 2
} RnnoiseArch;

typedef void (*ReadCpuid)(uint32_t leaf, uint32_t registers[4]);
typedef uint64_t (*ReadXcr0)(void);

RnnoiseArch openwave_select_arch(ReadCpuid cpuid, ReadXcr0 xcr0);
int rnn_select_arch(void);

#endif
