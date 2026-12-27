// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.
//
// Nota Pump (specs/152): the curve in time with the song, hits from a key, Lows only, no clicks.

#include "nota/devices/DeviceIds.h"
#include "nota/devices/Register.h"
#include "nota/dsp/Device.h"
#include "nota/dsp/DeviceRegistry.h"
#include "nota/math/Constants.h"

#include <algorithm>
#include <cmath>
#include <cstddef>
#include <cstdint>
#include <memory>
#include <string>
#include <vector>

#include <catch2/catch_test_macros.hpp>

namespace {

using nota::dsp::Device;
using nota::dsp::DeviceRegistry;

enum : int32_t { pMix = 0, pCurve, pSlope, pLength, pTrigger, pSens, pLoop, pLows, pSplit, pView, kParams };

constexpr double kSr = 48000.0;
constexpr double kSpb = 24000.0; // 120 BPM
constexpr int32_t kBlock = 256;
constexpr double kPi = nota::math::pi<double>;
constexpr int32_t kHitsScalar = 5;

std::shared_ptr<Device> makePump() {
    nota::devices::registerBuiltinDevices();
    auto d = DeviceRegistry::createChainEffect(static_cast<int32_t>(nota::devices::AudioEffectKind::Pump));
    REQUIRE(d != nullptr);
    d->setSampleRate(kSr, kBlock);
    return d;
}

std::vector<float> tone(double beats, double hz, float amp = 0.5f) {
    std::vector<float> v(static_cast<std::size_t>(beats * kSpb) * 2u);
    for (std::size_t i = 0; i < v.size() / 2; ++i)
        v[i * 2] = v[i * 2 + 1] =
            hz <= 0.0 ? amp : static_cast<float>(amp * std::sin(2.0 * kPi * hz * static_cast<double>(i) / kSr));
    return v;
}

// A click with a short body at each beat in `at`.
std::vector<float> kicks(double beats, const std::vector<double>& at, float amp = 0.7f) {
    auto v = tone(beats, 0.0, 0.0f);
    for (const double b : at)
        for (int32_t i = 0; i < 9600; ++i) {
            const std::size_t k = static_cast<std::size_t>(b * kSpb) + static_cast<std::size_t>(i);
            if (k >= v.size() / 2) break;
            const double t = i / kSr;
            v[k * 2] += static_cast<float>(amp * std::sin(2.0 * kPi * 55.0 * t + 0.6) * std::exp(-t / 0.06));
            v[k * 2 + 1] = v[k * 2];
        }
    return v;
}

std::vector<float> render(Device& d, std::vector<float> buf, const std::vector<float>* key = nullptr,
    double startBeat = 0.0, bool playing = true) {
    const auto frames = static_cast<int32_t>(buf.size() / 2);
    for (int32_t at = 0; at < frames; at += kBlock) {
        const int32_t n = std::min(kBlock, frames - at);
        d.setTransport(startBeat + at / kSpb, kSpb, playing);
        if (key) d.feedSidechain(key->data() + static_cast<std::size_t>(at) * 2u, n);
        d.process(buf.data() + static_cast<std::size_t>(at) * 2u, n);
    }
    return buf;
}

float at(const std::vector<float>& v, double beat) {
    return v[static_cast<std::size_t>(beat * kSpb) * 2u];
}

float peak(const std::vector<float>& v, double from, double to) {
    float p = 0.0f;
    for (auto i = static_cast<std::size_t>(from * kSpb); i < static_cast<std::size_t>(to * kSpb); ++i)
        p = std::max(p, std::fabs(v[i * 2]));
    return p;
}

float maxStep(const std::vector<float>& v) {
    float m = 0.0f;
    for (std::size_t i = 1; i < v.size() / 2; ++i) m = std::max(m, std::fabs(v[i * 2] - v[i * 2 - 2]));
    return m;
}

float hitCount(const Device& d) {
    std::vector<float> s(4096);
    REQUIRE(d.scopeRead(s.data(), 4096) > kHitsScalar);
    return s[kHitsScalar];
}

} // namespace

TEST_CASE("Pump: parameters clamp, round and clone") {
    auto d = makePump();
    REQUIRE(d->paramCount() == kParams);
    CHECK(d->builtinKind() == 32);
    d->setParam(pCurve, 6.4f);
    CHECK(d->getParam(pCurve) == 6.0f);
    d->setParam(pSplit, 9000.0f);
    CHECK(d->getParam(pSplit) == 1000.0f);
    d->setParam(pSlope, NAN);
    CHECK(d->getParam(pSlope) == 0.0f);
    d->setParam(pMix, 35.0f);
    d->setSidechainSourceTrackId(7);
    const auto copy = d->clone();
    for (int32_t i = 0; i < kParams; ++i) CHECK(copy->getParam(i) == d->getParam(i));
    CHECK(copy->sidechainSourceTrackId() == 7);
}

TEST_CASE("Pump: every curve stays between silence and full level and never clicks") {
    for (int32_t curve = 0; curve < 16; ++curve)
        for (const float slope : {-100.0f, 0.0f, 100.0f}) {
            auto d = makePump();
            d->setParam(pCurve, static_cast<float>(curve));
            d->setParam(pSlope, slope);
            const auto out = render(*d, tone(8.0, 0.0));
            INFO("curve " << curve << " slope " << slope);
            CHECK(std::all_of(out.begin(), out.end(), [](float v) { return v >= -1e-6f && v <= 0.5f + 1e-6f; }));
            // At −100 the dip is over within a few ms, so the 1 ms smoothing keeps it shallower.
            CHECK(*std::min_element(out.begin(), out.end()) < (slope < 0.0f ? 0.42f : 0.3f));
            CHECK(maxStep(out) < 0.02f); // 0.5 to 0 in one sample would be 0.5
        }
}

TEST_CASE("Pump: the curve follows the song at every Length") {
    const double lengths[4] = {0.5, 1.0, 2.0, 4.0};
    for (int32_t k = 0; k < 4; ++k) {
        auto d = makePump();
        d->setParam(pLength, static_cast<float>(k));
        const auto out = render(*d, tone(8.0, 0.0));
        for (double b = lengths[k]; b + lengths[k] <= 8.0; b += lengths[k]) {
            INFO("length " << lengths[k] << " beat " << b);
            CHECK(at(out, b + lengths[k] * 0.03) < 0.06f);
            CHECK(at(out, b + lengths[k] * 0.9) > 0.49f);
        }
    }
}

TEST_CASE("Pump: starting mid-song lands on the same place in the curve") {
    auto a = makePump();
    auto b = makePump();
    const auto whole = render(*a, tone(8.0, 0.0));
    const auto late = render(*b, tone(4.0, 0.0), nullptr, 3.3);
    for (double t = 0.05; t < 4.0; t += 0.01) CHECK(std::fabs(at(late, t) - at(whole, 3.3 + t)) < 0.003f);
}

TEST_CASE("Pump: a whole-bar curve restarts on the bar in 3/4") {
    auto d = makePump();
    d->setParam(pLength, 3.0f);
    nota::dsp::TransportInfo info;
    info.tsNum = 3;
    d->setTransportInfo(info);
    const auto out = render(*d, tone(9.0, 0.0));
    CHECK(at(out, 3.05) < 0.02f);
    CHECK(at(out, 6.05) < 0.02f);
    CHECK(at(out, 4.05) > 0.05f);
}

TEST_CASE("Pump: Dry/wet 0 is the input, 50 % halves the dip") {
    auto d = makePump();
    d->setParam(pMix, 0.0f);
    d->setSampleRate(kSr, kBlock);
    const auto in = tone(2.0, 220.0);
    const auto dry = render(*d, in);
    float worst = 0.0f;
    for (std::size_t i = 2048; i < in.size(); ++i) worst = std::max(worst, std::fabs(dry[i] - in[i]));
    CHECK(worst < 1e-5f);
    d->setParam(pMix, 50.0f);
    const auto half = render(*d, tone(4.0, 0.0));
    CHECK(std::fabs(at(half, 2.03) - 0.25f) < 0.01f);
}

TEST_CASE("Pump: Lows only ducks the lows and leaves the highs") {
    auto d = makePump();
    d->setParam(pLows, 1.0f);
    d->setSampleRate(kSr, kBlock);
    const auto low = render(*d, tone(4.0, 50.0));
    const auto high = render(*d, tone(4.0, 4000.0));
    CHECK(peak(low, 2.01, 2.05) < 0.1f);
    CHECK(peak(low, 2.8, 2.95) > 0.45f);
    CHECK(peak(high, 2.01, 2.05) > 0.48f);
    CHECK(peak(high, 0.5, 4.0) < 0.52f);
}

TEST_CASE("Pump: Audio ducks on every hit of the key and only then") {
    const std::vector<double> at4{1.0, 2.0, 2.75, 3.5, 5.0};
    const auto key = kicks(6.0, at4);
    auto d = makePump();
    d->setParam(pTrigger, 1.0f);
    const auto out = render(*d, tone(6.0, 0.0), &key);
    CHECK(hitCount(*d) == 5.0f);
    CHECK(at(out, 0.5) > 0.49f); // nothing before the first hit
    for (const double b : at4) {
        INFO("hit at " << b);
        CHECK(at(out, b + 0.03) < 0.06f);
        CHECK(at(out, b + 0.72) > (b == 2.0 ? 0.48f : 0.0f));
    }
    CHECK(at(out, 4.8) > 0.49f); // one shot: it stays up until the next hit

    auto looped = makePump();
    looped->setParam(pTrigger, 1.0f);
    looped->setParam(pLoop, 1.0f);
    const auto rep = render(*looped, tone(6.0, 0.0), &key);
    CHECK(at(rep, 0.5) > 0.49f);  // no hit yet, nothing to repeat
    CHECK(at(rep, 4.54) < 0.06f); // 3.5 + one Length
}

TEST_CASE("Pump: quiet hits count, a held note counts once") {
    const std::vector<double> four{0.5, 1.5, 2.5, 3.5};
    const auto quiet = kicks(4.0, four, 0.05f);
    auto d = makePump();
    d->setParam(pTrigger, 1.0f);
    render(*d, tone(4.0, 0.0), &quiet);
    CHECK(hitCount(*d) == 4.0f);

    for (const double hz : {41.0, 110.0, 440.0}) {
        auto held = makePump();
        held->setParam(pTrigger, 1.0f);
        const auto note = tone(8.0, hz);
        render(*held, tone(8.0, 0.0), &note);
        INFO("held " << hz << " Hz");
        CHECK(hitCount(*held) == 1.0f);
    }
}

TEST_CASE("Pump: stopped, it keeps pumping at the song's tempo") {
    auto d = makePump();
    const auto out = render(*d, tone(8.0, 0.0), nullptr, 2.0, false);
    CHECK(*std::min_element(out.begin() + 4000, out.end()) < 0.02f);
    CHECK(*std::max_element(out.begin() + 4000, out.end()) > 0.49f);
}
