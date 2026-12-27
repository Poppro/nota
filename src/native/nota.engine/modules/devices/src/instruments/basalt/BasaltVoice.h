// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.
//
// Nota Basalt — one note: three wavetable oscillators, the cross oscillator that bends, rings or moves
// one of them, noise, two filters with feedback, two inserts, and its own four envelopes.
#pragma once
#include "BasaltMotion.h"
#include "BasaltParams.h"
#include "BasaltPatch.h"
#include "BasaltTables.h"
#include <nota/dsp/rt/ExpressionTypes.h>
#include <array>
#include <cstdint>

namespace nota::basalt {
// A value on its way to the next one, a sample at a time.
struct Ramp {
    float now = 0.0f, by = 0.0f;
    void to(float goal, bool jump) {
        if (jump) now = goal;
        by = (goal - now) / kChunk;
    }
    float next() { return now += by; }
};

class BasaltVoice {
  public:
    static constexpr int32_t kUnison = 8;

    void setSampleRate(double sr);
    // `from` is the pitch to glide from, in semitones; NaN starts on the note.
    void start(int32_t pitch, float velocity, double from, uint32_t order, const float expression[dsp::kExprDims]);
    // Mono's overlap: another pitch, the same phrase.
    void slide(int32_t pitch, bool glide);
    void release();
    void kill();
    bool active() const { return active_; }
    bool held() const { return active_ && !env_[0].released(); }
    int32_t pitch() const { return pitch_; }
    uint32_t order() const { return order_; }
    double level() const { return env_[0].level(); }
    const SourceValues& sources() const { return from_; }
    const TargetValues& values() const { return now_; }
    dsp::VoiceExpr expression;

    // Adds up to a chunk to out. `movers` are the four movers now, `add` the wheel and pressure.
    void render(const Patch& patch, const std::array<float, kMovers>& movers, const float add[dsp::kExprDims], float* l,
        float* r, int32_t frames);

  private:
    struct Osc {
        std::array<double, kUnison> phase{};
        std::array<double, kUnison> ratio{};
        std::array<float, kUnison> left{}, right{};
        double inc = 0.0, incBy = 0.0;
        Ramp position, shape, level;
        const float* wave = nullptr;
        int32_t copies = 1;
        bool on = false;
    };
    // A state-variable filter with the coefficient moving under it.
    struct Svf {
        float a = 0.0f, b = 0.0f;
        float process(float x, float g, float k, int32_t type);
    };

    void control(const Patch& patch, const std::array<float, kMovers>& movers, const float add[dsp::kExprDims]);
    void oscillators(const Patch& patch, float& l, float& r);
    float path(const Patch& patch, std::size_t c, float x);

    double sr_ = 48000.0;
    bool active_ = false, fresh_ = true;
    int32_t pitch_ = 60, left_ = 0;
    uint32_t order_ = 0, rng_ = 1;
    float velocity_ = 1.0f;
    double semis_ = 60.0;
    std::array<Contour, kEnvs> env_{};
    SourceValues from_{};
    TargetValues now_{};

    std::array<Osc, kOscs> osc_{};
    int32_t voices_ = 1;
    Ramp gather_; // dips while the number of unison voices changes
    double crossPhase_ = 0.0, crossInc_ = 0.0;
    Ramp crossBend_, crossRing_, crossMove_, noise_, feedback_, in2_, out_, amp_;
    float noiseBy_ = 0.1f, noiseLow_ = 0.0f;
    std::array<Ramp, kFilters> g_{}, k_{}, drive_{};
    std::array<Ramp, kInserts> insert_{};
    std::array<float, kInserts> tone_{};

    struct Side {
        std::array<Svf, 4> filter{}; // each filter and its second half, for Low 24
        float back = 0.0f;
        std::array<float, kInserts> tone{};
    };
    std::array<Side, 2> side_{};
};
} // namespace nota::basalt
