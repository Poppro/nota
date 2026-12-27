// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.
//
// Nota Basalt — one note. See BasaltVoice.h.
#include "BasaltVoice.h"
#include "BasaltMotion.h"
#include "BasaltParams.h"
#include "BasaltPatch.h"
#include "BasaltTables.h"
#include <nota/dsp/rt/ExpressionTypes.h>
#include <nota/math/Constants.h>
#include <nota/math/FastMath.h>
#include <algorithm>
#include <array>
#include <cmath>
#include <cstddef>
#include <cstdint>

namespace nota::basalt {
namespace {
double fraction(double x) {
    return x - std::floor(x);
}

// The step of Sync's restart, rounded off over a sample on both sides.
float softStep(double phase, double inc) {
    if (phase < inc) {
        const auto t = static_cast<float>(phase / inc);
        return t + t - t * t - 1.0f;
    }
    if (phase > 1.0 - inc) {
        const auto t = static_cast<float>((phase - 1.0) / inc);
        return t * t + t + t + 1.0f;
    }
    return 0.0f;
}

float driven(float x, float drive) {
    return math::tanhPrecise(x * drive) / std::sqrt(drive);
}

float insertShape(int32_t type, float x, float amount) {
    if (type == 1) return math::tanhPrecise(x * (1.0f + amount * 9.0f)) * 0.7f;
    if (type == 2) return std::round(x * 12.0f) / 12.0f;
    return static_cast<float>(std::sin(x * (1.0f + amount * 6.0f))) * 0.8f;
}
} // namespace

void BasaltVoice::setSampleRate(double sr) {
    sr_ = sr;
    kill();
}

void BasaltVoice::kill() {
    active_ = false;
    for (auto& e : env_) e.stop();
    amp_ = {};
}

void BasaltVoice::start(int32_t pitch, float velocity, double from, uint32_t order, const float add[dsp::kExprDims]) {
    const bool stolen = active_;
    active_ = true;
    pitch_ = pitch;
    order_ = order;
    velocity_ = velocity;
    semis_ = std::isnan(from) ? pitch : from;
    expression.reset(add);
    for (auto& e : env_) e.start(stolen);
    left_ = 0;
    if (stolen) return; // its phases and filters go on, so taking a voice doesn't click
    fresh_ = true;
    // The same note starts the same way every time.
    for (int32_t o = 0; o < kOscs; ++o)
        for (int32_t u = 0; u < kUnison; ++u)
            osc_[static_cast<std::size_t>(o)].phase[static_cast<std::size_t>(u)] =
                u == 0 && o == 0 ? 0.0 : fraction(u * 0.37 + o * 0.21 + pitch * 0.13);
    rng_ = 0x9E3779B9u ^ (static_cast<uint32_t>(pitch) * 2654435761u);
    crossPhase_ = 0.0;
    noiseLow_ = 0.0f;
    side_ = {};
}

void BasaltVoice::slide(int32_t pitch, bool glide) {
    pitch_ = pitch;
    if (!glide) semis_ = pitch;
}

void BasaltVoice::release() {
    for (auto& e : env_) e.release();
}

float BasaltVoice::Svf::process(float x, float g, float k, int32_t type) {
    const float h = (x - a * (g + k) - b) / (1.0f + g * (g + k));
    const float band = g * h + a, low = g * band + b;
    a = band + g * h;
    b = low + g * band;
    switch (type) {
    case 2: return band * k * 1.2f;
    case 3: return h;
    case 4: return low + h;
    default: return low;
    }
}

void BasaltVoice::control(const Patch& p, const std::array<float, kMovers>& movers, const float add[dsp::kExprDims]) {
    const double dt = kChunk / sr_;
    for (std::size_t e = 0; e < kEnvs; ++e) from_[SrcEnv + e] = static_cast<float>(env_[e].step(p.env[e], dt));
    for (std::size_t m = 0; m < kMovers; ++m) from_[SrcMover + m] = movers[m];
    for (std::size_t m = 0; m < kMacros; ++m) from_[SrcMacro + m] = p.fixed[SrcMacro + m];
    expression.tick(add, static_cast<float>(1.0 - std::exp(-dt / 0.003)));
    from_[SrcVelocity] = velocity_;
    from_[SrcKey] = static_cast<float>((pitch_ - 60) / (12.0 * 9.3));
    from_[SrcWheel] = p.fixed[SrcWheel];
    from_[SrcPressure] = expression.pressure();
    now_ = p.mix(from_);
    const auto v = [this](int32_t param) { return value(now_, param); };
    const auto square = [](float x) { return x * x; };

    // The pitch closes in on the note.
    semis_ = p.glide > 0.0 ? pitch_ + (semis_ - pitch_) * std::exp(-dt / p.glide) : pitch_;
    const double note = 440.0 * std::exp2((semis_ + static_cast<double>(expression.bend()) - 69.0) / 12.0) / sr_;

    // Another number of voices: down, change, up.
    const auto wanted = static_cast<int32_t>(unisonOf(static_cast<double>(v(Unison))));
    if (fresh_) voices_ = wanted;
    const bool changing = wanted != voices_;
    if (changing && gather_.now < 1e-3f) voices_ = wanted;
    gather_.to(
        changing && voices_ != wanted ? std::max(0.0f, gather_.now - 0.1f) : std::min(1.0f, gather_.now + 0.1f), false);
    if (fresh_) gather_ = {1.0f, 0.0f};

    const double crossRatio = std::exp2(std::round(static_cast<double>(v(CrossPitch)) * 4.0) - 1.0);
    crossInc_ = note * crossRatio;
    crossBend_.to(v(CrossBend), fresh_);
    crossRing_.to(v(CrossRing), fresh_);
    crossMove_.to(v(CrossMove), fresh_);
    const double wide = static_cast<double>(v(Detune)) * 0.01445;
    const Tables& tables = Tables::shared();
    for (int32_t i = 0; i < kOscs; ++i) {
        Osc& o = osc_[static_cast<std::size_t>(i)];
        const auto n = static_cast<std::size_t>(i);
        const float shape = v(oscParam(i, OShape)), level = v(oscParam(i, OLevel));
        o.copies = p.below[n] ? 1 : voices_;
        o.position.to(v(oscParam(i, OPosition)), fresh_);
        o.shape.to(shape, fresh_);
        o.level.to(square(level) * 0.3f / std::sqrt(static_cast<float>(o.copies)), fresh_);
        o.on = level > 0.004f || o.level.now > 1e-5f;
        const double inc = note * std::exp2((static_cast<double>(v(oscParam(i, OSemi))) - 0.5) * 48.0 / 12.0);
        if (fresh_) o.inc = inc;
        o.incBy = (inc - o.inc) / kChunk;
        for (int32_t u = 0; u < o.copies; ++u) {
            const auto c = static_cast<std::size_t>(u);
            const double side = o.copies > 1 ? 2.0 * u / (o.copies - 1) - 1.0 : 0.0;
            o.ratio[c] = 1.0 + side * wide;
            o.left[c] = static_cast<float>(1.0 - side * 0.8);
            o.right[c] = static_cast<float>(1.0 + side * 0.8);
        }
        double fastest = inc * (1.0 + wide) * warpSpeed(p.mode[n], static_cast<double>(shape));
        if (i == p.crossInto)
            fastest += 0.5 * 0.6 * static_cast<double>(crossBend_.now) * 2.0 * math::pi<double> * crossInc_;
        o.wave = tables.level(p.table[n], Tables::levelFor(fastest));
    }

    // One-poles are set for 48 kHz and keep their time at other rates.
    const auto pole = [this](float at48) {
        return 1.0f - static_cast<float>(std::pow(1.0 - static_cast<double>(at48), 48000.0 / sr_));
    };
    noise_.to(v(Noise) * 0.5f, fresh_);
    noiseBy_ = pole(0.02f + square(v(Colour)) * 0.9f);
    feedback_.to(v(Feedback) * 0.8f, fresh_);
    in2_.to(v(In2), fresh_);
    out_.to(v(Out), fresh_);
    for (int32_t f = 0; f < kFilters; ++f) {
        const auto n = static_cast<std::size_t>(f);
        const double hz = std::min(cutoffHz(static_cast<double>(v(filterParam(f, FCutoff)))), 0.45 * sr_);
        g_[n].to(static_cast<float>(std::tan(math::pi<double> * hz / sr_)), fresh_);
        k_[n].to(1.0f / (0.6f + square(v(filterParam(f, FReso))) * 14.0f), fresh_);
        drive_[n].to(1.0f + v(filterParam(f, FDrive)) * 5.0f, fresh_);
    }
    for (int32_t s = 0; s < kInserts; ++s) {
        const auto n = static_cast<std::size_t>(s);
        insert_[n].to(p.insert[n] > 0 ? v(insertParam(s, SAmount)) : 0.0f, fresh_);
        tone_[n] = pole(0.04f + square(v(insertParam(s, STone))) * 0.9f);
    }
    // Pressing a key harder is louder, as on Nota's other synths; the Pressure source comes on top.
    amp_.to(static_cast<float>(env_[0].level()) * (0.35f + 0.65f * velocity_) * 1.5f *
                (1.0f + 0.5f * expression.pressure()),
        false);
    fresh_ = false;
    left_ = kChunk;
}

void BasaltVoice::oscillators(const Patch& p, float& l, float& r) {
    const float bend = crossBend_.next(), ring = crossRing_.next(), move = crossMove_.next();
    const bool crossing = bend > 1e-4f || ring > 1e-4f || move > 1e-4f;
    crossPhase_ = fraction(crossPhase_ + crossInc_);
    const float x = crossing ? math::sinPhase(static_cast<float>(crossPhase_)) : 0.0f;
    const float together = gather_.next();
    for (std::size_t n = 0; n < kOscs; ++n) {
        Osc& o = osc_[n];
        o.inc += o.incBy;
        const float level = o.level.next(), shape = o.shape.next();
        float position = o.position.next();
        const bool hit = crossing && static_cast<int32_t>(n) == p.crossInto;
        if (!o.on) {
            for (int32_t u = 0; u < o.copies; ++u) {
                double& ph = o.phase[static_cast<std::size_t>(u)];
                ph = fraction(ph + o.inc * o.ratio[static_cast<std::size_t>(u)]);
            }
            continue;
        }
        if (hit) position = std::clamp(position + move * 0.5f * x, 0.0f, 1.0f);
        const auto s = static_cast<double>(shape);
        // Sync restarts the cycle in the middle of a wave: that step is what softStep rounds off.
        const bool sync = p.mode[n] == 1 && shape >= 0.005f && !hit;
        const float step = sync ? -Tables::read(o.wave, fraction(1.0 + 3.0 * s), position) : 0.0f;
        float a = 0.0f, b = 0.0f;
        for (int32_t u = 0; u < o.copies; ++u) {
            const auto c = static_cast<std::size_t>(u);
            const double inc = o.inc * o.ratio[c];
            double ph = o.phase[c] + inc;
            if (ph >= 1.0) ph = fraction(ph);
            o.phase[c] = ph;
            const double at = hit ? fraction(ph + static_cast<double>(bend * 0.6f * x)) : ph;
            float y = Tables::read(o.wave, warp(at, p.mode[n], s), position);
            if (sync) y += step * 0.5f * softStep(ph, inc);
            a += y * o.left[c];
            b += y * o.right[c];
        }
        const float g = level * (p.below[n] ? 1.0f : together) * (hit ? 1.0f - ring + ring * x : 1.0f);
        l += a * g;
        r += b * g;
    }
    const float loud = noise_.next();
    if (loud > 1e-5f) {
        rng_ ^= rng_ << 13;
        rng_ ^= rng_ >> 17;
        rng_ ^= rng_ << 5;
        noiseLow_ += noiseBy_ * (static_cast<float>(rng_) * 4.6566129e-10f - 1.0f - noiseLow_);
        l += noiseLow_ * loud;
        r += noiseLow_ * loud;
    }
}

float BasaltVoice::path(const Patch& p, std::size_t c, float x) {
    Side& s = side_[c];
    x += s.back * feedback_.now;
    float a = s.filter[0].process(driven(x, drive_[0].now), g_[0].now, k_[0].now, p.filter[0]);
    if (p.filter[0] == 0) a = s.filter[1].process(a, g_[0].now, 1.0f / 0.7f, 0);
    const float into = x * in2_.now + a * (1.0f - in2_.now);
    float b = s.filter[2].process(driven(into, drive_[1].now), g_[1].now, k_[1].now, p.filter[1]);
    if (p.filter[1] == 0) b = s.filter[3].process(b, g_[1].now, 1.0f / 0.7f, 0);
    float y = math::tanhPrecise(a * (1.0f - out_.now) + b * out_.now);
    s.back = y;
    for (std::size_t i = 0; i < kInserts; ++i) {
        const float amount = insert_[i].now;
        if (amount < 1e-4f) continue;
        s.tone[i] += tone_[i] * (insertShape(p.insert[i], y, amount) - s.tone[i]);
        y += amount * (s.tone[i] * 1.3f - y);
    }
    return y;
}

void BasaltVoice::render(const Patch& p, const std::array<float, kMovers>& movers, const float add[dsp::kExprDims],
    float* l, float* r, int32_t frames) {
    for (int32_t i = 0; i < frames; ++i) {
        if (left_ == 0) {
            if (env_[0].released() && env_[0].level() < 1e-4) {
                kill();
                return;
            }
            control(p, movers, add);
        }
        --left_;
        float a = 0.0f, b = 0.0f;
        oscillators(p, a, b);
        feedback_.next();
        in2_.next();
        out_.next();
        for (std::size_t f = 0; f < kFilters; ++f) {
            g_[f].next();
            k_[f].next();
            drive_[f].next();
        }
        for (auto& s : insert_) s.next();
        const float amp = amp_.next();
        l[i] += path(p, 0, a) * amp;
        r[i] += path(p, 1, b) * amp;
    }
}
} // namespace nota::basalt
