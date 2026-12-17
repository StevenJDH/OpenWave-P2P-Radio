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

#include "cpu_dispatch.h"

#if defined(_MSC_VER)
#include <intrin.h>
#include <immintrin.h>
#else
#include <cpuid.h>
#endif

#define BIT(n) (UINT32_C(1) << (n))

// CPUID leaf 1 ECX: SSE3, SSSE3, SSE4.1.
#define SSE41_FEATURES (BIT(0) | BIT(9) | BIT(19))

/*
 * Leaf 1 ECX: FMA, SSE4.2, MOVBE, POPCNT, XSAVE, OSXSAVE, AVX, F16C.
 * MSVC /arch:AVX2 may also emit instructions from the x86-64-v3 feature set;
 * conservatively require the same set on every compiler.
 */
#define AVX_FEATURES (BIT(12) | BIT(20) | BIT(22) | BIT(23) | BIT(26) | BIT(27) | BIT(28) | BIT(29))

/* Leaf 7 EBX: BMI1, AVX2, BMI2. */
#define AVX2_FEATURES (BIT(3) | BIT(5) | BIT(8))

#define EXTENDED_FEATURES_LEAF UINT32_C(0x80000001)
#define LZCNT_FEATURE BIT(5)
#define XMM_YMM_STATE UINT64_C(0x6)

static int has_features(uint32_t actual, uint32_t required) {
    return (actual & required) == required;
}

static int has_avx2_features(ReadCpuid cpuid, uint32_t max_leaf) {
    uint32_t registers[4];

    if (max_leaf < 7) {
        return 0;
    }

    cpuid(7, registers);

    if (!has_features(registers[1], AVX2_FEATURES)) {
        return 0;
    }

    cpuid(UINT32_C(0x80000000), registers);

    if (registers[0] < EXTENDED_FEATURES_LEAF) {
        return 0;
    }

    cpuid(EXTENDED_FEATURES_LEAF, registers);

    return has_features(registers[2], LZCNT_FEATURE);
}

RnnoiseArch openwave_select_arch(ReadCpuid cpuid, ReadXcr0 xcr0) {
    uint32_t registers[4];

    cpuid(0, registers);

    const uint32_t max_leaf = registers[0];

    if (max_leaf < 1) {
        return RNNOISE_ARCH_SSE2;
    }

    cpuid(1, registers);

    if (!has_features(registers[2], SSE41_FEATURES)) {
        return RNNOISE_ARCH_SSE2;
    }

    if (!has_features(registers[2], AVX_FEATURES)) {
        return RNNOISE_ARCH_SSE41;
    }

    /*
     * XGETBV itself is unsafe unless CPUID reports XSAVE and OSXSAVE.
     * Require both XMM and YMM state enabled before running AVX code.
     */
    if ((xcr0() & XMM_YMM_STATE) != XMM_YMM_STATE) {
        return RNNOISE_ARCH_SSE41;
    }

    if (!has_avx2_features(cpuid, max_leaf)) {
        return RNNOISE_ARCH_SSE41;
    }

    return RNNOISE_ARCH_AVX2;
}

static void read_cpuid(uint32_t leaf, uint32_t registers[4]) {
#if defined(_MSC_VER)
    int values[4];

    __cpuidex(values, (int)leaf, 0);

    for (int i = 0; i < 4; ++i) {
        registers[i] = (uint32_t)values[i];
    }
#else
    __cpuid_count(leaf, 0, registers[0], registers[1], registers[2], registers[3]);
#endif
}

static uint64_t read_xcr0(void) {
#if defined(_MSC_VER)
    return _xgetbv(0);
#else
    uint32_t low, high;

    // Compile the detector for SSE2. Do not enable AVX just for XGETBV.
    __asm__ volatile ("xgetbv" : "=a"(low), "=d"(high) : "c"(0));

    return ((uint64_t)high << 32) | low;
#endif
}

int rnn_select_arch(void) {
    return (int)openwave_select_arch(read_cpuid, read_xcr0);
}
