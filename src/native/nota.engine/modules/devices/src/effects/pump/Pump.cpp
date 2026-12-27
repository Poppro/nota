// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.

#include "Pump.h"
#include "PumpCurves.h"
#include "PumpParams.h"
#include <nota/dsp/Device.h>
#include <nota/math/FastMath.h>
#include <algorithm>
#include <atomic>
#include <cmath>
#include <cstddef>
#include <cstdint>
#include <cstdio>
#include <memory>
#include <string>

namespace nota::devices {
using namespace pump;

namespace {
constexpr std::array<const char*, kCurves> kCurveNames{"Classic", "Tight", "Round", "Late", "Ramp", "Hold", "Snap",
    "Half", "Shallow", "Dip", "Valley", "Double", "Triplet", "Stairs", "Bounce", "Swell"};
constexpr std::array<const char*, 4> kLengthNames{"1/8", "1/4", "1/2", "1/1"};

float slew(double sr, double ms) {
    return static_cast<float>(1.0 - std::exp(-1000.0 / (ms * sr)));
}

float decayPeak(float held, float now) {
    return now > held ? now : held * 0.86f;
}
} // namespace

Pump::Pump() {
    for (int32_t i = 0; i < Count; ++i)
        params_[static_cast<std::size_t>(i)].store(spec(i).initial, std::memory_order_relaxed);
    for (auto& g : binGain_) g.store(1.0f, std::memory_order_relaxed);
    setSampleRate(48000.0, 0);
}

const char* Pump::paramName(int32_t i) const {
    return i >= 0 && i < Count ? spec(i).name : "";
}

float Pump::paramMin(int32_t i) const {
    return i >= 0 && i < Count ? spec(i).min : 0.0f;
}

float Pump::paramMax(int32_t i) const {
    return i >= 0 && i < Count ? spec(i).max : 1.0f;
}

float Pump::getParam(int32_t i) const {
    return i >= 0 && i < Count ? get(i) : 0.0f;
}

void Pump::setParam(int32_t i, float v) {
    if (i < 0 || i >= Count) return;
    params_[static_cast<std::size_t>(i)].store(sanitize(i, v), std::memory_order_relaxed);
}

std::shared_ptr<dsp::Device> Pump::clone() const {
    auto copy = std::make_shared<Pump>();
    for (int32_t i = 0; i < Count; ++i) copy->setParam(i, getParam(i));
    copy->setSidechainSourceTrackId(sidechainSourceTrackId());
    copy->setSampleRate(sr_, 0);
    return copy;
}

void Pump::setSampleRate(double sr, int32_t) {
    sr_ = sr >= 8000.0 ? sr : 48000.0;
    detector_.setSampleRate(sr_);
    for (auto& s : split_) s.setSampleRate(sr_);
    splitHz_ = -1.0f;
    splitOn_ = isOn(get(LowsOnly));
    splitFade_ = 0;
    fastSlew_ = slew(sr_, 1.0);
    slowSlew_ = slew(sr_, 12.0);
    table_.set(static_cast<int32_t>(std::lround(get(Curve))), get(Slope));
    sinceHit_ = 1e9;
    gain_ = 1.0f;
}

void Pump::setTransport(double beatStart, double samplesPerBeat, bool playing) {
    spb_ = samplesPerBeat > 0.0 ? samplesPerBeat : 0.0;
    playing_ = playing && spb_ > 0.0 && std::isfinite(beatStart);
    if (playing_) beat_ = beatStart; // stopped, beat_ runs on by itself
}

void Pump::setTransportInfo(const dsp::TransportInfo& info) {
    if (info.tsNum > 0 && info.tsDenom > 0) barBeats_ = std::clamp(info.tsNum * 4.0 / info.tsDenom, 0.5, 64.0);
}

void Pump::process(float* buf, int32_t frames) {
    if (frames <= 0) return;
    const float* sc = scBuf_ && scFrames_ >= frames ? scBuf_ : nullptr;
    const float* key = sc ? sc : buf;
    const bool audio = isOn(get(Trigger)), loop = isOn(get(Loop));
    table_.set(static_cast<int32_t>(std::lround(get(Curve))), get(Slope));
    detector_.setSensitivity(get(Sens) * 0.01f);
    const double length = kLengthBeats[static_cast<std::size_t>(std::lround(get(Length)))];
    const double inc = 1.0 / (spb_ > 0.0 ? spb_ : sr_ * 0.5); // 120 BPM until the engine says otherwise

    const bool split = isOn(get(LowsOnly));
    if (split != splitOn_) {
        if (split && splitFade_ == 0)
            for (auto& s : split_) s.reset();
        splitOn_ = split;
        splitFade_ = kSplitFade;
    }
    const float hz = std::min(get(Split), static_cast<float>(sr_ * 0.45));
    if (hz != splitHz_) {
        splitHz_ = hz;
        for (auto& s : split_) s.setCutoff(hz);
    }

    const float mixTarget = get(DryWet) * 0.01f;
    const int32_t glide = mixRamp_.begin(mixTarget, frames);
    float mix = mixTarget, inPk = 0.0f, outPk = 0.0f, keyPk = 0.0f;
    double inBar = 0.0;
    for (int32_t i = 0; i < frames; ++i) {
        const auto at = static_cast<std::size_t>(i) * 2u;
        const float level = std::max(std::fabs(key[at]), std::fabs(key[at + 1]));
        keyPk = std::max(keyPk, level);
        const bool hit = detector_.step(level) && audio;

        // ---- where in the curve this sample sits ----
        inBar = beat_ - std::floor(beat_ / barBeats_) * barBeats_;
        double phase = 0.0;
        bool over = false; // Audio: the curve ran out and nothing repeats it
        if (audio) {
            if (hit) {
                sinceHit_ = 0.0;
                hits_.fetch_add(1, std::memory_order_relaxed);
            }
            phase = sinceHit_ / length;
            if (phase >= 1.0) {
                over = !loop || sinceHit_ >= 1e8;
                phase -= std::floor(phase);
            }
            sinceHit_ += inc;
        } else {
            phase = inBar / length;
            phase -= std::floor(phase);
        }
        beat_ += inc;

        // ---- the gain, slewed so a jump in the curve never clicks ----
        if (i < glide) mix = mixRamp_.next();
        const float target = over ? 1.0f : 1.0f - mix * (1.0f - table_.at(phase));
        gain_ += (over ? slowSlew_ : fastSlew_) * (target - gain_);

        const float l = buf[at], r = buf[at + 1];
        float yl = l * gain_, yr = r * gain_;
        if (splitOn_ || splitFade_ > 0) {
            const float sl = split_[0].processLow(l) * gain_ + split_[0].processHigh(l);
            const float sr = split_[1].processLow(r) * gain_ + split_[1].processHigh(r);
            float w = 1.0f;
            if (splitFade_ > 0) w = 1.0f - static_cast<float>(--splitFade_) / static_cast<float>(kSplitFade);
            if (!splitOn_) w = 1.0f - w;
            yl += w * (sl - yl);
            yr += w * (sr - yr);
        }
        buf[at] = yl;
        buf[at + 1] = yr;
        const float in = std::max(std::fabs(l), std::fabs(r));
        inPk = std::max(inPk, in);
        outPk = std::max({outPk, std::fabs(yl), std::fabs(yr)});

        // ---- the bar's history ----
        const int32_t bin = std::min(static_cast<int32_t>(inBar / barBeats_ * kBins), kBins - 1);
        if (bin != bin_) {
            if (bin_ >= 0) {
                const auto b = static_cast<std::size_t>(bin_);
                binOut_[b].store(binPeak_, std::memory_order_relaxed);
                binGain_[b].store(binLow_, std::memory_order_relaxed);
                binHit_[b].store(binMark_, std::memory_order_relaxed);
            }
            bin_ = bin;
            binPeak_ = binMark_ = 0.0f;
            binLow_ = 1.0f;
        }
        binPeak_ = std::max({binPeak_, std::fabs(yl), std::fabs(yr)});
        binLow_ = std::min(binLow_, gain_);
        if (hit) binMark_ = 1.0f;
    }
    scBuf_ = nullptr;

    gainA_.store(gain_, std::memory_order_relaxed);
    inA_.store(decayPeak(inA_.load(std::memory_order_relaxed), inPk), std::memory_order_relaxed);
    outA_.store(decayPeak(outA_.load(std::memory_order_relaxed), outPk), std::memory_order_relaxed);
    keyA_.store(decayPeak(keyA_.load(std::memory_order_relaxed), keyPk), std::memory_order_relaxed);
    extA_.store(sc ? 1.0f : 0.0f, std::memory_order_relaxed);
    posA_.store(static_cast<float>(inBar / barBeats_), std::memory_order_relaxed);
    barA_.store(static_cast<float>(barBeats_), std::memory_order_relaxed);
    playA_.store(playing_ ? 1.0f : 0.0f, std::memory_order_relaxed);
    bpmA_.store(static_cast<float>(60.0 * sr_ * inc), std::memory_order_relaxed);
}

int32_t Pump::scopeRead(float* out, int32_t maxSamples) const {
    if (!out || maxSamples < kScope) return 0;
    out[S_Gain] = gainA_.load(std::memory_order_relaxed);
    out[S_InPk] = inA_.load(std::memory_order_relaxed);
    out[S_OutPk] = outA_.load(std::memory_order_relaxed);
    out[S_KeyPk] = keyA_.load(std::memory_order_relaxed);
    out[S_ExtKey] = extA_.load(std::memory_order_relaxed);
    out[S_Hits] = static_cast<float>(hits_.load(std::memory_order_relaxed));
    out[S_BarPos] = posA_.load(std::memory_order_relaxed);
    out[S_BarBeats] = barA_.load(std::memory_order_relaxed);
    out[S_Playing] = playA_.load(std::memory_order_relaxed);
    out[S_Bpm] = bpmA_.load(std::memory_order_relaxed);
    int32_t n = kScope;
    const std::array<const std::array<std::atomic<float>, kBins>*, 3> bins{&binOut_, &binGain_, &binHit_};
    for (const auto* ring : bins) {
        if (maxSamples < n + kBins) return n;
        for (const auto& v : *ring) out[n++] = v.load(std::memory_order_relaxed);
    }
    return n;
}

std::string Pump::deviceText(int32_t id) const {
    const auto db = [](float lin) { return lin > 1e-6f ? math::linToDb(lin) : -120.0f; };
    char b[256];
    if (id == 1) {
        std::snprintf(b, sizeof b, "gain %.1f dB - in %.1f dBFS - out %.1f dBFS - key %.1f dBFS (%s) - %d hits",
            static_cast<double>(db(gainA_.load(std::memory_order_relaxed))),
            static_cast<double>(db(inA_.load(std::memory_order_relaxed))),
            static_cast<double>(db(outA_.load(std::memory_order_relaxed))),
            static_cast<double>(db(keyA_.load(std::memory_order_relaxed))),
            extA_.load(std::memory_order_relaxed) > 0.5f ? "external" : "own track",
            hits_.load(std::memory_order_relaxed));
        return b;
    }
    if (id == 2) {
        // The current curve as the audio reads it, 33 points: the smoke test holds the card to it.
        std::string points;
        CurveTable table;
        table.set(static_cast<int32_t>(std::lround(get(Curve))), get(Slope));
        for (int32_t i = 0; i <= 32; ++i) {
            std::snprintf(b, sizeof b, i ? " %.3f" : "%.3f", static_cast<double>(table.at(i / 32.0)));
            points += b;
        }
        return points;
    }
    if (id != 0) return {};
    char lows[32] = "";
    if (isOn(get(LowsOnly))) std::snprintf(lows, sizeof lows, " - only under %.0f Hz", static_cast<double>(get(Split)));
    std::snprintf(b, sizeof b, "%s curve - slope %+.0f - every %s - %s%s - dry/wet %.0f %%",
        kCurveNames[static_cast<std::size_t>(std::lround(get(Curve)))], static_cast<double>(get(Slope)),
        kLengthNames[static_cast<std::size_t>(std::lround(get(Length)))],
        !isOn(get(Trigger)) ? "in time with the song"
        : isOn(get(Loop))   ? "from every hit, repeating"
                            : "from every hit",
        lows, static_cast<double>(get(DryWet)));
    return b;
}
} // namespace nota::devices
