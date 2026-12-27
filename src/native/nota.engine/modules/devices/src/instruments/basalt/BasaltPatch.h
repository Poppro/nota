// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.
//
// Nota Basalt — the patch as the render reads it: parameters decoded once a block, and the routes
// that are really connected.
#pragma once
#include "BasaltMotion.h"
#include "BasaltParams.h"
#include <algorithm>
#include <array>
#include <cstddef>
#include <cstdint>

namespace nota::basalt {
using TargetValues = std::array<float, kTargets>;
using SourceValues = std::array<float, kSources>;

struct RouteSpec {
    int32_t source = 0, target = 0;
    float amount = 0.0f;
};

struct Patch {
    TargetValues base{}; // the knobs, 0…1, by target
    std::array<RouteSpec, kRoutes> routes{};
    int32_t routeCount = 0;
    std::array<int32_t, kOscs> table{}, mode{};
    std::array<bool, kOscs> below{}; // an oscillator under the note keeps one voice, so the bass stays mono
    int32_t crossInto = 0;
    std::array<int32_t, kFilters> filter{};
    std::array<int32_t, kInserts> insert{};
    std::array<int32_t, kSpaces> space{};
    std::array<EnvSpec, kEnvs> env{};
    std::array<MoverSpec, kMovers> mover{};
    SourceValues fixed{}; // macros and the wheel; the rest is the voice's
    double glide = 0.0;
    bool mono = false;
    float volume = 1.0f, bendRange = 2.0f;

    // Every knob with what is routed to it, 0…1.
    TargetValues mix(const SourceValues& from) const {
        TargetValues v = base;
        for (int32_t i = 0; i < routeCount; ++i) {
            const RouteSpec& r = routes[static_cast<std::size_t>(i)];
            v[static_cast<std::size_t>(r.target)] += r.amount * from[static_cast<std::size_t>(r.source)];
        }
        for (float& x : v) x = std::clamp(x, 0.0f, 1.0f);
        return v;
    }
};

inline constexpr int32_t kChunk = 16; // samples between two looks at the modulation

inline float value(const TargetValues& v, int32_t param) {
    return v[static_cast<std::size_t>(targetOf(param))];
}
} // namespace nota::basalt
