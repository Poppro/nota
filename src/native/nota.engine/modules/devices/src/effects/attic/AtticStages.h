// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.
//
// Nota Attic's sound stages after the tape: the old sampler, the dust, the closed-in tone and the
// small room. One of each per channel, but for the sampler's clock, which both share.
#pragma once
#include <nota/math/Constants.h>
#include <algorithm>
#include <array>
#include <cmath>
#include <cstddef>
#include <cstdint>
#include <vector>

namespace nota::devices::attic {
// A one-pole coefficient for a corner in Hz.
inline float onePole(double hz, double sr) {
    return static_cast<float>(1.0 - std::exp(-2.0 * math::pi<double> * std::min(hz, sr * 0.45) / sr));
}

// Keeps a sample until the old clock ticks, then rounds it to the old word length.
class OldSampler {
  public:
    void reset() {
        held_.fill(0.0f);
        clock_ = 1.0;
    }
    void set(double rate, double bits, double sr) {
        step_ = std::min(1.0, rate / sr);
        scale_ = static_cast<float>(std::exp2(bits - 1.0));
    }
    void process(float& l, float& r, float amount) {
        clock_ += step_;
        if (clock_ >= 1.0) {
            clock_ -= std::floor(clock_);
            held_ = {std::round(l * scale_) / scale_, std::round(r * scale_) / scale_};
        }
        l += amount * (held_[0] - l);
        r += amount * (held_[1] - r);
    }

  private:
    std::array<float, 2> held_{};
    double clock_ = 1.0, step_ = 1.0;
    float scale_ = 32768.0f;
};

// Crackle and hiss.
class Dust {
  public:
    void prepare(double sr, uint32_t seed) {
        fall_ = static_cast<float>(std::pow(0.86, 44100.0 / sr));
        perSample_ = 1.0 / sr;
        rng_ = seed;
        pop_ = hiss_ = 0.0f;
    }
    float next(float crackle, float hiss) {
        const float r = noise();
        const double chance = crackle > 0.0f ? (2.6 + 8.8 * static_cast<double>(crackle)) * perSample_ : 0.0;
        if ((static_cast<double>(noise()) + 1.0) * 0.5 < chance) pop_ = r * (0.2f + 0.8f * std::fabs(noise()));
        pop_ *= fall_;
        hiss_ += 0.5f * (r - hiss_);
        return crackle * pop_ * 0.9f + hiss * hiss_ * 0.09f;
    }

  private:
    float noise() {
        rng_ ^= rng_ << 13;
        rng_ ^= rng_ >> 17;
        rng_ ^= rng_ << 5;
        return static_cast<float>(static_cast<int32_t>(rng_)) * (1.0f / 2147483648.0f);
    }
    uint32_t rng_ = 1;
    float pop_ = 0.0f, hiss_ = 0.0f, fall_ = 0.86f;
    double perSample_ = 1.0 / 48000.0;
};

// Two gentle poles from above with a bump at the corner, one from below.
class ClosedTone {
  public:
    void reset() { a_ = b_ = low_ = 0.0f; }
    float process(float x, float high, float low, float bump, float amount) {
        a_ += high * (x - a_);
        b_ += high * (a_ - b_);
        const float y = b_ + bump * (a_ - b_);
        low_ += low * (y - low_);
        return x + amount * (y - low_ - x);
    }

  private:
    float a_ = 0.0f, b_ = 0.0f, low_ = 0.0f;
};

// Four damped combs into two all-passes: a small room, not a hall.
class SmallRoom {
  public:
    static constexpr double kLongest = 0.09; // seconds
    void prepare(double sr, int32_t channel) {
        sr_ = sr;
        spread_ = channel * 0.0008;
        for (auto& c : combs_) c.line.assign(static_cast<std::size_t>(sr * kLongest) + 4, 0.0f);
        for (std::size_t k = 0; k < passes_.size(); ++k)
            passes_[k].line.assign(
                static_cast<std::size_t>(sr * (k == 0 ? 0.0051 : 0.0017) * (1.0 + spread_ * 60.0)) + 1, 0.0f);
        reset();
    }
    void reset() {
        for (auto& c : combs_) {
            std::fill(c.line.begin(), c.line.end(), 0.0f);
            c.damp = 0.0f;
            c.at = 0;
        }
        for (auto& p : passes_) {
            std::fill(p.line.begin(), p.line.end(), 0.0f);
            p.at = 0;
        }
        length_ = -1.0f;
    }
    // Once per control step: size and dark 0…1. The length glides, so moving Size bends, not clicks.
    void set(float size, float dark, float ease) {
        const auto target = static_cast<float>((0.011 + 0.03 * static_cast<double>(size) + spread_) * sr_);
        length_ = length_ < 0.0f ? target : length_ + ease * (target - length_);
        feedback_ = 0.55f + 0.25f * size;
        open_ = 0.75f - 0.6f * dark;
    }
    float process(float x) {
        static constexpr std::array<float, 4> kRatio{1.0f, 1.37f, 1.73f, 2.11f};
        float sum = 0.0f;
        for (std::size_t k = 0; k < combs_.size(); ++k) {
            Comb& c = combs_[k];
            const float y = c.read(length_ * kRatio[k]);
            c.damp += open_ * (y - c.damp);
            c.line[c.at] = x + c.damp * feedback_;
            c.at = c.at + 1 == c.line.size() ? 0 : c.at + 1;
            sum += y;
        }
        for (auto& p : passes_) {
            const float y = p.line[p.at], in = sum - 0.5f * y;
            p.line[p.at] = in;
            p.at = p.at + 1 == p.line.size() ? 0 : p.at + 1;
            sum = y + 0.5f * in;
        }
        return sum * 0.16f;
    }

  private:
    struct Comb {
        std::vector<float> line;
        std::size_t at = 0;
        float damp = 0.0f;
        float read(float delay) const {
            const auto n = static_cast<float>(line.size());
            float p = static_cast<float>(at) - std::min(delay, n - 2.0f);
            if (p < 0.0f) p += n;
            const auto i = std::min(static_cast<std::size_t>(p), line.size() - 1);
            const std::size_t j = i + 1 == line.size() ? 0 : i + 1;
            return line[i] + (p - static_cast<float>(i)) * (line[j] - line[i]);
        }
    };
    struct Pass {
        std::vector<float> line;
        std::size_t at = 0;
    };
    std::array<Comb, 4> combs_;
    std::array<Pass, 2> passes_;
    double sr_ = 48000.0, spread_ = 0.0;
    float length_ = -1.0f, feedback_ = 0.6f, open_ = 0.4f;
};
} // namespace nota::devices::attic
