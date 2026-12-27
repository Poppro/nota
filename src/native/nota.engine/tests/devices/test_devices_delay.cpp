// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.
//
// Nota Delay's note values: every one echoes on its beat, the ones faster than 1/16 sit below 0, and
// a value saved before those were added still plays the note it did.

#include "nota/devices/DeviceIds.h"
#include "nota/devices/Register.h"
#include "nota/dsp/Device.h"
#include "nota/dsp/DeviceRegistry.h"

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

enum : int32_t { pSync = 0, pDivL = 3, pDivR = 4, pLink = 5, pFeedback = 6, pWowDepth = 10, pWetOnly = 22 };

constexpr double kSr = 48000.0;
constexpr double kSpb = 36000.0; // 80 BPM
constexpr int32_t kBlock = 256;

std::shared_ptr<Device> makeDelay(float div) {
    nota::devices::registerBuiltinDevices();
    auto d = DeviceRegistry::createChainEffect(static_cast<int32_t>(nota::devices::AudioEffectKind::Delay));
    REQUIRE(d != nullptr);
    d->setParam(pSync, 1.0f);
    d->setParam(pDivL, div);
    d->setParam(pLink, 1.0f);
    d->setParam(pFeedback, 0.9f);
    d->setParam(pWowDepth, 0.0f);
    d->setParam(pWetOnly, 1.0f);
    d->setSampleRate(kSr, kBlock);
    return d;
}

// Where the echoes of one click land, in samples after it.
std::vector<double> echoes(Device& d, int32_t count, double expected) {
    const auto settle = static_cast<int32_t>(kSr); // the set time has arrived
    const auto frames = settle + static_cast<int32_t>(expected * (count + 0.5));
    std::vector<float> buf(static_cast<std::size_t>(frames) * 2u, 0.0f);
    buf[static_cast<std::size_t>(settle) * 2u] = buf[static_cast<std::size_t>(settle) * 2u + 1u] = 1.0f;
    for (int32_t at = 0; at < frames; at += kBlock) {
        d.setTransport(at / kSpb, kSpb, true);
        d.process(buf.data() + static_cast<std::size_t>(at) * 2u, std::min(kBlock, frames - at));
    }
    std::vector<double> at;
    for (int32_t k = 1; k <= count; ++k) {
        const auto from = settle + static_cast<int32_t>(expected * (k - 0.5));
        const auto to = settle + static_cast<int32_t>(expected * (k + 0.5));
        int32_t best = from;
        for (int32_t i = from; i < to && i < frames; ++i)
            if (std::fabs(buf[static_cast<std::size_t>(i) * 2u]) > std::fabs(buf[static_cast<std::size_t>(best) * 2u]))
                best = i;
        CHECK(std::fabs(buf[static_cast<std::size_t>(best) * 2u]) > 0.05f);
        at.push_back(best - settle);
    }
    return at;
}

struct Note {
    const char* name;
    double beats;
    float value;
};

} // namespace

TEST_CASE("Delay: every note value echoes on its beat") {
    const Note notes[] = {{"1/64", 0.0625, -4.0f / 7.0f}, {"1/32T", 1.0 / 12.0, -3.0f / 7.0f},
        {"1/32", 0.125, -2.0f / 7.0f}, {"1/16T", 1.0 / 6.0, -1.0f / 7.0f}, {"1/16", 0.25, 0.0f},
        {"1/8T", 1.0 / 3.0, 1.0f / 7.0f}, {"1/8", 0.5, 2.0f / 7.0f}, {"1/8.", 0.75, 3.0f / 7.0f},
        {"1/4T", 2.0 / 3.0, 4.0f / 7.0f}, {"1/4", 1.0, 5.0f / 7.0f}, {"1/4.", 1.5, 6.0f / 7.0f}, {"1/2", 2.0, 1.0f}};
    for (const Note& n : notes) {
        INFO(n.name);
        auto d = makeDelay(n.value);
        const double samples = n.beats * kSpb;
        const auto at = echoes(*d, 3, samples);
        for (std::size_t k = 0; k < at.size(); ++k)
            CHECK(std::fabs(at[k] - samples * static_cast<double>(k + 1)) <= 3.0 * static_cast<double>(k + 1));
        CHECK(d->deviceText(0).find("Sync " + std::string(n.name) + " / " + n.name + " ") != std::string::npos);
    }
}

TEST_CASE("Delay: saved note values keep their timing") {
    // As the factory presets and older projects write them (three decimals), and the default.
    const Note saved[] = {{"1/16", 0.25, 0.0f}, {"1/8T", 1.0 / 3.0, 0.143f}, {"1/8", 0.5, 0.286f},
        {"1/8.", 0.75, 0.429f}, {"1/4T", 2.0 / 3.0, 0.571f}, {"1/4", 1.0, 0.714f}, {"1/4.", 1.5, 0.857f},
        {"1/2", 2.0, 1.0f}};
    for (const Note& n : saved) {
        INFO(n.name);
        auto d = makeDelay(n.value);
        CHECK(std::fabs(echoes(*d, 1, n.beats * kSpb)[0] - n.beats * kSpb) <= 3.0);
        CHECK(d->getParam(pDivL) == n.value);
    }
}

TEST_CASE("Delay: only the note values go below zero") {
    auto d = makeDelay(0.0f);
    for (int32_t i = 0; i < d->paramCount(); ++i) {
        INFO(d->paramName(i));
        const float low = i == pDivL || i == pDivR ? -4.0f / 7.0f : 0.0f;
        CHECK(d->paramMin(i) == low);
        CHECK(d->paramMax(i) == 1.0f);
        d->setParam(i, -5.0f);
        CHECK(d->getParam(i) == low);
        d->setParam(i, 5.0f);
        CHECK(d->getParam(i) == 1.0f);
    }
}
