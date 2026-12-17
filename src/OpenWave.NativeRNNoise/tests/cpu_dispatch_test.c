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
#include <stdio.h>
#include <stdlib.h>
#include <string.h>

#define BIT(n) (UINT32_C(1) << (n))
#define SSE41_BITS (BIT(0) | BIT(9) | BIT(19))
#define AVX_BITS (BIT(12) | BIT(20) | BIT(22) | BIT(23) | BIT(26) | BIT(27) | BIT(28) | BIT(29))
#define LEAF1_BITS (SSE41_BITS | AVX_BITS)
#define LEAF7_BITS (BIT(3) | BIT(5) | BIT(8))
#define EXT_LEAF UINT32_C(0x80000001)

typedef struct {
    const char *name;
    uint32_t max_leaf;
    uint32_t leaf1;
    uint32_t leaf7;
    uint32_t max_extended_leaf;
    uint32_t extended_features;
    uint64_t xcr0;
    int expected_xcr0_calls;
    RnnoiseArch expected;
} DispatchCase;

static const DispatchCase *current;
static int xcr0_calls;
static int unexpected_leaf;

static void fake_cpuid(uint32_t leaf, uint32_t registers[4]) {
    memset(registers, 0, 4 * sizeof(*registers));

    switch (leaf) {
        case 0:
            registers[0] = current->max_leaf;
            break;
        case 1:
            unexpected_leaf |= current->max_leaf < 1;
            registers[2] = current->leaf1;
            break;
        case 7:
            unexpected_leaf |= current->max_leaf < 7;
            registers[1] = current->leaf7;
            break;
        case UINT32_C(0x80000000):
            registers[0] = current->max_extended_leaf;
            break;
        case EXT_LEAF:
            unexpected_leaf |= current->max_extended_leaf < EXT_LEAF;
            registers[2] = current->extended_features;
            break;
        default:
            unexpected_leaf = 1;
            break;
    }
}

static uint64_t fake_xcr0(void) {
    ++xcr0_calls;

    return current->xcr0;
}

static int verify(const DispatchCase *test) {
    current = test;
    xcr0_calls = 0;
    unexpected_leaf = 0;

    const RnnoiseArch actual = openwave_select_arch(fake_cpuid, fake_xcr0);

    if (actual != test->expected || xcr0_calls != test->expected_xcr0_calls || unexpected_leaf) {
        fprintf(stderr, "%s: tier=%d expected=%d, XGETBV calls=%d expected=%d, unexpected CPUID=%d\n",
            test->name, actual, test->expected, xcr0_calls, test->expected_xcr0_calls, unexpected_leaf);

        return 0;
    }

    return 1;
}

int main(void) {
    static const DispatchCase cases[] = {
        { "no leaf 1", 0, 0, 0, 0, 0, 0, 0, RNNOISE_ARCH_SSE2 },
        { "SSE2 only", 1, 0, 0, 0, 0, 0, 0, RNNOISE_ARCH_SSE2 },
        { "no SSSE3", 7, LEAF1_BITS & ~BIT(9), LEAF7_BITS, EXT_LEAF, BIT(5), 6, 0, RNNOISE_ARCH_SSE2 },
        { "no SSE3", 7, LEAF1_BITS & ~BIT(0), LEAF7_BITS, EXT_LEAF, BIT(5), 6, 0, RNNOISE_ARCH_SSE2 },
        { "no SSE4.1", 7, LEAF1_BITS & ~BIT(19), LEAF7_BITS, EXT_LEAF, BIT(5), 6, 0, RNNOISE_ARCH_SSE2 },
        { "SSE4.1", 1, SSE41_BITS, 0, 0, 0, 0, 0, RNNOISE_ARCH_SSE41 },
        { "no AVX", 7, LEAF1_BITS & ~BIT(28), LEAF7_BITS, EXT_LEAF, BIT(5), 6, 0, RNNOISE_ARCH_SSE41 },
        { "no FMA", 7, LEAF1_BITS & ~BIT(12), LEAF7_BITS, EXT_LEAF, BIT(5), 6, 0, RNNOISE_ARCH_SSE41 },
        { "no XSAVE", 7, LEAF1_BITS & ~BIT(26), LEAF7_BITS, EXT_LEAF, BIT(5), 6, 0, RNNOISE_ARCH_SSE41 },
        { "no OSXSAVE", 7, LEAF1_BITS & ~BIT(27), LEAF7_BITS, EXT_LEAF, BIT(5), 6, 0, RNNOISE_ARCH_SSE41 },
        { "no SSE4.2", 7, LEAF1_BITS & ~BIT(20), LEAF7_BITS, EXT_LEAF, BIT(5), 6, 0, RNNOISE_ARCH_SSE41 },
        { "no MOVBE", 7, LEAF1_BITS & ~BIT(22), LEAF7_BITS, EXT_LEAF, BIT(5), 6, 0, RNNOISE_ARCH_SSE41 },
        { "no POPCNT", 7, LEAF1_BITS & ~BIT(23), LEAF7_BITS, EXT_LEAF, BIT(5), 6, 0, RNNOISE_ARCH_SSE41 },
        { "no F16C", 7, LEAF1_BITS & ~BIT(29), LEAF7_BITS, EXT_LEAF, BIT(5), 6, 0, RNNOISE_ARCH_SSE41 },
        { "no saved state", 7, LEAF1_BITS, LEAF7_BITS, EXT_LEAF, BIT(5), 0, 1, RNNOISE_ARCH_SSE41 },
        { "no XMM state", 7, LEAF1_BITS, LEAF7_BITS, EXT_LEAF, BIT(5), 4, 1, RNNOISE_ARCH_SSE41 },
        { "no YMM state", 7, LEAF1_BITS, LEAF7_BITS, EXT_LEAF, BIT(5), 2, 1, RNNOISE_ARCH_SSE41 },
        { "no leaf 7", 6, LEAF1_BITS, LEAF7_BITS, EXT_LEAF, BIT(5), 6, 1, RNNOISE_ARCH_SSE41 },
        { "no AVX2", 7, LEAF1_BITS, LEAF7_BITS & ~BIT(5), EXT_LEAF, BIT(5), 6, 1, RNNOISE_ARCH_SSE41 },
        { "no BMI1", 7, LEAF1_BITS, LEAF7_BITS & ~BIT(3), EXT_LEAF, BIT(5), 6, 1, RNNOISE_ARCH_SSE41 },
        { "no BMI2", 7, LEAF1_BITS, LEAF7_BITS & ~BIT(8), EXT_LEAF, BIT(5), 6, 1, RNNOISE_ARCH_SSE41 },
        { "no extended leaf", 7, LEAF1_BITS, LEAF7_BITS, EXT_LEAF - 1, 0, 6, 1, RNNOISE_ARCH_SSE41 },
        { "no LZCNT", 7, LEAF1_BITS, LEAF7_BITS, EXT_LEAF, 0, 6, 1, RNNOISE_ARCH_SSE41 },
        { "AVX2 + FMA", 7, LEAF1_BITS, LEAF7_BITS, EXT_LEAF, BIT(5), 7, 1, RNNOISE_ARCH_AVX2 }
    };

    int valid = 1;

    for (size_t i = 0; i < sizeof(cases) / sizeof(cases[0]); ++i) {
        valid &= verify(&cases[i]);
    }

    const int host = rnn_select_arch();

    printf("RNNoise host tier: %d (0=SSE2, 1=SSE4.1, 2=AVX2+FMA)\n", host);

    return valid && host >= RNNOISE_ARCH_SSE2 && host <= RNNOISE_ARCH_AVX2 ? EXIT_SUCCESS : EXIT_FAILURE;
}
