// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.

// The sixteen volume curves of Nota Pump: gain 0…1 over the phase 0…1 of one Length. Nota's own
// shapes, written as formulas; the card draws the same ones (PumpViews.cs, checked by the smoke
// test through deviceText).
#pragma once
#include "PumpParams.h"
#include <nota/math/Constants.h>
#include <algorithm>
#include <array>
#include <cmath>
#include <cstddef>
#include <cstdint>

namespace nota::devices::pump {
inline double clamp01(double x) {
    return std::clamp(x, 0.0, 1.0);
}
inline double smooth(double x) {
    const double c = clamp01(x);
    return c * c * (3.0 - 2.0 * c);
}
// 0 before `from`, 1 after `to`, bent by `power`.
inline double rise(double t, double from, double to, double power = 1.0) {
    const double x = clamp01((t - from) / (to - from));
    return power == 1.0 ? x : std::pow(x, power);
}

inline double curveGain(int32_t curve, double t) {
    constexpr double pi = math::pi<double>;
    const double p = clamp01(t);
    switch (std::clamp(curve, 0, kCurves - 1)) {
    case 0: return smooth(rise(p, 0.04, 0.72));             // Classic
    case 1: return smooth(rise(p, 0.02, 0.34));             // Tight
    case 2: return std::sin(pi / 2.0 * rise(p, 0.0, 0.85)); // Round
    case 3: return rise(p, 0.05, 1.0, 2.6);                 // Late
    case 4: return p;                                       // Ramp
    case 5: return smooth(rise(p, 0.3, 0.7));               // Hold
    case 6: return rise(p, 0.22, 0.27);                     // Snap
    case 7: return rise(p, 0.48, 0.52);                     // Half
    case 8: return 0.5 + 0.5 * smooth(rise(p, 0.03, 0.6));  // Shallow
    case 9: {                                               // Dip
        const double x = (p - 0.12) / 0.11;
        return 1.0 - 0.85 * std::exp(-x * x);
    }
    case 10: return 0.5 - 0.5 * std::cos(2.0 * pi * p); // Valley
    case 11:                                            // Double
        return p < 0.5 ? 0.75 * smooth(rise(p, 0.02, 0.4)) * (1.0 - rise(p, 0.46, 0.5)) : smooth(rise(p, 0.52, 0.95));
    case 12: { // Triplet
        const double x = p * 3.0 - std::floor(p * 3.0);
        return smooth(rise(x, 0.05, 0.8)) * (1.0 - rise(x, 0.95, 1.0));
    }
    case 13: return std::min(1.0, std::floor(p * 4.0) / 3.0); // Stairs
    case 14:                                                  // Bounce
        return std::min(1.0, 1.0 - std::exp(-4.2 * p) * std::fabs(std::cos(2.5 * pi * p)));
    default: return rise(p, 0.1, 0.85, 1.6) * (1.0 - 0.75 * rise(p, 0.88, 1.0)); // Swell
    }
}

// One curve bent by Slope, sampled once per change so the audio loop only reads a table.
class CurveTable {
  public:
    static constexpr int32_t kPoints = 1024;

    void set(int32_t curve, float slope) {
        if (curve == curve_ && slope == slope_) return;
        curve_ = curve;
        slope_ = slope;
        const double bend = std::exp2(static_cast<double>(slope) / 50.0);
        for (int32_t i = 0; i < kPoints; ++i)
            gain_[static_cast<std::size_t>(i)] =
                static_cast<float>(curveGain(curve, std::pow((i + 0.5) / kPoints, bend)));
    }

    // Read inside one pass: the last point holds, so the end of a pass never blends into its start.
    float at(double phase) const {
        const double x = clamp01(phase) * kPoints - 0.5;
        const auto i = static_cast<std::size_t>(std::clamp(x, 0.0, static_cast<double>(kPoints - 1)));
        const std::size_t j = std::min<std::size_t>(i + 1, kPoints - 1);
        const auto f = static_cast<float>(clamp01(x - static_cast<double>(i)));
        return gain_[i] + f * (gain_[j] - gain_[i]);
    }

  private:
    std::array<float, kPoints> gain_{};
    int32_t curve_ = -1;
    float slope_ = 0.0f;
};
} // namespace nota::devices::pump
