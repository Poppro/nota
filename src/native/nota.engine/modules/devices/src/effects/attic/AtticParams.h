// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.
//
// Nota Attic parameters (specs/153). The order is the saved layout and the automation index:
// append only. Values are in their own units; each stage has a switch and an amount in %.
#pragma once
#include <algorithm>
#include <array>
#include <cmath>
#include <cstddef>
#include <cstdint>

namespace nota::devices::attic {
enum Param : int32_t {
    Age, // 0…200 %: scales every stage's amounts
    DryWet,
    Drive,
    Gain,
    WarbleOn,
    Wow,
    Flutter,
    Speed,
    Uneven,
    Stereo,
    DustOn,
    Crackle,
    Hiss,
    Hum,
    Duck,
    SamplerOn,
    Crush,
    Bits,
    Rate,
    DropoutsOn,
    Depth,
    Often,
    Length,
    TapeStop,
    RoomOn,
    Room,
    Size,
    Dark,
    ToneOn,
    Close,
    Highs,
    Lows,
    Bump,
    View, // card size, not sound: 0 = L, 1 = S
    Count
};

struct Spec {
    const char* name;
    float min;
    float max;
    float initial;
    int32_t steps; // 0 = continuous, else the number of discrete values
};

// The defaults are the mockup's Study tape.
inline constexpr std::array<Spec, Count> specs{{
    {"Age", 0.0f, 200.0f, 100.0f, 0},
    {"Dry/Wet", 0.0f, 100.0f, 100.0f, 0},
    {"Drive", 0.0f, 100.0f, 20.0f, 0},
    {"Gain", -9.0f, 9.0f, 0.0f, 0},
    {"Warble On", 0.0f, 1.0f, 1.0f, 2},
    {"Wow", 0.0f, 100.0f, 45.0f, 0},
    {"Flutter", 0.0f, 100.0f, 20.0f, 0},
    {"Speed", 0.2f, 3.0f, 0.8f, 0},
    {"Uneven", 0.0f, 100.0f, 55.0f, 0},
    {"Stereo", 0.0f, 100.0f, 25.0f, 0},
    {"Dust On", 0.0f, 1.0f, 1.0f, 2},
    {"Crackle", 0.0f, 100.0f, 40.0f, 0},
    {"Hiss", 0.0f, 100.0f, 25.0f, 0},
    {"Hum", 0.0f, 100.0f, 0.0f, 0},
    {"Duck", 0.0f, 100.0f, 50.0f, 0},
    {"Sampler On", 0.0f, 1.0f, 1.0f, 2},
    {"Crush", 0.0f, 100.0f, 55.0f, 0},
    {"Bits", 6.0f, 16.0f, 10.0f, 11},
    {"Rate", 6000.0f, 44100.0f, 13300.0f, 0},
    {"Dropouts On", 0.0f, 1.0f, 0.0f, 2},
    {"Depth", 0.0f, 100.0f, 60.0f, 0},
    {"Often", 0.0f, 100.0f, 30.0f, 0},
    {"Length", 30.0f, 330.0f, 120.0f, 0},
    {"Tape Stop", 0.0f, 1.0f, 0.0f, 2},
    {"Room On", 0.0f, 1.0f, 1.0f, 2},
    {"Room", 0.0f, 100.0f, 30.0f, 0},
    {"Size", 0.0f, 100.0f, 35.0f, 0},
    {"Dark", 0.0f, 100.0f, 70.0f, 0},
    {"Tone On", 0.0f, 1.0f, 1.0f, 2},
    {"Close", 0.0f, 100.0f, 60.0f, 0},
    {"Highs", 1200.0f, 16000.0f, 5000.0f, 0},
    {"Lows", 20.0f, 500.0f, 60.0f, 0},
    {"Bump", 0.0f, 100.0f, 20.0f, 0},
    {"View", 0.0f, 1.0f, 0.0f, 2},
}};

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
} // namespace nota::devices::attic
