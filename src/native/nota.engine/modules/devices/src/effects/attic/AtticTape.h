// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.
//
// Nota Attic's tape transport: the wobble of the pitch, the dropouts and the tape stop.
//
// Everything that moves is a function of the song's time, so a passage wobbles and drops out in
// the same places on every play and in an export. The wobble is a handful of sines whose rates
// share no common cycle; it is written as pitch (cents) and integrated by hand into a delay.
#pragma once
#include <nota/math/Constants.h>
#include <algorithm>
#include <array>
#include <bit>
#include <cmath>
#include <cstddef>
#include <cstdint>
#include <vector>

namespace nota::devices::attic {
// How the wobble is made now: the size in cents, rate and start of each sine. The card's preview
// has the same table (AtticMotion.cs), checked by the smoke test through deviceText.
struct Wobble {
    static constexpr int32_t kSines = 5;
    std::array<double, kSines> cents{}, hz{};
    static constexpr std::array<double, kSines> kStart{0.0, 1.3, 4.0, 0.0, 0.0};

    // wow, flutter and uneven 0…1; speed in Hz.
    static Wobble of(double wow, double flutter, double speed, double uneven) {
        Wobble w;
        w.cents = {42.0 * wow * (1.0 - 0.5 * uneven), 42.0 * wow * 0.7 * uneven, 42.0 * wow * 0.5 * uneven,
            9.0 * flutter, 5.4 * flutter};
        w.hz = {speed, std::max(0.15, speed * 0.3719), speed * 1.713 + 0.157, 8.29, 11.13};
        return w;
    }
    double at(double seconds) const {
        double sum = 0.0;
        for (std::size_t k = 0; k < kSines; ++k)
            sum += cents[k] * std::sin(2.0 * math::pi<double> * hz[k] * seconds + kStart[k]);
        return sum;
    }
};

// The delay whose movement gives that pitch: its slope is the speed error, so each sine of c cents
// at f Hz becomes c·ln2/1200 / 2πf seconds of travel. The rest position is the sum of the travels,
// so the tape never runs ahead of itself, and it is zero when nothing wobbles.
class WobbleDelay {
  public:
    void reset() { travel_.fill(0.0); }
    void anchor(double seconds, const Wobble& w) {
        for (std::size_t k = 0; k < Wobble::kSines; ++k) phase_[k] = w.hz[k] * seconds - std::floor(w.hz[k] * seconds);
    }
    // Moves on by `frames`; `ease` 0…1 is how far the travel goes towards its new size.
    void advance(const Wobble& w, double frames, double sr, double ease) {
        rest_ = 0.0;
        for (std::size_t k = 0; k < Wobble::kSines; ++k) {
            const double target = w.cents[k] * (0.6931471805599453 / 1200.0) / (2.0 * math::pi<double> * w.hz[k]) * sr;
            travel_[k] += ease * (target - travel_[k]);
            rest_ += travel_[k];
            phase_[k] += w.hz[k] * frames / sr;
            phase_[k] -= std::floor(phase_[k]);
        }
    }
    // In samples, for a channel whose wobble runs `shift` radians ahead.
    double at(double shift) const {
        double d = rest_;
        for (std::size_t k = 0; k < Wobble::kSines; ++k)
            d += travel_[k] * std::cos(2.0 * math::pi<double> * phase_[k] + Wobble::kStart[k] + shift);
        return std::max(0.0, d);
    }

  private:
    std::array<double, Wobble::kSines> phase_{}, travel_{};
    double rest_ = 0.0;
};

// The recorded loop of tape, read behind the write head.
class TapeLine {
  public:
    void prepare(double seconds, double sr) {
        const auto n = std::bit_ceil(static_cast<uint32_t>(seconds * sr) + 8u);
        for (auto& c : line_) c.assign(n, 0.0f);
        mask_ = n - 1;
        head_ = 0;
    }
    void clear() {
        for (auto& c : line_) std::fill(c.begin(), c.end(), 0.0f);
    }
    double longest() const { return static_cast<double>(mask_) - 4.0; }
    void write(float l, float r) {
        head_ = (head_ + 1) & mask_;
        line_[0][head_] = l;
        line_[1][head_] = r;
    }
    float read(std::size_t channel, double delay) const {
        const double d = std::clamp(delay, 0.0, longest());
        const auto whole = static_cast<uint32_t>(d);
        const auto f = static_cast<float>(d - whole);
        const auto& b = line_[channel];
        const float x0 = b[(head_ - whole) & mask_], x1 = b[(head_ - whole - 1) & mask_];
        if (whole == 0) return x0 + f * (x1 - x0); // nothing newer to lean on
        const float xm = b[(head_ - whole + 1) & mask_], x2 = b[(head_ - whole - 2) & mask_];
        const float c1 = 0.5f * (x1 - xm), c2 = xm - 2.5f * x0 + 2.0f * x1 - 0.5f * x2;
        const float c3 = 0.5f * (x2 - xm) + 1.5f * (x0 - x1);
        return ((c3 * f + c2) * f + c1) * f + x0;
    }

  private:
    std::array<std::vector<float>, 2> line_;
    uint32_t mask_ = 0, head_ = 0;
};

// Where the tape has lost its coating: time is cut into slots, and a hash of the slot says whether
// it holds a dropout and where in the slot it starts.
class Dropouts {
  public:
    static constexpr double kSlot = 0.4; // seconds; longer than the longest dropout
    // The level at a time, 1 = untouched. depth and often 0…1, length in seconds.
    static double level(double seconds, double depth, double often, double length) {
        if (depth <= 0.0) return 1.0;
        const double slot = std::floor(seconds / kSlot);
        const uint64_t h = hash(static_cast<int64_t>(slot));
        if (unit(h) >= (1.0 + 7.0 * often) / 16.0) return 1.0;
        const double start = unit(h * 0x9E3779B97F4A7C15ULL) * (kSlot - length);
        const double x = (seconds - slot * kSlot - start) / length;
        return x > 0.0 && x < 1.0 ? 1.0 - depth * std::sqrt(std::sin(math::pi<double> * x)) : 1.0;
    }

  private:
    static uint64_t hash(int64_t i) {
        uint64_t z = static_cast<uint64_t>(i) * 0x9E3779B97F4A7C15ULL + 0xD1B54A32D192ED03ULL;
        z = (z ^ (z >> 30)) * 0xBF58476D1CE4E5B9ULL;
        z = (z ^ (z >> 27)) * 0x94D049BB133111EBULL;
        return z ^ (z >> 31);
    }
    static double unit(uint64_t z) { return static_cast<double>(z >> 11) * 0x1.0p-53; }
};

// The hand on the reel: held, the tape slows to a stop over 0.7 s; let go, it is back on the live
// signal after a short cross-fade.
class TapeStopper {
  public:
    void setSampleRate(double sr) {
        slow_ = 1.0 / (0.7 * sr);
        fadeLength_ = std::max(1, static_cast<int32_t>(sr * 0.04));
        reset();
    }
    void reset() {
        speed_ = 1.0;
        behind_ = 0.0;
        fade_ = 0;
        engaged_ = 0.0f;
    }
    bool busy() const { return speed_ < 1.0 || fade_ > 0; }
    double behind() const { return behind_; } // how far the slowed tape lags, samples
    float level() const { return static_cast<float>(std::min(1.0, speed_ / 0.15)); } // a still tape is silent
    // 0…1 of the live signal over the slowed one; 1 when nothing is held.
    float live() const {
        return fade_ > 0      ? 1.0f - static_cast<float>(fade_) / static_cast<float>(fadeLength_)
               : speed_ < 1.0 ? 0.0f
                              : 1.0f;
    }
    // How much of the dry signal the hand covers, so a part-wet setting stops too.
    float engaged() const { return engaged_; }
    void step(bool held) {
        if (fade_ > 0) {
            if (--fade_ == 0) {
                speed_ = 1.0;
                behind_ = 0.0;
            }
        } else if (held) {
            speed_ = std::max(0.0, speed_ - slow_);
        } else if (speed_ < 1.0) {
            fade_ = fadeLength_;
        }
        if (speed_ > 0.0) behind_ += 1.0 - speed_;
        const float goal = held && fade_ == 0 ? 1.0f : 0.0f, by = 1.0f / static_cast<float>(fadeLength_);
        engaged_ += std::clamp(goal - engaged_, -by, by);
    }

  private:
    double slow_ = 1e-4, speed_ = 1.0, behind_ = 0.0;
    int32_t fadeLength_ = 1920, fade_ = 0;
    float engaged_ = 0.0f;
};
} // namespace nota::devices::attic
