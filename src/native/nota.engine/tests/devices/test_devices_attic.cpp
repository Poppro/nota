// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.
//
// Nota Attic (specs/153): the wobble in cents, the same places on every play, each stage on its own,
// the tape stop, silence when nothing plays.

#include "nota/devices/DeviceIds.h"
#include "nota/devices/Register.h"
#include "nota/dsp/Device.h"
#include "nota/dsp/DeviceRegistry.h"
#include "nota/math/Constants.h"

#include <algorithm>
#include <cmath>
#include <cstddef>
#include <cstdint>
#include <initializer_list>
#include <memory>
#include <set>
#include <sstream>
#include <string>
#include <utility>
#include <vector>

#include <catch2/catch_test_macros.hpp>

namespace {

using nota::dsp::Device;
using nota::dsp::DeviceRegistry;

enum : int32_t {
    pAge = 0,
    pMix,
    pDrive,
    pGain,
    pWarbleOn,
    pWow,
    pFlutter,
    pSpeed,
    pUneven,
    pStereo,
    pDustOn,
    pCrackle,
    pHiss,
    pHum,
    pDuck,
    pSamplerOn,
    pCrush,
    pBits,
    pRate,
    pDropoutsOn,
    pDepth,
    pOften,
    pLength,
    pTapeStop,
    pRoomOn,
    pRoom,
    pSize,
    pDark,
    pToneOn,
    pClose,
    pHighs,
    pLows,
    pBump,
    pView,
    kParams
};

constexpr double kSr = 48000.0;
constexpr double kSpb = 24000.0; // 120 BPM
constexpr int32_t kBlock = 256;
constexpr double kPi = nota::math::pi<double>;

using Edits = std::initializer_list<std::pair<int32_t, float>>;

// Everything off, then the edits: one stage at a time.
std::shared_ptr<Device> makeAttic(Edits edits, double sr = kSr) {
    nota::devices::registerBuiltinDevices();
    auto d = DeviceRegistry::createChainEffect(static_cast<int32_t>(nota::devices::AudioEffectKind::Attic));
    REQUIRE(d != nullptr);
    for (const int32_t off : {pDrive, pWarbleOn, pDustOn, pSamplerOn, pDropoutsOn, pRoomOn, pToneOn})
        d->setParam(off, 0.0f);
    for (const auto& [slot, value] : edits) d->setParam(slot, value);
    d->setSampleRate(sr, kBlock);
    return d;
}

std::vector<float> tone(double seconds, double hz, float amp = 0.5f, double from = 0.0, double sr = kSr) {
    std::vector<float> v(static_cast<std::size_t>(seconds * sr) * 2u);
    for (std::size_t i = 0; i < v.size() / 2; ++i)
        v[i * 2] = v[i * 2 + 1] =
            static_cast<float>(amp * std::sin(2.0 * kPi * hz * (from + static_cast<double>(i) / sr)));
    return v;
}

std::vector<float> render(Device& d, std::vector<float> buf, double fromSeconds = 0.0, bool playing = true) {
    const auto frames = static_cast<int32_t>(buf.size() / 2);
    for (int32_t at = 0; at < frames; at += kBlock) {
        const int32_t n = std::min(kBlock, frames - at);
        d.setTransport((fromSeconds * kSr + at) / kSpb, kSpb, playing);
        d.process(buf.data() + static_cast<std::size_t>(at) * 2u, n);
    }
    return buf;
}

float peak(const std::vector<float>& v, double from, double to) {
    float p = 0.0f;
    for (auto i = static_cast<std::size_t>(from * kSr) * 2u; i < static_cast<std::size_t>(to * kSr) * 2u; ++i)
        p = std::max(p, std::fabs(v[i]));
    return p;
}

float maxStep(const std::vector<float>& v, double from = 0.0) {
    float m = 0.0f;
    for (auto i = static_cast<std::size_t>(from * kSr) + 1; i < v.size() / 2; ++i)
        m = std::max(m, std::fabs(v[i * 2] - v[i * 2 - 2]));
    return m;
}

// The pitch of a tone near `hz` in cents, from its upward zero crossings between two times.
double centsOf(const std::vector<float>& v, double hz, double from, double to, std::size_t channel = 0) {
    double first = -1.0, last = -1.0;
    int32_t n = 0;
    for (auto i = static_cast<std::size_t>(from * kSr); i < static_cast<std::size_t>(to * kSr); ++i) {
        const float a = v[i * 2 + channel], b = v[i * 2 + 2 + channel];
        if (a < 0.0f && b >= 0.0f) {
            last = static_cast<double>(i) + static_cast<double>(a) / static_cast<double>(a - b);
            if (first < 0.0) first = last;
            else
                ++n;
        }
    }
    return 1200.0 * std::log2(n * kSr / (last - first) / hz);
}

} // namespace

TEST_CASE("Attic: parameters clamp, round and clone") {
    auto d = makeAttic({});
    REQUIRE(d->paramCount() == kParams);
    CHECK(d->builtinKind() == 33);
    CHECK(std::string(d->paramName(pTapeStop)) == "Tape Stop");
    d->setParam(pBits, 7.6f);
    CHECK(d->getParam(pBits) == 8.0f);
    d->setParam(pRate, 1.0f);
    CHECK(d->getParam(pRate) == 6000.0f);
    d->setParam(pAge, NAN);
    CHECK(d->getParam(pAge) == 100.0f);
    d->setParam(pWow, 77.0f);
    const auto copy = d->clone();
    for (int32_t i = 0; i < kParams; ++i) CHECK(copy->getParam(i) == d->getParam(i));
}

TEST_CASE("Attic: with every stage off, or Dry/wet at 0, the sound passes untouched") {
    const auto in = tone(1.0, 997.0);
    auto off = makeAttic({});
    CHECK(render(*off, in) == in);
    auto dry = makeAttic({{pMix, 0.0f}, {pWarbleOn, 1.0f}, {pDustOn, 1.0f}, {pSamplerOn, 1.0f}, {pRoomOn, 1.0f},
        {pToneOn, 1.0f}, {pDropoutsOn, 1.0f}, {pDrive, 80.0f}});
    const auto out = render(*dry, in);
    float worst = 0.0f;
    for (std::size_t i = 0; i < in.size(); ++i) worst = std::max(worst, std::fabs(out[i] - in[i]));
    CHECK(worst < 1e-6f);
}

TEST_CASE("Attic: the wobble reaches the pitch it says, when it says") {
    auto d = makeAttic({{pWarbleOn, 1.0f}, {pWow, 100.0f}, {pFlutter, 0.0f}, {pUneven, 60.0f}, {pStereo, 0.0f}});
    std::istringstream text(d->deviceText(2)); // 33 points over 6.4 s
    std::vector<double> said;
    for (double v = 0.0; text >> v;) said.push_back(v);
    REQUIRE(said.size() == 33u);
    const auto out = render(*d, tone(6.6, 2000.0));
    double most = 0.0;
    for (std::size_t k = 1; k < 33; ++k) {
        const double t = static_cast<double>(k) * 0.2, heard = centsOf(out, 2000.0, t - 0.01, t + 0.01);
        INFO("at " << t << " s: " << heard << " cents, expected " << said[k]);
        CHECK(std::fabs(heard - said[k]) < 1.5);
        most = std::max(most, std::fabs(heard));
    }
    CHECK(most > 25.0);
}

TEST_CASE("Attic: Stereo sends the sides apart, Age scales the wobble") {
    const auto spread = [](float stereo, float age) {
        auto d = makeAttic({{pWarbleOn, 1.0f}, {pWow, 50.0f}, {pStereo, stereo}, {pAge, age}});
        const auto out = render(*d, tone(3.0, 2000.0));
        double apart = 0.0, size = 0.0;
        for (double t = 0.1; t < 2.9; t += 0.05) {
            const double l = centsOf(out, 2000.0, t, t + 0.02), r = centsOf(out, 2000.0, t, t + 0.02, 1);
            apart = std::max(apart, std::fabs(l - r));
            size = std::max(size, std::fabs(l));
        }
        return std::pair{apart, size};
    };
    CHECK(spread(0.0f, 100.0f).first < 0.01);
    CHECK(spread(100.0f, 100.0f).first > 15.0);
    CHECK(spread(0.0f, 200.0f).second > 1.7 * spread(0.0f, 100.0f).second);
    CHECK(spread(0.0f, 0.0f).second < 0.01);
}

TEST_CASE("Attic: the same place in the song sounds the same however it was reached") {
    const Edits edits{
        {pWarbleOn, 1.0f}, {pWow, 90.0f}, {pFlutter, 60.0f}, {pDropoutsOn, 1.0f}, {pDepth, 90.0f}, {pOften, 100.0f}};
    auto a = makeAttic(edits), b = makeAttic(edits);
    const auto whole = render(*a, tone(8.0, 330.0));
    const double from = 1228.0 * kBlock / kSr; // block boundaries line up
    const auto late = render(*b, tone(8.0 - from, 330.0, 0.5f, from), from);
    float worst = 0.0f;
    const auto shift = static_cast<std::size_t>(1228 * kBlock) * 2u;
    for (std::size_t i = 9600; i < late.size(); ++i) worst = std::max(worst, std::fabs(late[i] - whole[i + shift]));
    CHECK(worst < 0.003f);
}

TEST_CASE("Attic: dropouts come and go without clicks") {
    auto d = makeAttic({{pDropoutsOn, 1.0f}, {pDepth, 100.0f}, {pOften, 100.0f}, {pLength, 100.0f}});
    const auto out = render(*d, tone(20.0, 200.0));
    int32_t holes = 0;
    bool in = false;
    for (double t = 0.0; t < 19.9; t += 0.01) {
        const bool low = peak(out, t, t + 0.01) < 0.1f;
        holes += low && !in ? 1 : 0;
        in = low;
    }
    CHECK(holes > 12);
    CHECK(holes < 40);
    CHECK(maxStep(out) < 1.6f * maxStep(tone(1.0, 200.0)));
}

TEST_CASE("Attic: the sampler holds and rounds") {
    auto d = makeAttic({{pSamplerOn, 1.0f}, {pCrush, 100.0f}, {pBits, 6.0f}, {pRate, 6000.0f}});
    const auto out = render(*d, tone(1.0, 100.0, 0.9f));
    std::set<float> levels;
    int32_t changes = 0;
    for (std::size_t i = 24000; i < 48000 - 1; ++i) {
        levels.insert(out[i * 2]);
        changes += out[i * 2] != out[i * 2 + 2] ? 1 : 0;
    }
    CHECK(levels.size() <= 60u); // 6 bits, up to 0.9
    CHECK(changes <= 3001);      // 6 kHz for half a second
}

TEST_CASE("Attic: dust plays with the song and is silent in a stopped, empty project") {
    const std::vector<float> nothing(static_cast<std::size_t>(kSr) * 2u * 5u, 0.0f);
    const Edits edits{{pDustOn, 1.0f}, {pCrackle, 100.0f}, {pHiss, 100.0f}, {pHum, 50.0f}};
    auto playing = makeAttic(edits);
    CHECK(peak(render(*playing, nothing), 1.0, 5.0) > 0.03f);
    CHECK_FALSE(playing->isIdle());
    render(*playing, nothing, 5.0, false); // stop: it fades, then sleeps
    CHECK(playing->isIdle());
    auto stopped = makeAttic(edits);
    CHECK(peak(render(*stopped, nothing, 0.0, false), 1.2, 5.0) == 0.0f);
}

TEST_CASE("Attic: Duck lowers the dust under the sound") {
    const auto noise = [](float duck) {
        auto d = makeAttic({{pDustOn, 1.0f}, {pCrackle, 0.0f}, {pHiss, 100.0f}, {pDuck, duck}});
        const auto in = tone(2.0, 100.0);
        const auto out = render(*d, in);
        double sum = 0.0;
        for (std::size_t i = 48000; i < in.size(); ++i) sum += std::pow(static_cast<double>(out[i] - in[i]), 2.0);
        return std::sqrt(sum);
    };
    CHECK(noise(100.0f) < 0.2 * noise(0.0f));
}

TEST_CASE("Attic: Close takes the top and the bottom away") {
    const auto level = [](double hz) {
        auto d = makeAttic({{pToneOn, 1.0f}, {pClose, 100.0f}, {pHighs, 2000.0f}, {pLows, 300.0f}, {pBump, 0.0f}});
        return peak(render(*d, tone(1.0, hz)), 0.5, 1.0) / 0.5f;
    };
    CHECK(level(10000.0) < 0.08f);
    CHECK(level(40.0) < 0.2f);
    CHECK(level(800.0) > 0.7f);
}

TEST_CASE("Attic: the room rings on and dies away") {
    auto d = makeAttic({{pRoomOn, 1.0f}, {pRoom, 100.0f}, {pSize, 100.0f}, {pDark, 0.0f}});
    std::vector<float> click(static_cast<std::size_t>(kSr) * 6u, 0.0f);
    click[0] = click[1] = 1.0f;
    const auto out = render(*d, click, 0.0, false);
    CHECK(peak(out, 0.05, 0.2) > 0.005f);
    CHECK(peak(out, 2.8, 3.0) < 1e-4f);
}

TEST_CASE("Attic: the tape stop slows, falls silent and comes back in time") {
    auto d = makeAttic({});
    const auto whole = tone(3.0, 440.0);
    const auto part = [&](double from, double to) {
        return std::vector<float>(whole.begin() + static_cast<std::ptrdiff_t>(from * kSr) * 2,
            whole.begin() + static_cast<std::ptrdiff_t>(to * kSr) * 2);
    };
    auto out = render(*d, part(0.0, 1.0));
    d->setParam(pTapeStop, 1.0f);
    const auto held = render(*d, part(1.0, 2.0), 1.0);
    CHECK(centsOf(held, 440.0, 0.3, 0.4) < -700.0);
    CHECK(centsOf(held, 440.0, 0.02, 0.06) < -30.0);
    CHECK(peak(held, 0.72, 1.0) < 1e-4f);
    d->setParam(pTapeStop, 0.0f);
    const auto back = render(*d, part(2.0, 3.0), 2.0);
    float worst = 0.0f;
    for (std::size_t i = 4800 * 2; i < back.size(); ++i)
        worst = std::max(worst, std::fabs(back[i] - whole[i + 192000]));
    CHECK(worst < 1e-6f);
    out.insert(out.end(), held.begin(), held.end());
    out.insert(out.end(), back.begin(), back.end());
    CHECK(maxStep(out) < 1.3f * maxStep(whole));

    // Part wet, the hand still stops everything.
    auto half = makeAttic({{pMix, 40.0f}, {pTapeStop, 1.0f}});
    CHECK(peak(render(*half, tone(1.0, 440.0)), 0.75, 1.0) < 1e-4f);
}

TEST_CASE("Attic: everything at its limits stays finite and in range at every rate") {
    for (const double sr : {8000.0, 44100.0, 96000.0, 192000.0})
        for (const bool most : {false, true}) {
            auto d = makeAttic({}, sr);
            for (int32_t i = 0; i < kParams; ++i)
                if (i != pTapeStop && i != pGain) d->setParam(i, most ? d->paramMax(i) : d->paramMin(i));
            d->setSampleRate(sr, kBlock);
            const auto out = render(*d, tone(2.0, 220.0, 0.9f, 0.0, sr));
            INFO("rate " << sr << (most ? " most" : " least"));
            CHECK(std::all_of(out.begin(), out.end(), [](float v) { return std::isfinite(v) && std::fabs(v) < 4.0f; }));
        }
}

TEST_CASE("Attic: moving Speed, Size and the switches while it plays does not click") {
    auto d = makeAttic({{pWarbleOn, 1.0f}, {pWow, 60.0f}, {pStereo, 0.0f}});
    const auto in = tone(0.1, 220.0);
    float worst = 0.0f, last = 0.0f;
    for (int32_t k = 0; k < 40; ++k) {
        d->setParam(pSpeed, k % 2 ? 0.3f : 2.5f);
        d->setParam(pWarbleOn, k % 4 < 2 ? 1.0f : 0.0f);
        const auto out = render(*d, in, k * 0.1);
        worst = std::max({worst, maxStep(out), std::fabs(out[0] - last)});
        last = out[out.size() - 2];
    }
    CHECK(worst < 1.6f * maxStep(in));
}
