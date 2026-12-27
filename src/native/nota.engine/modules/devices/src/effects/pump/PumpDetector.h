// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.

// Nota Pump's hit detector: a fast follower against a slow one, so it hears a hit by how sharply
// the key rises, not by how loud it is. It answers on the sample the rise passes the threshold
// and re-arms once the fast follower has fallen back.
#pragma once
#include <algorithm>
#include <cmath>
#include <cstdint>

namespace nota::devices::pump {
class HitDetector {
  public:
    void setSampleRate(double sr) {
        fastUp_ = coef(sr, 0.3);
        fastDown_ = coef(sr, 25.0);
        slowUp_ = coef(sr, 40.0);
        slowDown_ = coef(sr, 90.0);
        hold_ = static_cast<int32_t>(std::lround(sr * 0.05));
        reset();
    }
    void reset() {
        fast_ = slow_ = 0.0f;
        wait_ = 0;
        armed_ = true;
    }
    // 0…1: 1 hears quiet and soft hits, 0 only strong ones.
    void setSensitivity(float s) {
        ratio_ = 5.0f - 3.6f * s;
        floor_ = std::pow(10.0f, (-18.0f - 42.0f * s) * 0.05f);
    }
    bool step(float level) {
        fast_ += (level > fast_ ? fastUp_ : fastDown_) * (level - fast_);
        if (wait_ > 0) --wait_;
        const bool over = fast_ > floor_ && fast_ > slow_ * ratio_;
        if (!over && fast_ < std::max(slow_ * 1.25f, floor_)) armed_ = true;
        const bool hit = over && armed_ && wait_ == 0;
        if (hit) {
            armed_ = false;
            wait_ = hold_;
        }
        slow_ += (fast_ > slow_ ? slowUp_ : slowDown_) * (fast_ - slow_);
        return hit;
    }

  private:
    static float coef(double sr, double ms) { return static_cast<float>(1.0 - std::exp(-1000.0 / (ms * sr))); }
    float fastUp_ = 1.0f, fastDown_ = 1.0f, slowUp_ = 1.0f, slowDown_ = 1.0f;
    float ratio_ = 2.0f, floor_ = 0.01f, fast_ = 0.0f, slow_ = 0.0f;
    int32_t hold_ = 2400, wait_ = 0;
    bool armed_ = true;
};
} // namespace nota::devices::pump
