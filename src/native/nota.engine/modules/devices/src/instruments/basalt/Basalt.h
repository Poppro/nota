// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.
//
// Nota Basalt (specs/154) — a wavetable synth built around modulation (instrument kind 21).
//
//   Osc 1 ┐                     ┌ Filter 1 ┐
//   Osc 2 ┼ (cross, noise) ─────┤          ├ Out ─ Insert 1 ─ Insert 2 ─ Env 1 ─┐
//   Osc 3 ┘        ▲            └ Filter 2 ┘   │                                 │ all notes
//                  └────────── feedback ───────┘        Space 1 ─ Space 2 ─ EQ ◄─┘
//
// Four envelopes, four movers (an LFO, sixteen steps or sixteen phrase shapes, on the song's beats),
// eight macros, velocity, key, wheel and pressure go to nearly every knob through 32 routes. Sixteen
// notes, up to eight unison voices each; Mono plays one, and overlapping notes slide.
//
// The tables, curves and code are Nota's own. Every parameter is a normalized plugin parameter, so
// automation, presets, undo and saving come with it. No allocation after construction.
#pragma once
#include "BasaltMotion.h"
#include "BasaltParams.h"
#include "BasaltPatch.h"
#include "BasaltSpaces.h"
#include "BasaltVoice.h"
#include "common/DeviceMath.h"
#include <nota/dsp/Instrument.h>
#include <nota/dsp/rt/ExpressionTypes.h>
#include <nota/dsp/rt/SilenceGate.h>
#include <array>
#include <atomic>
#include <cstddef>
#include <cstdint>
#include <memory>
#include <string>
#include <vector>

namespace nota {
class Basalt final : public Instrument {
  public:
    static constexpr int32_t kKind = 21, kVoices = 16;
    // Scope: the scalars, then the newest note's sources and its knobs as the sound has them.
    enum Scalar : int32_t { S_Beat = 0, S_Voices, S_OutPk, S_Playing, kScalars };
    static constexpr int32_t kScope = int32_t{kScalars} + int32_t{basalt::kSources} + basalt::kTargets;

    Basalt();
    int32_t kind() const override { return kKind; }
    const char* displayName() const override { return "Nota Basalt"; }
    void setSampleRate(double sr) override;
    void setTransport(double beatStart, double samplesPerBeat, bool playing) override;

    bool hasTail() const override { return true; }
    bool isIdle() const override { return gate_.isSleeping(); }
    void wake() override { gate_.wake(); }
    void setSleepMode(dsp::PluginSleepMode mode) override {
        Instrument::setSleepMode(mode);
        gate_.setSleepMode(mode);
    }

    bool supportsMpe() const override { return true; }
    void noteExpression(int32_t pitch, int32_t dim, float value) override;
    void controller(int32_t ctl, float value) override;

    int32_t pluginParamCount() const override { return basalt::kParams; }
    std::string pluginParamId(int32_t i) const override;
    std::string pluginParamName(int32_t i) const override;
    std::string pluginParamText(int32_t i) const override;
    float pluginParamGet(int32_t i) const override;
    float pluginParamDefault(int32_t i) const override;
    void pluginParamSet(int32_t i, float value) override;
    int32_t pluginParamIndexOfId(const std::string& id) const override;
    int32_t pluginParamSteps(int32_t i) const override;
    std::string pluginParamStepText(int32_t i, int32_t step) const override;

    std::vector<uint8_t> getState() const override;
    void setState(const uint8_t* data, int32_t size) override;
    std::shared_ptr<Instrument> clone() const override;

    int32_t activeVoiceCount() const override { return voicesA_.load(std::memory_order_relaxed); }
    int32_t scopeRead(float* out, int32_t maxN) const override;

    void noteOn(int32_t pitch, float velocity) override;
    void noteOff(int32_t pitch) override;
    void allNotesOff() override;
    void render(float* out, int32_t frames) override;

  private:
    float get(int32_t i) const { return pn_[static_cast<std::size_t>(i)].load(std::memory_order_relaxed); }
    bool mono() const { return get(basalt::Mono) >= 0.5f; }
    float bendRange() const {
        return static_cast<float>(basalt::indexOf(get(basalt::BendRange), basalt::kBendRanges) + 1);
    }
    void readPatch();
    void control();
    double beat() const { return anchor_ + (spb_ > 0.0 ? static_cast<double>(count_) / spb_ : 0.0); }
    void anchorAt(double beat) {
        anchor_ = beat;
        count_ = 0;
    }
    basalt::BasaltVoice& freeVoice();
    void forget(int32_t pitch);
    int32_t sounding() const;
    void publish(float peak);

    std::array<std::atomic<float>, basalt::kParams> pn_{};
    basalt::Patch patch_{};
    std::array<basalt::BasaltVoice, kVoices> voice_{};
    std::array<basalt::SpaceSlot, basalt::kSpaces> space_{};
    basalt::ThreeBands eq_{};
    dsp::GlobalExpr expression_{};
    std::array<float, dsp::kExprDims> add_{};
    std::array<float, basalt::kMovers> movers_{};
    double sr_ = 48000.0, spb_ = 24000.0;
    // The movers' place in the song, counted in samples from an anchor so that block sizes never show.
    double anchor_ = 0.0;
    int64_t count_ = 0;
    bool playing_ = false;
    int32_t left_ = 0;
    float volume_ = 0.0f, volumeBy_ = 0.01f;
    std::array<int32_t, 32> held_{}; // Mono's keys, oldest first
    std::size_t heldCount_ = 0;
    int32_t last_ = -1; // the pitch played last, where Glide starts
    uint32_t order_ = 0;
    std::size_t newest_ = 0;

    std::array<std::atomic<float>, static_cast<std::size_t>(kScope)> scope_{};
    std::atomic<int32_t> voicesA_{0};
    dsp::SilenceGate gate_;
};
} // namespace nota
