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

// Check the actual compiler target and the baseline vector implementation.
#include "vec.h"

#if defined(OPENWAVE_X64)
#if (!defined(_M_X64) && !defined(__x86_64__)) || defined(_M_ARM64EC)
#error RNNoise RID requires a native x64 compiler target
#endif

#if !defined(__SSE2__) || defined(__SSSE3__) || defined(__SSE4_1__) || defined(__AVX__) || defined(__AVX2__)
#error RNNoise x64 baseline must use SSE2, not a higher ISA
#endif
#elif defined(OPENWAVE_ARM64)
#if !defined(_M_ARM64) && !defined(__aarch64__)
#error RNNoise RID requires an ARM64 compiler target
#endif

#if (!defined(__ARM_NEON) && !defined(__ARM_NEON__)) || defined(DISABLE_NEON) || defined(__ARM_FEATURE_DOTPROD)
#error RNNoise ARM64 baseline must use NEON without optional dot-product instructions
#endif
#else
#error RNNoise target architecture not configured
#endif

#ifdef NO_OPTIMIZATIONS
#error RNNoise unexpectedly selected the scalar vector implementation
#endif
