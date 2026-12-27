// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.
//
// Nota Attic (specs/153): worn tape in one device. Tape (wobble, dropouts, tape stop) → Drive →
// Sampler → Dust → Tone → Room → Gain, mixed with the dry signal. Each stage has a switch and an
// amount, and Age scales them all.
//
// The wobble needs the tape to run a little behind: a few milliseconds at the defaults, about 35 at
// the slowest and deepest. That is part of the sound, so it isn't reported as latency. Dust plays
// while the song plays or something comes in, never into a silent, stopped project.
#pragma once
#include "AtticParams.h"
#include "AtticStages.h"
#include "AtticTape.h"
#include "common/SongLfoClock.h"
#include <nota/dsp/Device.h>
#include <array>
#include <atomic>
#include <cstdint>
#include <memory>
#include <string>

namespace nota::devices {
class Attic final : public dsp::Device {
  public:
    Attic();
    const char* displayName() const override { return "Nota Attic"; }
    int32_t builtinKind() const override { return 33; }
    int32_t paramCount() const override { return attic::Count; }
    const char* paramName(int32_t index) const override;
    float paramMin(int32_t index) const override;
    float paramMax(int32_t index) const override;
    float getParam(int32_t index) const override;
    void setParam(int32_t index, float value) override;
    std::shared_ptr<dsp::Device> clone() const override;
    void setSampleRate(double sr, int32_t maxBlock) override;
    void setTransport(double beatStart, double samplesPerBeat, bool playing) override;
    void process(float* buf, int32_t frames) override;
    int32_t scopeRead(float* out, int32_t maxSamples) const override;
    std::string deviceText(int32_t id) const override;
    bool hasTail() const override { return true; }
    bool isIdle() const override { return idle_; }
    void wake() override { idle_ = false; }

    // Scope: the scalars, then the output peak of the last kPoints steps of kStep seconds, oldest
    // first (specs/153, contracts/parameters.md).
    enum Scalar : int32_t {
        S_InPk = 0,
        S_OutPk,
        S_Cents,   // the pitch now (without the tape stop)
        S_Level,   // the dropouts' level now, linear
        S_Seconds, // the tape's time at the newest point
        S_BehindMs,
        S_Stopping,
        kScope = 8
    };
    static constexpr int32_t kPoints = 640;
    static constexpr double kStep = 0.01;

  private:
    static constexpr int32_t kChunk = 16; // the slow things move once per chunk

    // Everything a chunk needs, eased towards the parameters.
    struct Amounts {
        float crush, crackle, hiss, hum, duck, room, tone, high, low, bump, drive, mix, gain;
    };
    float get(int32_t i) const { return params_[static_cast<std::size_t>(i)].load(std::memory_order_relaxed); }
    float amount(attic::Param stage, attic::Param p) const;
    attic::Wobble wobble() const;
    Amounts targets() const;
    void control();
    void chunk(float* buf, int32_t frames, bool dustOn);
    void publish(float outPeak, int32_t frames);

    std::array<std::atomic<float>, attic::Count> params_{};
    double sr_ = 48000.0, seconds_ = 0.0; // seconds_ = the tape's time, the song's while it plays
    nota::SongLfoClock clock_;
    bool primed_ = false, idle_ = false;
    int32_t quiet_ = 0, left_ = 0; // frames without input; frames until the next control step

    attic::TapeLine tape_;
    attic::WobbleDelay motion_;
    attic::TapeStopper stopper_;
    std::array<double, 2> delay_{}, delayBy_{};
    float dropout_ = 1.0f, dropGain_ = 1.0f, dropSlew_ = 1.0f;
    attic::OldSampler sampler_;
    std::array<attic::Dust, 2> dust_{};
    std::array<attic::ClosedTone, 2> tone_{};
    std::array<attic::SmallRoom, 2> room_{};
    std::array<float, 2> follow_{};
    float followUp_ = 0.01f, followDown_ = 0.0001f, dustGate_ = 0.0f;
    double hum_ = 0.0;
    Amounts now_{};
    float fromMix_ = 1.0f, fromGain_ = 1.0f;

    std::array<std::atomic<float>, kPoints> ring_{};
    std::atomic<int32_t> ringAt_{0};
    float stepPeak_ = 0.0f;
    double stepLeft_ = 0.0;
    std::atomic<float> inA_{0.0f}, outA_{0.0f}, centsA_{0.0f}, levelA_{1.0f}, secondsA_{0.0f}, behindA_{0.0f},
        stopA_{0.0f};
};
} // namespace nota::devices
