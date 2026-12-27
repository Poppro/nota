// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.
//
// Nota Basalt — what all notes share: two spaces (Room, Echo, Chorus) and a three-band EQ.
#pragma once
#include "BasaltParams.h"
#include "BasaltPatch.h"
#include <nota/math/Constants.h>
#include <nota/math/FastMath.h>
#include <algorithm>
#include <array>
#include <cmath>
#include <cstddef>
#include <cstdint>
#include <numbers>
#include <vector>

namespace nota::basalt {
class DelayRing {
  public:
    void prepare(double samples) { data_.assign(static_cast<std::size_t>(samples) + 4u, 0.0f); }
    void clear() {
        std::ranges::fill(data_, 0.0f);
        at_ = 0;
    }
    void write(float x) {
        at_ = at_ + 1 == data_.size() ? 0 : at_ + 1;
        data_[at_] = x;
    }
    // `delay` samples before the next write.
    float read(double delay) const {
        const auto size = static_cast<double>(data_.size());
        double x = static_cast<double>(at_) + 1.0 - std::clamp(delay, 1.0, size - 3.0);
        if (x < 0.0) x += size;
        const auto i = static_cast<std::size_t>(x) % data_.size();
        const std::size_t j = i + 1 == data_.size() ? 0 : i + 1;
        const auto r = static_cast<float>(x - std::floor(x));
        return data_[i] + (data_[j] - data_[i]) * r;
    }

  private:
    std::vector<float> data_;
    std::size_t at_ = 0;
};

// One of the two spaces. Changing its type fades the old one out first.
class SpaceSlot {
  public:
    static constexpr double kEchoMost = 2.0; // seconds

    void prepare(double sr) {
        sr_ = sr;
        for (std::size_t c = 0; c < 2; ++c) {
            for (std::size_t k = 0; k < kCombs; ++k) comb_[c][k].prepare(0.0952 * sr);
            for (std::size_t k = 0; k < 2; ++k) smear_[c][k].prepare(0.02 * sr);
            line_[c].prepare(kEchoMost * sr);
        }
        by_ = static_cast<float>(1.0 - std::exp(-1.0 / (0.02 * sr)));
        slow_ = 1.0 - std::exp(-1.0 / (0.15 * sr));
        damp_ = static_cast<float>(1.0 - std::pow(0.65, 48000.0 / sr));
        reset();
    }

    void reset() {
        type_ = 0;
        amount_ = 0.0f;
        clear();
    }

    // `echo` is the echo's time in seconds: three sixteenths at the song's tempo.
    void set(int32_t type, float amount, float size, double echo) {
        wanted_ = type;
        goal_ = amount;
        size_ = size;
        const double time = std::min(echo, kEchoMost - 0.01) * sr_;
        goalTime_ = time;
        if (type_ == 0 && type != 0) {
            type_ = type;
            clear();
            wide_ = 0.7 + static_cast<double>(size);
            time_ = time;
        }
    }

    bool silent() const { return type_ == 0; }

    void process(float& l, float& r) {
        if (type_ == 0) return;
        const float goal = wanted_ == type_ ? goal_ : 0.0f;
        amount_ += by_ * (goal - amount_);
        if (wanted_ != type_ && amount_ < 1e-3f) {
            type_ = wanted_;
            clear();
            if (type_ == 0) return;
        }
        if (type_ == 1) room(l, r);
        else if (type_ == 2)
            echo(l, r);
        else
            chorus(l, r);
    }

  private:
    static constexpr std::size_t kCombs = 5;
    static constexpr std::array<double, kCombs> kCombSeconds{0.0297, 0.0371, 0.0411, 0.0437, 0.0533};
    static constexpr std::array<double, 2> kSmearSeconds{0.0051, 0.0127};

    void clear() {
        for (std::size_t c = 0; c < 2; ++c) {
            for (auto& k : comb_[c]) k.clear();
            for (auto& k : smear_[c]) k.clear();
            line_[c].clear();
            low_[c].fill(0.0f);
        }
        turn_ = 0.0;
    }

    void room(float& l, float& r) {
        wide_ += slow_ * (0.7 + static_cast<double>(size_) - wide_);
        const float back = 0.72f + 0.2f * size_;
        const std::array<float, 2> in{l, r};
        std::array<float, 2> out{};
        for (std::size_t c = 0; c < 2; ++c) {
            for (std::size_t k = 0; k < kCombs; ++k) {
                const float y = comb_[c][k].read((kCombSeconds[k] * wide_ + static_cast<double>(c) * 0.0007) * sr_);
                low_[c][k] += damp_ * (y - low_[c][k]);
                comb_[c][k].write(in[c] + low_[c][k] * back);
                out[c] += y;
            }
            for (std::size_t k = 0; k < 2; ++k) {
                const float y = smear_[c][k].read((kSmearSeconds[k] + static_cast<double>(c) * 0.0003) * sr_);
                const float x = out[c] + 0.5f * y;
                smear_[c][k].write(x);
                out[c] = y - 0.5f * x;
            }
        }
        l += out[0] * amount_ * 0.16f;
        r += out[1] * amount_ * 0.16f;
    }

    void echo(float& l, float& r) {
        time_ += slow_ * (goalTime_ - time_);
        const float back = 0.25f + 0.45f * size_;
        const float a = line_[0].read(time_), b = line_[1].read(time_);
        low_[0][0] += damp_ * (a - low_[0][0]);
        low_[1][0] += damp_ * (b - low_[1][0]);
        // From one side to the other and back.
        line_[0].write((l + r) * 0.5f + low_[1][0] * back);
        line_[1].write(low_[0][0]);
        l += a * amount_ * 0.55f;
        r += b * amount_ * 0.55f;
    }

    void chorus(float& l, float& r) {
        turn_ += (0.2 + 0.8 * static_cast<double>(size_)) / sr_;
        if (turn_ >= 1.0) turn_ -= 1.0;
        line_[0].write(l);
        line_[1].write(r);
        const auto swing = [this](double at) {
            return (0.012 + 0.005 * static_cast<double>(math::sinPhase(static_cast<float>(turn_ + at)))) * sr_;
        };
        const float a = line_[1].read(swing(0.0)), b = line_[0].read(swing(0.255));
        l = l * (1.0f - amount_ * 0.35f) + a * amount_ * 0.7f;
        r = r * (1.0f - amount_ * 0.35f) + b * amount_ * 0.7f;
    }

    double sr_ = 48000.0, slow_ = 0.001, wide_ = 1.0, time_ = 0.0, goalTime_ = 0.0, turn_ = 0.0;
    float by_ = 0.01f, damp_ = 0.35f, amount_ = 0.0f, goal_ = 0.0f, size_ = 0.4f;
    int32_t type_ = 0, wanted_ = 0;
    std::array<std::array<DelayRing, kCombs>, 2> comb_{};
    std::array<std::array<DelayRing, 2>, 2> smear_{};
    std::array<DelayRing, 2> line_{};
    std::array<std::array<float, kCombs>, 2> low_{};
};

// Three bands, ±15 dB each: a shelf under 200 Hz, a wide bell at 800 Hz, a shelf over 3 kHz.
// Flat, it gives back what it gets. State-variable forms, so the gains can move while it plays.
class ThreeBands {
  public:
    void prepare(double sr) {
        sr_ = sr;
        by_ = 1.0 - std::exp(-static_cast<double>(kChunk) / (0.01 * sr));
        for (auto& b : band_) b = {};
        db_ = {};
    }
    // Once a chunk; 0…1, the middle is flat.
    void set(float low, float mid, float high) {
        const std::array<float, 3> to{low, mid, high};
        for (std::size_t k = 0; k < 3; ++k) {
            const double goal = (static_cast<double>(to[k]) - 0.5) * 30.0;
            db_[k] += by_ * (goal - db_[k]);
            if (std::fabs(goal - db_[k]) < 1e-3) db_[k] = goal;
            band_[k].tune(k, db_[k], sr_);
        }
    }
    void process(float& l, float& r) {
        for (auto& b : band_) {
            if (b.flat) continue;
            l = b.process(l, 0);
            r = b.process(r, 1);
        }
    }

  private:
    struct Band {
        float a1 = 0.0f, a2 = 0.0f, a3 = 0.0f, m0 = 1.0f, m1 = 0.0f, m2 = 0.0f;
        std::array<float, 2> one{}, two{};
        bool flat = true;

        void tune(std::size_t which, double db, double sr) {
            flat = db == 0.0;
            if (flat) {
                one = {};
                two = {};
                return;
            }
            constexpr std::array<double, 3> kHz{200.0, 800.0, 3000.0};
            const double a = std::pow(10.0, db / 40.0);
            double g = std::tan(math::pi<double> * kHz[which] / sr), k = std::numbers::sqrt2;
            if (which == 0) {
                g /= std::sqrt(a);
                set(1.0, k * (a - 1.0), a * a - 1.0);
            } else if (which == 1) {
                k = 1.0 / (0.6 * a);
                set(1.0, k * (a * a - 1.0), 0.0);
            } else {
                g *= std::sqrt(a);
                set(a * a, k * (1.0 - a) * a, 1.0 - a * a);
            }
            const double n = 1.0 / (1.0 + g * (g + k));
            a1 = static_cast<float>(n);
            a2 = static_cast<float>(g * n);
            a3 = static_cast<float>(g * g * n);
        }
        void set(double x, double y, double z) {
            m0 = static_cast<float>(x);
            m1 = static_cast<float>(y);
            m2 = static_cast<float>(z);
        }
        float process(float x, std::size_t c) {
            const float v3 = x - two[c], v1 = a1 * one[c] + a2 * v3, v2 = two[c] + a2 * one[c] + a3 * v3;
            one[c] = 2.0f * v1 - one[c];
            two[c] = 2.0f * v2 - two[c];
            return m0 * x + m1 * v1 + m2 * v2;
        }
    };
    double sr_ = 48000.0, by_ = 0.03;
    std::array<double, 3> db_{};
    std::array<Band, 3> band_{};
};
} // namespace nota::basalt
