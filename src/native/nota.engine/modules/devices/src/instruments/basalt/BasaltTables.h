// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.
//
// Nota Basalt — the five wavetables. Each is a formula for its partials along Position, turned into
// single cycles once per process, with a copy for every octave that leaves out what would alias.
#pragma once
#include "BasaltParams.h"
#include <algorithm>
#include <cmath>
#include <cstddef>
#include <cstdint>
#include <vector>

namespace nota::basalt {
class Tables {
  public:
    static constexpr int32_t kSize = 2048, kFrames = 17, kLevels = 10, kHarmonics = 512;

    // Built on first use, off the audio thread (the instrument's constructor asks for it).
    static const Tables& shared();

    // The copy for a phase step of `inc` cycles a sample.
    static int32_t levelFor(double inc) {
        // A little above half the rate is let through: it folds back above 16 kHz, unheard.
        const double most = 0.7 / std::max(inc, 1e-9);
        int32_t level = 0;
        while (level < kLevels - 1 && (kHarmonics >> level) > most) ++level;
        return level;
    }

    const float* level(int32_t table, int32_t level) const {
        return data_.data() + static_cast<std::ptrdiff_t>(table * kLevels + level) * kFrames * (kSize + 1);
    }

    // One sample at phase 0…1 and position 0…1 of a level.
    static float read(const float* level, double phase, float position) {
        const float f = position * (kFrames - 1);
        const int32_t frame = std::min(static_cast<int32_t>(f), kFrames - 2);
        const double x = phase * kSize;
        const auto i = static_cast<std::ptrdiff_t>(x);
        const auto r = static_cast<float>(x - static_cast<double>(i));
        const float* a = level + static_cast<std::ptrdiff_t>(frame) * (kSize + 1) + i;
        const float* b = a + kSize + 1;
        const float u = a[0] + (a[1] - a[0]) * r, v = b[0] + (b[1] - b[0]) * r;
        return u + (v - u) * (f - static_cast<float>(frame));
    }

  private:
    Tables();
    std::vector<float> data_;
};

// How strong partial n = 1, 2, 3… is at position w.
double partial(int32_t table, int32_t n, double w);

// Shape bends the way the cycle is read: Bend pulls its middle, Sync and Formant read it faster.
inline double warp(double phase, int32_t mode, double shape) {
    if (shape < 0.005) return phase;
    double p = 0.0;
    if (mode == 0) {
        const double k = 0.5 - shape * 0.42;
        p = phase < k ? phase / k * 0.5 : 0.5 + (phase - k) / (1.0 - k) * 0.5;
    } else if (mode == 1)
        p = phase * (1.0 + 3.0 * shape);
    else
        p = std::min(1.0, phase * (1.0 + 4.0 * shape));
    return p - std::floor(p);
}

// How much faster than the note the cycle is read, for picking the level.
inline double warpSpeed(int32_t mode, double shape) {
    if (mode == 0) return 1.0 + 0.5 * (0.5 / (0.5 - shape * 0.42) - 1.0);
    return 1.0 + (mode == 1 ? 3.0 : 4.0) * shape;
}
} // namespace nota::basalt
