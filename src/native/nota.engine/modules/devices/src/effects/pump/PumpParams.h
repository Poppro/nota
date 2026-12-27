// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.

// Nota Pump parameters (specs/152). The order is the saved layout and the automation index:
// append only. Values are in their own units.
#pragma once
#include <algorithm>
#include <array>
#include <cmath>
#include <cstddef>
#include <cstdint>

namespace nota::devices::pump {
enum Param : int32_t {
    DryWet,   // 0…100 %: how far the curve pulls the volume down
    Curve,    // 0…15, PumpCurves.h
    Slope,    // −100…100: the volume comes back sooner / later
    Length,   // 0 = 1/8, 1 = 1/4, 2 = 1/2, 3 = 1/1
    Trigger,  // 0 = Beat (the song), 1 = Audio (hits in the key)
    Sens,     // 0…100 %, Audio only
    Loop,     // Audio only: repeat the curve until the next hit
    LowsOnly, // duck only what is under Split
    Split,    // 40…1000 Hz
    View,     // card size, not sound: 0 = L, 1 = S
    Count
};

struct Spec {
    const char* name;
    float min;
    float max;
    float initial;
    int32_t steps; // 0 = continuous, else the number of discrete values
};

inline constexpr int32_t kCurves = 16;
inline constexpr std::array<Spec, Count> specs{{
    {"Dry/Wet", 0.0f, 100.0f, 100.0f, 0},
    {"Curve", 0.0f, 15.0f, 0.0f, kCurves},
    {"Slope", -100.0f, 100.0f, 0.0f, 0},
    {"Length", 0.0f, 3.0f, 1.0f, 4},
    {"Trigger", 0.0f, 1.0f, 0.0f, 2},
    {"Sensitivity", 0.0f, 100.0f, 60.0f, 0},
    {"Loop", 0.0f, 1.0f, 0.0f, 2},
    {"Lows Only", 0.0f, 1.0f, 0.0f, 2},
    {"Split", 40.0f, 1000.0f, 180.0f, 0},
    {"View", 0.0f, 1.0f, 0.0f, 2},
}};
inline constexpr std::array<double, 4> kLengthBeats{0.5, 1.0, 2.0, 4.0};

inline const Spec& spec(int32_t i) {
    return specs[static_cast<std::size_t>(i)];
}

// Clamps to the range, rounds a discrete parameter, and puts a non-finite value back to
// the default.
inline float sanitize(int32_t i, float v) {
    const Spec& s = spec(i);
    if (!std::isfinite(v)) return s.initial;
    const float c = std::clamp(v, s.min, s.max);
    return s.steps > 0 ? std::round(c) : c;
}

inline bool isOn(float v) {
    return v >= 0.5f;
}
} // namespace nota::devices::pump
