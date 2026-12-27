// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.
//
// Nota Attic — see Attic.h.
#include "Attic.h"
#include "AtticParams.h"
#include "AtticStages.h"
#include "AtticTape.h"
#include <nota/dsp/Device.h>
#include <nota/math/Constants.h>
#include <nota/math/FastMath.h>
#include <algorithm>
#include <array>
#include <atomic>
#include <cmath>
#include <cstddef>
#include <cstdint>
#include <cstdio>
#include <memory>
#include <string>

namespace nota::devices {
using namespace attic;

namespace {
constexpr double kTapeSeconds = 0.55; // the wobble's rest, a whole tape stop and its cross-fade
constexpr float kSilent = 1e-5f;

float fall(float held, float now) {
    return now > held ? now : held * 0.86f;
}
} // namespace

Attic::Attic() {
    for (int32_t i = 0; i < Count; ++i)
        params_[static_cast<std::size_t>(i)].store(spec(i).initial, std::memory_order_relaxed);
    setSampleRate(48000.0, 0);
}

const char* Attic::paramName(int32_t i) const {
    return i >= 0 && i < Count ? spec(i).name : "";
}

float Attic::paramMin(int32_t i) const {
    return i >= 0 && i < Count ? spec(i).min : 0.0f;
}

float Attic::paramMax(int32_t i) const {
    return i >= 0 && i < Count ? spec(i).max : 1.0f;
}

float Attic::getParam(int32_t i) const {
    return i >= 0 && i < Count ? get(i) : 0.0f;
}

void Attic::setParam(int32_t i, float v) {
    if (i < 0 || i >= Count) return;
    params_[static_cast<std::size_t>(i)].store(sanitize(i, v), std::memory_order_relaxed);
}

std::shared_ptr<dsp::Device> Attic::clone() const {
    auto copy = std::make_shared<Attic>();
    for (int32_t i = 0; i < Count; ++i) copy->setParam(i, getParam(i));
    copy->setSampleRate(sr_, 0);
    return copy;
}

void Attic::setSampleRate(double sr, int32_t) {
    sr_ = sr >= 8000.0 ? sr : 48000.0;
    clock_.reset();
    seconds_ = 0.0;
    primed_ = idle_ = false;
    quiet_ = left_ = 0;
    tape_.prepare(kTapeSeconds, sr_);
    motion_.reset();
    stopper_.setSampleRate(sr_);
    delay_.fill(0.0);
    dropout_ = dropGain_ = 1.0f;
    dropSlew_ = static_cast<float>(1.0 - std::exp(-1.0 / (0.0015 * sr_)));
    sampler_.reset();
    for (std::size_t c = 0; c < 2; ++c) {
        dust_[c].prepare(sr_, c == 0 ? 0x9E3779B9u : 0xC2B2AE35u);
        tone_[c].reset();
        room_[c].prepare(sr_, static_cast<int32_t>(c));
    }
    follow_.fill(0.0f);
    followUp_ = static_cast<float>(1.0 - std::exp(-440.0 / sr_));
    followDown_ = static_cast<float>(1.0 - std::exp(-3.5 / sr_));
    dustGate_ = 0.0f;
    hum_ = 0.0;
    stepLeft_ = kStep * sr_;
    stepPeak_ = 0.0f;
}

void Attic::setTransport(double beatStart, double samplesPerBeat, bool playing) {
    clock_.transport(beatStart, samplesPerBeat, playing);
}

float Attic::amount(Param stage, Param p) const {
    return isOn(get(stage)) ? std::min(1.0f, get(p) * get(Age) * 1e-4f) : 0.0f;
}

Wobble Attic::wobble() const {
    return Wobble::of(static_cast<double>(amount(WarbleOn, Wow)), static_cast<double>(amount(WarbleOn, Flutter)),
        static_cast<double>(get(Speed)), static_cast<double>(get(Uneven)) * 0.01);
}

Attic::Amounts Attic::targets() const {
    const float close = amount(ToneOn, Close);
    // Close moves both corners from wide open to where Highs and Lows put them.
    const auto corner = [close](double open, double shut) {
        return open * std::pow(shut / open, static_cast<double>(close));
    };
    return {.crush = amount(SamplerOn, Crush),
        .crackle = amount(DustOn, Crackle),
        .hiss = amount(DustOn, Hiss),
        .hum = amount(DustOn, Hum),
        .duck = amount(DustOn, Duck),
        .room = amount(RoomOn, Room),
        .tone = std::min(1.0f, close * 10.0f),
        .high = onePole(corner(18000.0, static_cast<double>(get(Highs))), sr_),
        .low = onePole(corner(15.0, static_cast<double>(get(Lows))), sr_),
        .bump = close * get(Bump) * 0.016f,
        .drive = get(Drive) * 0.01f,
        .mix = get(DryWet) * 0.01f,
        .gain = math::dbToLin(get(Gain))};
}

void Attic::process(float* buf, int32_t frames) {
    if (frames <= 0) return;
    float inPk = 0.0f;
    for (int32_t i = 0; i < frames * 2; ++i) inPk = std::max(inPk, std::fabs(buf[i]));

    if (clock_.playing() && clock_.restart()) {
        seconds_ = clock_.songSamples() / sr_;
        motion_.anchor(seconds_, wobble());
        primed_ = false; // a jump lands on its place at once
        left_ = 0;
    }
    clock_.advance(frames);

    quiet_ = inPk > kSilent ? 0 : std::min(quiet_ + frames, 1 << 28);
    const bool dustOn = clock_.playing() || quiet_ < static_cast<int32_t>(sr_);
    // The slow things move on a grid of their own, so the block size never shows in the sound.
    for (int32_t at = 0; at < frames;) {
        if (left_ == 0) control();
        const int32_t n = std::min(left_, frames - at);
        chunk(buf + static_cast<std::ptrdiff_t>(at) * 2, n, dustOn);
        at += n;
        left_ -= n;
    }

    const float outPk = std::max(outA_.load(std::memory_order_relaxed), 0.0f);
    // Asleep once nothing has come in for a second and what was in the room and the dust is gone.
    idle_ = !dustOn && quiet_ > static_cast<int32_t>(sr_ * 2.0) && outPk < kSilent && !stopper_.busy();
    inA_.store(fall(inA_.load(std::memory_order_relaxed), inPk), std::memory_order_relaxed);
}

void Attic::control() {
    const Wobble w = wobble();
    const Amounts target = targets();
    const auto glide = [this](double seconds) { return primed_ ? 1.0 - std::exp(-kChunk / (seconds * sr_)) : 1.0; };
    const auto ease = static_cast<float>(glide(0.03));
    fromMix_ = primed_ ? now_.mix : target.mix;
    fromGain_ = primed_ ? now_.gain : target.gain;
    const auto to = [ease](float& v, float goal) { v += ease * (goal - v); };
    to(now_.crush, target.crush);
    to(now_.crackle, target.crackle);
    to(now_.hiss, target.hiss);
    to(now_.hum, target.hum);
    to(now_.duck, target.duck);
    to(now_.room, target.room);
    to(now_.tone, target.tone);
    to(now_.high, target.high);
    to(now_.low, target.low);
    to(now_.bump, target.bump);
    to(now_.drive, target.drive);
    to(now_.mix, target.mix);
    to(now_.gain, target.gain);
    sampler_.set(static_cast<double>(get(Rate)), static_cast<double>(get(Bits)), sr_);
    for (auto& r : room_) r.set(get(Size) * 0.01f, get(Dark) * 0.01f, ease);

    // The travel moves on slowly: a jump of Speed is a gentle bend, not a yelp.
    motion_.advance(w, kChunk, sr_, glide(0.2));
    const double wide = static_cast<double>(get(Stereo)) * 0.014;
    const std::array<double, 2> goal{motion_.at(-wide), motion_.at(wide)};
    if (!primed_) delay_ = goal;
    for (std::size_t c = 0; c < 2; ++c) delayBy_[c] = (goal[c] - delay_[c]) / kChunk;

    seconds_ += kChunk / sr_;
    dropout_ = static_cast<float>(Dropouts::level(seconds_, static_cast<double>(amount(DropoutsOn, Depth)),
        static_cast<double>(get(Often)) * 0.01, static_cast<double>(get(Length)) * 0.001));
    centsA_.store(static_cast<float>(w.at(seconds_)), std::memory_order_relaxed);
    primed_ = true;
    left_ = kChunk;
}

void Attic::chunk(float* buf, int32_t frames, bool dustOn) {
    const bool held = isOn(get(TapeStop));
    const float push = 1.0f + now_.drive * 3.0f, level = 1.0f / std::sqrt(push),
                warm = std::min(1.0f, now_.drive * 10.0f);
    const auto gateBy = static_cast<float>(1.0 / (0.05 * sr_));
    const double humBy = 2.0 * math::pi<double> * 50.0 / sr_;
    float outPk = 0.0f;
    for (int32_t i = 0; i < frames; ++i) {
        const auto at = static_cast<std::size_t>(i) * 2u;
        const float dryL = buf[at], dryR = buf[at + 1];
        tape_.write(dryL, dryR);
        stopper_.step(held);
        std::array<float, 2> x{};
        for (std::size_t c = 0; c < 2; ++c) {
            delay_[c] += delayBy_[c];
            x[c] = tape_.read(c, delay_[c]);
            if (stopper_.busy()) {
                const float slowed = tape_.read(c, delay_[c] + stopper_.behind()) * stopper_.level();
                x[c] = slowed + stopper_.live() * (x[c] - slowed);
            }
            x[c] += warm * (std::tanh(x[c] * push) * level - x[c]);
            const float loud = std::fabs(x[c]);
            follow_[c] += (loud > follow_[c] ? followUp_ : followDown_) * (loud - follow_[c]);
        }
        sampler_.process(x[0], x[1], now_.crush);

        dustGate_ += std::clamp((dustOn ? 1.0f : 0.0f) - dustGate_, -gateBy, gateBy);
        dropGain_ += dropSlew_ * (dropout_ - dropGain_);
        float hum = 0.0f;
        if (now_.hum > 1e-6f) {
            hum_ += humBy;
            if (hum_ > 2.0 * math::pi<double>) hum_ -= 2.0 * math::pi<double>;
            hum = now_.hum * 0.02f * static_cast<float>(std::sin(hum_) + 0.5 * std::sin(3.0 * hum_));
        }
        const float t = static_cast<float>(kChunk - left_ + i + 1) / kChunk;
        const float mix = fromMix_ + t * (now_.mix - fromMix_), gain = fromGain_ + t * (now_.gain - fromGain_);
        const float wet = mix + (mix > 0.0f ? stopper_.engaged() * (1.0f - mix) : 0.0f);
        for (std::size_t c = 0; c < 2; ++c) {
            const float under = 1.0f - now_.duck * std::min(1.0f, follow_[c] * 5.0f);
            float y = x[c] + dustGate_ * (under * dust_[c].next(now_.crackle, now_.hiss) + hum);
            y = tone_[c].process(y, now_.high, now_.low, now_.bump, now_.tone) * dropGain_;
            y += now_.room * room_[c].process(y);
            const float dry = c == 0 ? dryL : dryR;
            y = (dry + wet * (y - dry)) * gain;
            buf[at + c] = y;
            outPk = std::max(outPk, std::fabs(y));
        }
    }
    levelA_.store(dropGain_, std::memory_order_relaxed);
    behindA_.store(static_cast<float>((delay_[0] + stopper_.behind()) * 1000.0 / sr_), std::memory_order_relaxed);
    stopA_.store(stopper_.busy() ? 1.0f : 0.0f, std::memory_order_relaxed);
    publish(outPk, frames);
}

void Attic::publish(float outPeak, int32_t frames) {
    const auto keep = static_cast<float>(std::exp(-frames / (0.1 * sr_)));
    outA_.store(std::max(outPeak, outA_.load(std::memory_order_relaxed) * keep), std::memory_order_relaxed);
    stepPeak_ = std::max(stepPeak_, outPeak);
    stepLeft_ -= frames;
    if (stepLeft_ > 0.0) return;
    stepLeft_ += kStep * sr_;
    const int32_t at = ringAt_.load(std::memory_order_relaxed);
    ring_[static_cast<std::size_t>(at)].store(stepPeak_, std::memory_order_relaxed);
    ringAt_.store((at + 1) % kPoints, std::memory_order_release);
    secondsA_.store(static_cast<float>(seconds_), std::memory_order_relaxed);
    stepPeak_ = 0.0f;
}

int32_t Attic::scopeRead(float* out, int32_t maxSamples) const {
    if (!out || maxSamples < kScope) return 0;
    std::fill(out, out + kScope, 0.0f);
    out[S_InPk] = inA_.load(std::memory_order_relaxed);
    out[S_OutPk] = outA_.load(std::memory_order_relaxed);
    out[S_Cents] = centsA_.load(std::memory_order_relaxed);
    out[S_Level] = levelA_.load(std::memory_order_relaxed);
    out[S_Seconds] = secondsA_.load(std::memory_order_relaxed);
    out[S_BehindMs] = behindA_.load(std::memory_order_relaxed);
    out[S_Stopping] = stopA_.load(std::memory_order_relaxed);
    if (maxSamples < kScope + kPoints) return kScope;
    const int32_t at = ringAt_.load(std::memory_order_acquire);
    for (int32_t i = 0; i < kPoints; ++i)
        out[kScope + i] = ring_[static_cast<std::size_t>((at + i) % kPoints)].load(std::memory_order_relaxed);
    return kScope + kPoints;
}

std::string Attic::deviceText(int32_t id) const {
    char b[320];
    const auto db = [](float lin) { return static_cast<double>(lin > 1e-6f ? math::linToDb(lin) : -120.0f); };
    if (id == 1) {
        std::snprintf(b, sizeof b,
            "pitch %+.0f cents - level %.0f %% - %.1f ms behind%s - in %.1f dBFS - out %.1f dBFS",
            static_cast<double>(centsA_.load(std::memory_order_relaxed)),
            static_cast<double>(levelA_.load(std::memory_order_relaxed)) * 100.0,
            static_cast<double>(behindA_.load(std::memory_order_relaxed)),
            stopA_.load(std::memory_order_relaxed) > 0.5f ? " (tape stopping)" : "",
            db(inA_.load(std::memory_order_relaxed)), db(outA_.load(std::memory_order_relaxed)));
        return b;
    }
    if (id == 2) {
        // The wobble over 6.4 s from the song's start, 33 points in cents: the smoke test holds the card's picture to it.
        std::string points;
        const Wobble w = wobble();
        for (int32_t i = 0; i <= 32; ++i) {
            std::snprintf(b, sizeof b, i ? " %.2f" : "%.2f", w.at(i * 0.2));
            points += b;
        }
        return points;
    }
    if (id != 0) return {};
    const auto pct = [this](Param stage, Param p) { return static_cast<double>(amount(stage, p)) * 100.0; };
    std::snprintf(b, sizeof b,
        "age %.0f %% - wow %.0f %% at %.1f Hz, flutter %.0f %% - crackle %.0f %%, hiss %.0f %% - sampler %.0f %% (%.0f "
        "bit, "
        "%.1f kHz) - dropouts %.0f %% - room %.0f %% - tone closed %.0f %% - dry/wet %.0f %%",
        static_cast<double>(get(Age)), pct(WarbleOn, Wow), static_cast<double>(get(Speed)), pct(WarbleOn, Flutter),
        pct(DustOn, Crackle), pct(DustOn, Hiss), pct(SamplerOn, Crush), static_cast<double>(get(Bits)),
        static_cast<double>(get(Rate)) * 0.001, pct(DropoutsOn, Depth), pct(RoomOn, Room), pct(ToneOn, Close),
        static_cast<double>(get(DryWet)));
    return b;
}
} // namespace nota::devices
