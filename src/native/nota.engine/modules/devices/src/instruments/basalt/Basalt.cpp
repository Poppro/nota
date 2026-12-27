// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.
//
// Nota Basalt — see Basalt.h.
#include "Basalt.h"
#include "BasaltMotion.h"
#include "BasaltParams.h"
#include "BasaltPatch.h"
#include "BasaltTables.h"
#include "BasaltVoice.h"
#include <nota/dsp/Instrument.h>
#include <nota/dsp/rt/ExpressionTypes.h>
#include <nota/dsp/rt/MidiControllerTypes.h>
#include <nota/math/FastMath.h>
#include <algorithm>
#include <array>
#include <atomic>
#include <cmath>
#include <cstddef>
#include <cstdint>
#include <cstring>
#include <limits>
#include <memory>
#include <string>
#include <vector>

namespace nota {
using namespace basalt;

Basalt::Basalt() {
    Tables::shared();
    for (int32_t i = 0; i < kParams; ++i)
        pn_[static_cast<std::size_t>(i)].store(defaultOf(i), std::memory_order_relaxed);
    setSampleRate(48000.0);
}

void Basalt::setSampleRate(double sr) {
    sr_ = sr >= 8000.0 ? sr : 48000.0;
    for (auto& v : voice_) v.setSampleRate(sr_);
    for (auto& s : space_) s.prepare(sr_);
    eq_.prepare(sr_);
    gate_.prepare(sr_);
    volumeBy_ = static_cast<float>(1.0 - std::exp(-1.0 / (0.01 * sr_)));
    const float level = get(Volume) / 0.7f;
    volume_ = level * level;
    heldCount_ = 0;
    last_ = -1;
    left_ = 0;
    playing_ = false;
    anchorAt(0.0);
    gate_.wake();
}

void Basalt::setTransport(double beatStart, double samplesPerBeat, bool playing) {
    if (!std::isfinite(beatStart) || !(samplesPerBeat > 0.0)) return;
    const double here = beat();
    if (playing) {
        if (!playing_ || samplesPerBeat != spb_ || std::fabs(here - beatStart) * samplesPerBeat > 2.0)
            anchorAt(beatStart);
    } else if (playing_ || samplesPerBeat != spb_)
        anchorAt(here); // stopped, the movers go on from where they were
    playing_ = playing;
    spb_ = samplesPerBeat;
}

// ---- parameters ------------------------------------------------------------------------------

std::string Basalt::pluginParamId(int32_t i) const {
    return i >= 0 && i < kParams ? idOf(i) : std::string();
}

std::string Basalt::pluginParamName(int32_t i) const {
    return i >= 0 && i < kParams ? nameOf(i) : std::string();
}

std::string Basalt::pluginParamText(int32_t i) const {
    return i >= 0 && i < kParams ? textOf(i, get(i)) : std::string();
}

float Basalt::pluginParamGet(int32_t i) const {
    return i >= 0 && i < kParams ? get(i) : 0.0f;
}

float Basalt::pluginParamDefault(int32_t i) const {
    return i >= 0 && i < kParams ? defaultOf(i) : 0.0f;
}

void Basalt::pluginParamSet(int32_t i, float value) {
    if (i < 0 || i >= kParams || !std::isfinite(value)) return;
    pn_[static_cast<std::size_t>(i)].store(std::clamp(value, 0.0f, 1.0f), std::memory_order_relaxed);
    wake();
}

int32_t Basalt::pluginParamIndexOfId(const std::string& id) const {
    for (int32_t i = 0; i < kParams; ++i)
        if (idOf(i) == id) return i;
    return -1;
}

int32_t Basalt::pluginParamSteps(int32_t i) const {
    return i >= 0 && i < kParams ? stepsOf(i) : 0;
}

std::string Basalt::pluginParamStepText(int32_t i, int32_t step) const {
    const int32_t steps = pluginParamSteps(i);
    return steps > 1 ? textOf(i, static_cast<float>(step) / static_cast<float>(steps - 1)) : std::string();
}

std::vector<uint8_t> Basalt::getState() const {
    std::vector<uint8_t> b(kParams * sizeof(float));
    for (int32_t i = 0; i < kParams; ++i) {
        const float v = get(i);
        std::memcpy(b.data() + static_cast<std::size_t>(i) * sizeof(float), &v, sizeof(float));
    }
    return b;
}

void Basalt::setState(const uint8_t* data, int32_t size) {
    if (!data) return;
    const int32_t n = std::min<int32_t>(kParams, size / static_cast<int32_t>(sizeof(float)));
    for (int32_t i = 0; i < n; ++i) {
        float v = 0.0f;
        std::memcpy(&v, data + static_cast<std::size_t>(i) * sizeof(float), sizeof(float));
        pluginParamSet(i, v);
    }
    wake();
}

std::shared_ptr<Instrument> Basalt::clone() const {
    auto copy = std::make_shared<Basalt>();
    for (int32_t i = 0; i < kParams; ++i) copy->pluginParamSet(i, get(i));
    copy->setSampleRate(sr_);
    return copy;
}

// ---- the hands -------------------------------------------------------------------------------

void Basalt::controller(int32_t ctl, float value) {
    if (ctl == dsp::kCtlModWheel) pluginParamSet(Wheel, value);
    Instrument::controller(ctl, value);
}

void Basalt::noteExpression(int32_t pitch, int32_t dim, float value) {
    if (dim < 0 || dim >= dsp::kExprDims) return;
    wake();
    if (pitch < 0) {
        expression_.set(dim, value);
        return;
    }
    std::array<float, dsp::kExprDims> add{};
    expression_.offsets(bendRange(), add.data());
    for (auto& v : voice_)
        if (v.held() && v.pitch() == pitch) v.expression.set(dim, value, add.data());
}

BasaltVoice& Basalt::freeVoice() {
    for (auto& v : voice_)
        if (!v.active()) return v;
    // The quietest note that has been let go, else the oldest.
    BasaltVoice* best = nullptr;
    for (auto& v : voice_)
        if (!v.held() && (!best || v.level() < best->level())) best = &v;
    if (best) return *best;
    best = voice_.data();
    for (auto& v : voice_)
        if (v.order() < best->order()) best = &v;
    return *best;
}

int32_t Basalt::sounding() const {
    return static_cast<int32_t>(std::ranges::count_if(voice_, [](const BasaltVoice& v) { return v.active(); }));
}

void Basalt::forget(int32_t pitch) {
    auto* const end = held_.data() + heldCount_;
    auto* const at = std::find(held_.data(), end, pitch);
    if (at == end) return;
    std::copy(at + 1, end, at);
    --heldCount_;
}

void Basalt::noteOn(int32_t pitch, float velocity) {
    wake();
    // Played by hand on a stopped song, the movers start with the first note.
    if (!playing_ && sounding() == 0) anchorAt(0.0);
    const bool overlap = heldCount_ > 0;
    forget(pitch);
    if (heldCount_ == held_.size()) forget(held_[0]);
    held_[heldCount_++] = pitch;

    const bool glide = get(Glide) > 0.001f;
    const double from = glide && last_ >= 0 ? static_cast<double>(last_) : std::numeric_limits<double>::quiet_NaN();
    last_ = pitch;
    expression_.offsets(bendRange(), add_.data());
    if (mono()) {
        // The newest voice carries the phrase; whatever else still sounds lets go.
        BasaltVoice& v = voice_[newest_];
        for (auto& o : voice_)
            if (&o != &v && o.held()) o.release();
        if (overlap && v.held()) {
            v.slide(pitch, glide);
            return;
        }
        v.start(pitch, velocity, from, ++order_, add_.data());
        return;
    }
    BasaltVoice& v = freeVoice();
    newest_ = static_cast<std::size_t>(&v - voice_.data());
    v.start(pitch, velocity, from, ++order_, add_.data());
}

void Basalt::noteOff(int32_t pitch) {
    wake();
    forget(pitch);
    if (mono() && heldCount_ > 0 && voice_[newest_].held()) {
        // Back to the newest key still down, in the same phrase.
        const int32_t back = held_[heldCount_ - 1];
        if (voice_[newest_].pitch() != back) {
            voice_[newest_].slide(back, get(Glide) > 0.001f);
            last_ = back;
        }
        return;
    }
    // A repeated note that starts just before the first one ends goes on sounding.
    BasaltVoice* oldest = nullptr;
    for (auto& v : voice_)
        if (v.held() && v.pitch() == pitch && (!oldest || v.order() < oldest->order())) oldest = &v;
    if (oldest) oldest->release();
}

void Basalt::allNotesOff() {
    wake();
    heldCount_ = 0;
    for (auto& v : voice_)
        if (v.held()) v.release();
}

// ---- the sound -------------------------------------------------------------------------------

void Basalt::readPatch() {
    Patch& p = patch_;
    const auto pick = [this](int32_t i) { return indexOf(get(i), stepsOf(i)); };
    const auto real = [this](int32_t i) { return static_cast<double>(get(i)); };
    for (std::size_t t = 1; t < p.base.size(); ++t) p.base[t] = get(kTargetParams[t]);
    p.routeCount = 0;
    for (int32_t r = 0; r < kRoutes; ++r) {
        const int32_t s = pick(routeParam(r, RSource)), t = pick(routeParam(r, RTarget));
        const float amount = (get(routeParam(r, RAmount)) - 0.5f) * 2.0f;
        if (s > 0 && s < kSources && t > 0 && t < kTargets && amount != 0.0f)
            p.routes[static_cast<std::size_t>(p.routeCount++)] = {s, t, amount};
    }
    for (int32_t o = 0; o < kOscs; ++o) {
        const auto n = static_cast<std::size_t>(o);
        p.table[n] = pick(oscParam(o, OTable));
        p.mode[n] = pick(oscParam(o, OMode));
        p.below[n] = pick(oscParam(o, OSemi)) < kSemis / 2;
    }
    p.crossInto = pick(CrossInto);
    for (int32_t f = 0; f < kFilters; ++f) p.filter[static_cast<std::size_t>(f)] = pick(filterParam(f, FType));
    for (int32_t s = 0; s < kInserts; ++s) p.insert[static_cast<std::size_t>(s)] = pick(insertParam(s, SType));
    for (int32_t s = 0; s < kSpaces; ++s) p.space[static_cast<std::size_t>(s)] = pick(spaceParam(s, SType));
    for (int32_t e = 0; e < kEnvs; ++e)
        p.env[static_cast<std::size_t>(e)] = {envSeconds(real(envParam(e, EAttack))),
            envSeconds(real(envParam(e, EDecay))), real(envParam(e, ESustain)), envSeconds(real(envParam(e, ERelease))),
            get(envParam(e, ELoop)) >= 0.5f};
    for (int32_t m = 0; m < kMovers; ++m) {
        MoverSpec& to = p.mover[static_cast<std::size_t>(m)];
        to.kind = pick(moverParam(m, MKind));
        to.beats = kRateBeats[static_cast<std::size_t>(pick(moverParam(m, MRate)))];
        to.blend = real(moverParam(m, MBlend));
        to.glide = real(moverParam(m, MGlide));
        for (int32_t s = 0; s < kSteps; ++s) {
            to.steps[static_cast<std::size_t>(s)] = get(moverParam(m, MStep + s));
            to.shapes[static_cast<std::size_t>(s)] = pick(moverParam(m, MShape + s));
        }
    }
    for (int32_t m = 0; m < kMacros; ++m) p.fixed[static_cast<std::size_t>(SrcMacro + m)] = get(Macro + m);
    p.fixed[SrcWheel] = get(Wheel);
    p.glide = get(Glide) > 0.001f ? 0.004 + real(Glide) * 0.12 : 0.0;
    p.mono = mono();
    p.volume = get(Volume) / 0.7f;
    p.volume *= p.volume;
    p.bendRange = bendRange();
    // The wheel on the card bends like the one on a keyboard.
    expression_.offsets(p.bendRange, add_.data());
    add_[dsp::ExprBend] += (get(Bend) - 0.5f) * 2.0f * p.bendRange;
}

void Basalt::control() {
    // A hair ahead, so a step that starts on this sample has started.
    const double at = beat() + 1e-7;
    for (std::size_t m = 0; m < movers_.size(); ++m) movers_[m] = static_cast<float>(moverAt(patch_.mover[m], at));

    SourceValues from = patch_.fixed;
    const BasaltVoice& lead = voice_[newest_];
    if (lead.active()) from = lead.sources();
    for (std::size_t m = 0; m < movers_.size(); ++m) from[SrcMover + m] = movers_[m];
    const TargetValues now = patch_.mix(from);
    const double echo = 0.75 * spb_ / sr_;
    for (int32_t s = 0; s < kSpaces; ++s)
        space_[static_cast<std::size_t>(s)].set(patch_.space[static_cast<std::size_t>(s)],
            value(now, spaceParam(s, SAmount)), value(now, spaceParam(s, STone)), echo);
    eq_.set(value(now, EqLow), value(now, EqMid), value(now, EqHigh));
    left_ = kChunk;

    for (std::size_t i = 0; i < from.size(); ++i) scope_[kScalars + i].store(from[i], std::memory_order_relaxed);
    for (std::size_t i = 0; i < now.size(); ++i)
        scope_[std::size_t{kScalars} + std::size_t{kSources} + i].store(now[i], std::memory_order_relaxed);
}

void Basalt::render(float* out, int32_t frames) {
    if (!out || frames <= 0) return;
    bool skip = false;
    const uint32_t epoch = gate_.beginBlock(&skip);
    if (skip) {
        count_ += frames;
        return;
    }
    readPatch();
    float peak = 0.0f;
    for (int32_t done = 0; done < frames;) {
        if (left_ == 0) control();
        const int32_t n = std::min(left_, frames - done);
        std::array<float, kChunk> l{}, r{};
        for (auto& v : voice_)
            if (v.active()) v.render(patch_, movers_, add_.data(), l.data(), r.data(), n);
        for (int32_t i = 0; i < n; ++i) {
            float a = l[static_cast<std::size_t>(i)], b = r[static_cast<std::size_t>(i)];
            for (auto& s : space_) s.process(a, b);
            eq_.process(a, b);
            volume_ += volumeBy_ * (patch_.volume - volume_);
            a = math::tanhPrecise(a * volume_) * 0.8f;
            b = math::tanhPrecise(b * volume_) * 0.8f;
            peak = std::max({peak, std::fabs(a), std::fabs(b)});
            out[static_cast<std::ptrdiff_t>(done + i) * 2] += a;
            out[static_cast<std::ptrdiff_t>(done + i) * 2 + 1] += b;
        }
        done += n;
        left_ -= n;
        count_ += n;
    }
    publish(peak);
    gate_.observe(sounding() > 0 || peak > 1e-5f, frames, epoch);
}

void Basalt::publish(float peak) {
    const int32_t voices = sounding();
    voicesA_.store(voices, std::memory_order_relaxed);
    scope_[S_Beat].store(static_cast<float>(std::fmod(beat(), 64.0)), std::memory_order_relaxed);
    scope_[S_Voices].store(static_cast<float>(voices), std::memory_order_relaxed);
    scope_[S_OutPk].store(peak, std::memory_order_relaxed);
    scope_[S_Playing].store(playing_ ? 1.0f : 0.0f, std::memory_order_relaxed);
}

int32_t Basalt::scopeRead(float* out, int32_t maxN) const {
    if (!out || maxN <= 0) return 0;
    const int32_t n = std::min(maxN, kScope);
    for (int32_t i = 0; i < n; ++i) out[i] = scope_[static_cast<std::size_t>(i)].load(std::memory_order_relaxed);
    return n;
}
} // namespace nota
