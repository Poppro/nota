// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.
//
// Nota Basalt — the wavetables. See BasaltTables.h.
#include "BasaltTables.h"
#include "BasaltParams.h"
#include <nota/math/Constants.h>
#include <nota/math/Fft.h>
#include <algorithm>
#include <cmath>
#include <cstddef>
#include <cstdint>
#include <vector>

namespace nota::basalt {
double partial(int32_t table, int32_t n, double w) {
    const double x = n;
    const auto hump = [](double d) { return std::exp(-d * d); };
    switch (table) {
    case 0: return (n % 2 != 0 ? 1.0 : 1.0 - w) / x; // Edge: saw … square
    case 1:                                          // Throat: a peak that climbs the partials
        return (n == 1 ? 0.55 : 0.0) + hump((x - 2.0 - w * 20.0) / (1.6 + w * 3.0)) * 0.8 + 0.25 / (x * x);
    case 2: // Glass: a few far-apart partials
        for (const int32_t only : {1, 2, 3, 5, 8, 13, 21})
            if (n == only) return hump((std::log2(x) - w * 4.0) / 1.1) * 0.7;
        return 0.0;
    case 3: return std::sin(math::pi<double> * x * (0.5 - w * 0.45)) / x; // Reed: a narrowing pulse
    default:                                                              // Grit: uneven teeth
        return std::cos(x * (1.0 + w * 3.1)) / std::pow(x, 0.85) * (n % 3 != 0 ? 1.0 : 0.3);
    }
}

const Tables& Tables::shared() {
    static const Tables tables;
    return tables;
}

Tables::Tables() : data_(static_cast<std::size_t>(kTables * kLevels * kFrames) * (kSize + 1)) {
    math::RealFft fft(kSize);
    std::vector<float> re(kSize / 2), im(kSize / 2), wave(kSize);
    for (int32_t t = 0; t < kTables; ++t)
        for (int32_t f = 0; f < kFrames; ++f) {
            const double w = static_cast<double>(f) / (kFrames - 1);
            float gain = 1.0f;
            for (int32_t l = 0; l < kLevels; ++l) {
                std::ranges::fill(re, 0.0f);
                std::ranges::fill(im, 0.0f);
                for (int32_t n = 1; n <= (kHarmonics >> l); ++n)
                    im[static_cast<std::size_t>(n)] = -static_cast<float>(partial(t, n, w));
                fft.inverse(re.data(), im.data(), wave.data());
                // The full cycle sets the level of all its copies, so changing copies is not heard.
                if (l == 0) {
                    float peak = 1e-9f;
                    for (const float v : wave) peak = std::max(peak, std::fabs(v));
                    gain = 1.0f / peak;
                }
                float* out = data_.data() + (static_cast<std::ptrdiff_t>(t * kLevels + l) * kFrames + f) * (kSize + 1);
                for (int32_t i = 0; i <= kSize; ++i) out[i] = wave[static_cast<std::size_t>(i % kSize)] * gain;
            }
        }
}
} // namespace nota::basalt
