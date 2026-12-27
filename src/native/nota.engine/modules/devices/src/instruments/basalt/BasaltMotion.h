// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.
//
// Nota Basalt — what moves the sound: the envelopes, and the movers that run on the song's beats.
// Nota.Application/Displays/BasaltShapes.cs draws the same formulas; the smoke test compares them.
#pragma once
#include "BasaltParams.h"
#include <nota/math/Constants.h>
#include <algorithm>
#include <array>
#include <cmath>
#include <cstddef>
#include <cstdint>

namespace nota::basalt {
inline double cutoffHz(double v) {
    return 30.0 * std::exp2(9.3 * v);
}
inline double envSeconds(double v) {
    return 0.002 + 4.0 * std::pow(v, 2.4);
}
inline double unisonOf(double v) {
    return 1.0 + std::round(std::clamp(v, 0.0, 1.0) * 7.0);
}

struct EnvSpec {
    double attack = 0.002, decay = 0.1, sustain = 1.0, release = 0.1;
    bool loop = false;
};

// Straight up, then falling towards the sustain, then away. It always goes on from where it is, so a
// loop, a stolen voice or an early release never jumps.
class Contour {
  public:
    // A new note: from the level a sounding voice is at, or from nothing.
    void start(bool fromHere) {
        if (!fromHere) level_ = 0.0;
        at_ = 0.0;
        rising_ = true;
        released_ = false;
    }
    void release() { released_ = true; }
    bool released() const { return released_; }
    double level() const { return level_; }
    void stop() { level_ = 0.0; }

    double step(const EnvSpec& e, double dt) {
        if (released_) {
            level_ *= std::exp(-4.0 * dt / e.release);
            return level_;
        }
        at_ += dt;
        if (rising_) {
            level_ += dt / e.attack;
            if (level_ < 1.0) return level_;
            level_ = 1.0;
            rising_ = false;
            at_ = 0.0;
            return level_;
        }
        level_ = e.sustain + (level_ - e.sustain) * std::exp(-3.5 * dt / e.decay);
        if (e.loop && at_ >= e.decay) rising_ = true;
        return level_;
    }

  private:
    double level_ = 0.0, at_ = 0.0;
    bool rising_ = true, released_ = false;
};

inline constexpr std::array<double, kRates> kRateBeats{0.25, 0.5, 1.0, 2.0, 4.0};

struct MoverSpec {
    int32_t kind = 0;    // LFO, Steps, Phrase
    double beats = 1.0;  // an LFO's cycle, a step; a phrase shape is half of it
    double blend = 0.0;  // sine … falling saw
    double glide = 0.15; // of a step
    std::array<float, kSteps> steps{};
    std::array<int32_t, kSteps> shapes{};
};

// One of the seven phrase shapes at t = 0…1.
inline double phraseShape(int32_t shape, double t) {
    switch (shape) {
    case 0: return 1.0;
    case 1: return 1.0 - t;
    case 2: return t;
    case 3: return std::sin(math::pi<double> * t);
    case 4: return (1.0 - t) * (1.0 - t) * (1.0 - t);
    case 5: return t < 0.5 ? 1.0 : 0.0;
    default: return 0.0;
    }
}

// A mover's value 0…1 at a place in the song.
inline double moverAt(const MoverSpec& m, double beat) {
    if (m.kind == 0) {
        const double c = beat / m.beats, t = c - std::floor(c);
        return 0.5 + 0.5 * ((1.0 - m.blend) * std::sin(2.0 * math::pi<double> * t) + m.blend * (1.0 - 2.0 * t));
    }
    const double x = beat / (m.kind == 1 ? m.beats : m.beats * 0.5), whole = std::floor(x), t = x - whole;
    const auto i = static_cast<std::size_t>(static_cast<int64_t>(whole) & (kSteps - 1));
    if (m.kind == 2) return phraseShape(m.shapes[i], t);
    const auto from = static_cast<double>(m.steps[(i + kSteps - 1) % kSteps]), to = static_cast<double>(m.steps[i]);
    return m.glide > 0.01 && t < m.glide ? from + (to - from) * t / m.glide : to;
}
} // namespace nota::basalt
