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

#include "rnnoise.h"
#include <math.h>
#include <stdio.h>
#include <stdlib.h>

#define FRAME_SAMPLES 480
#define FRAME_COUNT 32

static void fill_input(float input[FRAME_SAMPLES], int frame) {
    for (int i = 0; i < FRAME_SAMPLES; ++i) {
        // Deterministic PCM16-scale signal, not normalized [-1, 1] floats.
        const int phase = (frame * FRAME_SAMPLES + i) % 133;
        input[i] = (float)((phase - 66) * 120);
    }
}

static int process_signal(DenoiseState *state) {
    float input[FRAME_SAMPLES];
    float output[FRAME_SAMPLES];
    int nonzero = 0;

    for (int frame = 0; frame < FRAME_COUNT; ++frame) {
        fill_input(input, frame);

        for (int i = 0; i < FRAME_SAMPLES; ++i) {
            output[i] = NAN;
        }

        const float vad = rnnoise_process_frame(state, output, input);

        if (!isfinite(vad) || vad < 0.0f || vad > 1.0f) {
            fprintf(stderr, "Invalid RNNoise VAD at frame %d\n", frame);

            return 0;
        }

        for (int i = 0; i < FRAME_SAMPLES; ++i) {
            if (!isfinite(output[i])) {
                fprintf(stderr, "Invalid RNNoise output at frame %d sample %d\n", frame, i);

                return 0;
            }

            nonzero |= output[i] != 0.0f;
        }
    }

    return nonzero;
}

int main(void) {
    if (rnnoise_get_frame_size() != FRAME_SAMPLES) {
        fputs("Unexpected RNNoise frame size\n", stderr);

        return EXIT_FAILURE;
    }

    DenoiseState *state = rnnoise_create(NULL);

    if (state == NULL) {
        fputs("RNNoise built-in model initialization failed\n", stderr);

        return EXIT_FAILURE;
    }

    const int valid = process_signal(state);
    rnnoise_destroy(state);

    if (!valid) {
        fputs("RNNoise smoke test failed\n", stderr);

        return EXIT_FAILURE;
    }

    puts("RNNoise API smoke passed (32 frames, embedded model)");

    return EXIT_SUCCESS;
}
