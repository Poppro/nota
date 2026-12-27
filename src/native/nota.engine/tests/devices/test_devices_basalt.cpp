// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.
//
// Nota Basalt (specs/154): in tune and free of aliasing, every route reaches its knob, movers on the
// song's beats, the filters, cross, unison, Mono and Glide, the spaces, and silence when it is over.

#include "nota/devices/DeviceIds.h"
#include "nota/devices/Register.h"
#include "nota/dsp/DeviceRegistry.h"
#include "nota/dsp/Instrument.h"
#include "nota/dsp/rt/ExpressionTypes.h"
#include "nota/dsp/rt/MidiControllerTypes.h"
#include "nota/math/Constants.h"

#include <algorithm>
#include <cmath>
#include <cstddef>
#include <cstdint>
#include <initializer_list>
#include <memory>
#include <random>
#include <set>
#include <sstream>
#include <string>
#include <utility>
#include <vector>

#include <catch2/catch_test_macros.hpp>

namespace {
using nota::dsp::DeviceRegistry;
using nota::dsp::Instrument;

constexpr double kSr = 48000.0;
constexpr double kSpb = 24000.0; // 120 BPM
constexpr int32_t kBlock = 256;
constexpr double kPi = nota::math::pi<double>;

using Edits = std::initializer_list<std::pair<const char*, float>>;

void edit(Instrument& d, Edits edits) {
    for (const auto& [id, value] : edits) {
        const int32_t at = d.pluginParamIndexOfId(id);
        INFO(id);
        REQUIRE(at >= 0);
        d.pluginParamSet(at, value);
    }
}

// One plain oscillator, everything open, then the edits.
std::shared_ptr<Instrument> make(Edits edits = {}, double sr = kSr) {
    nota::devices::registerBuiltinDevices();
    auto d = DeviceRegistry::createInstrument(static_cast<int32_t>(nota::devices::InstrumentKind::Basalt));
    REQUIRE(d != nullptr);
    edit(*d, {{"f1cut", 1.0f}, {"f1reso", 0.0f}, {"e1a", 0.0f}, {"e1s", 1.0f}, {"e1r", 0.0f}, {"r1amt", 0.5f}});
    edit(*d, edits);
    d->setSampleRate(sr);
    return d;
}

std::vector<float> run(Instrument& d, double seconds, double fromSeconds = 0.0, bool playing = false,
    int32_t block = kBlock, double sr = kSr) {
    const auto frames = static_cast<int32_t>(std::lround(seconds * sr));
    std::vector<float> out(static_cast<std::size_t>(frames) * 2u, 0.0f);
    const double spb = kSpb * sr / kSr;
    for (int32_t at = 0; at < frames; at += block) {
        d.setTransport((fromSeconds * sr + at) / spb, spb, playing);
        d.render(out.data() + static_cast<std::size_t>(at) * 2u, std::min(block, frames - at));
    }
    return out;
}

std::vector<float> note(Instrument& d, int32_t pitch, double seconds, float velocity = 1.0f) {
    d.noteOn(pitch, velocity);
    return run(d, seconds);
}

std::size_t frame(double seconds) {
    return static_cast<std::size_t>(std::lround(seconds * kSr));
}

double rms(const std::vector<float>& v, double from, double to, std::size_t channel = 0) {
    double e = 0.0;
    for (std::size_t i = frame(from); i < frame(to); ++i) {
        const auto x = static_cast<double>(v[i * 2 + channel]);
        e += x * x;
    }
    return std::sqrt(e / static_cast<double>(frame(to) - frame(from)));
}

// How loud one frequency is, through a Hann window.
double at(const std::vector<float>& v, double hz, double from, double to, double sr = kSr) {
    const auto a = static_cast<std::size_t>(from * sr), n = static_cast<std::size_t>((to - from) * sr);
    double re = 0.0, im = 0.0, sum = 0.0;
    for (std::size_t i = 0; i < n; ++i) {
        const double w = 0.5 - 0.5 * std::cos(2.0 * kPi * static_cast<double>(i) / static_cast<double>(n));
        const double t = 2.0 * kPi * hz * static_cast<double>(i) / sr;
        const double x = w * static_cast<double>(v[(a + i) * 2]);
        re += x * std::cos(t);
        im += x * std::sin(t);
        sum += w;
    }
    return 2.0 * std::hypot(re, im) / sum;
}

// The frequency near `around` that is strongest, to a hundredth of a semitone.
double tuned(const std::vector<float>& v, double around, double from, double to) {
    double best = around, most = 0.0;
    for (double cents = -60.0; cents <= 60.0; cents += 1.0) {
        const double hz = around * std::exp2(cents / 1200.0), p = at(v, hz, from, to);
        if (p > most) {
            most = p;
            best = hz;
        }
    }
    return best;
}

double cents(double a, double b) {
    return 1200.0 * std::log2(a / b);
}

double hz(double pitch) {
    return 440.0 * std::exp2((pitch - 69.0) / 12.0);
}

// The largest second difference: a click stands out of a smooth tone here.
double roughest(const std::vector<float>& v, double from, double to) {
    double most = 0.0;
    for (std::size_t i = frame(from) + 2; i < frame(to); ++i)
        most = std::max(most, std::fabs(static_cast<double>(v[i * 2]) - 2.0 * static_cast<double>(v[i * 2 - 2]) +
                                        static_cast<double>(v[i * 2 - 4])));
    return most;
}

double farthest(const std::vector<float>& a, const std::vector<float>& b) {
    REQUIRE(a.size() == b.size());
    double most = 0.0;
    for (std::size_t i = 0; i < a.size(); ++i)
        most = std::max(most, std::fabs(static_cast<double>(a[i]) - static_cast<double>(b[i])));
    return most;
}

float step(int32_t index, int32_t steps) {
    return static_cast<float>(index) / static_cast<float>(steps - 1);
}
float source(int32_t s) {
    return step(s, 32);
}

// The index a target has, by its text, the way the card finds it.
float target(const Instrument& d, const std::string& name) {
    const int32_t p = d.pluginParamIndexOfId("r1dst");
    for (int32_t t = 1; t < d.pluginParamSteps(p); ++t)
        if (d.pluginParamStepText(p, t) == name) return step(t, 64);
    FAIL("no target " << name);
    return 0.0f;
}

void route(Instrument& d, int32_t slot, int32_t from, const std::string& to, float amount) {
    const std::string r = "r" + std::to_string(slot);
    edit(d, {{(r + "src").c_str(), source(from)}, {(r + "dst").c_str(), target(d, to)},
                {(r + "amt").c_str(), 0.5f + amount * 0.5f}});
}
} // namespace

TEST_CASE("Basalt: parameters keep their ids, texts and state") {
    auto d = make();
    std::set<std::string> ids, names;
    const int32_t n = d->pluginParamCount();
    CHECK(n == 335);
    for (int32_t i = 0; i < n; ++i) {
        INFO(i << " " << d->pluginParamId(i));
        CHECK(!d->pluginParamId(i).empty());
        CHECK(!d->pluginParamText(i).empty());
        ids.insert(d->pluginParamId(i));
        names.insert(d->pluginParamName(i));
        CHECK(d->pluginParamIndexOfId(d->pluginParamId(i)) == i);
        const int32_t steps = d->pluginParamSteps(i);
        const float v = d->pluginParamDefault(i);
        CHECK((v >= 0.0f && v <= 1.0f));
        if (steps > 1) {
            const float whole = v * static_cast<float>(steps - 1);
            CHECK(std::fabs(whole - std::round(whole)) < 1e-4f);
        }
    }
    CHECK(static_cast<int32_t>(ids.size()) == n);
    CHECK(static_cast<int32_t>(names.size()) == n);

    for (int32_t i = 0; i < n; ++i) d->pluginParamSet(i, static_cast<float>(i % 11) * 0.1f);
    const auto state = d->getState();
    auto other = make();
    other->setState(state.data(), static_cast<int32_t>(state.size()));
    CHECK(other->getState() == state);
    CHECK(d->clone()->getState() == state);
    // A shorter state, as an older version would have saved, leaves the rest alone.
    auto shorter = make();
    const float last = shorter->pluginParamGet(n - 1);
    shorter->setState(state.data(), 40);
    CHECK(shorter->pluginParamGet(9) == d->pluginParamGet(9));
    CHECK(shorter->pluginParamGet(n - 1) == last);
}

TEST_CASE("Basalt: every table plays in tune") {
    for (int32_t t = 0; t < 5; ++t)
        for (const int32_t pitch : {33, 57, 81}) {
            INFO("table " << t << " pitch " << pitch);
            auto d = make({{"o1table", step(t, 5)}});
            const auto v = note(*d, pitch, 1.2);
            CHECK(rms(v, 0.2, 1.0) > 0.02);
            CHECK(std::fabs(cents(tuned(v, hz(pitch), 0.2, 1.2), hz(pitch))) <= 1.0);
        }
    auto up = make({{"o1semi", step(24 + 7, 49)}});
    CHECK(std::fabs(cents(tuned(note(*up, 57, 1.2), hz(64), 0.2, 1.2), hz(64))) <= 1.0);
}

TEST_CASE("Basalt: high notes stay free of aliasing") {
    // Between two harmonics there is nothing, unless something folded back.
    for (int32_t t = 0; t < 5; ++t)
        for (const int32_t pitch : {76, 88, 100}) {
            auto d = make({{"o1table", step(t, 5)}, {"o1pos", 0.3f}});
            const auto v = note(*d, pitch, 0.6);
            double loudest = 0.0, between = 0.0;
            for (int32_t k = 1; hz(pitch) * k < 15000.0; ++k)
                loudest = std::max(loudest, at(v, hz(pitch) * k, 0.1, 0.6));
            for (double f = 300.0; f < 15000.0; f += 97.0) {
                const double off = f / hz(pitch) - std::round(f / hz(pitch));
                if (std::fabs(off) * hz(pitch) > 60.0) between = std::max(between, at(v, f, 0.1, 0.6));
            }
            INFO("table " << t << " pitch " << pitch << ": " << 20.0 * std::log10(between / loudest) << " dB");
            CHECK(between < loudest * 0.0032); // −50 dB
        }
}

TEST_CASE("Basalt: the block size never shows") {
    const auto play = [](int32_t block) {
        auto d = make(
            {{"o2level", 0.7f}, {"o2mode", 0.5f}, {"o2shape", 0.4f}, {"unison", 0.5f}, {"noise", 0.3f}, {"f1cut", 0.5f},
                {"s1type", step(1, 4)}, {"s1amt", 0.5f}, {"s2type", step(2, 4)}, {"s2amt", 0.5f}, {"glide", 0.3f}});
        route(*d, 1, 5, "Filter 1 · Cutoff", 0.4f);
        route(*d, 2, 2, "Osc 2 · Shape", 0.5f);
        std::vector<float> all;
        for (const int32_t pitch : {48, 55}) {
            d->noteOn(pitch, 0.8f);
            const auto part = run(*d, 0.256, pitch == 48 ? 0.0 : 0.256, true, block);
            all.insert(all.end(), part.begin(), part.end());
        }
        return all;
    };
    const auto a = play(64);
    CHECK(farthest(a, play(127)) < 1e-6);
    CHECK(farthest(a, play(4096)) < 1e-6);
    CHECK(farthest(a, play(64)) == 0.0); // and an export repeats
}

TEST_CASE("Basalt: velocity, release and sleep") {
    auto d = make({{"e1r", 0.2f}});
    const double loud = rms(note(*d, 57, 0.5, 1.0f), 0.2, 0.5);
    d->noteOff(57);
    const auto tail = run(*d, 2.0);
    CHECK(rms(tail, 1.5, 2.0) < 1e-5);
    CHECK(d->activeVoiceCount() == 0);
    CHECK(d->isIdle());
    const double soft = rms(note(*d, 57, 0.5, 0.2f), 0.2, 0.5);
    CHECK(soft < loud * 0.7);
    CHECK(soft > loud * 0.3);

    // Env 1 falls to its sustain; looped, it comes back.
    const auto late = [](float loop) {
        auto e = make({{"e1s", 0.0f}, {"e1d", 0.3f}, {"e1loop", loop}});
        return rms(note(*e, 57, 3.0), 2.0, 3.0);
    };
    CHECK(late(0.0f) < 1e-3);
    CHECK(late(1.0f) > 0.02);
}

TEST_CASE("Basalt: each filter type passes its own part") {
    // Noise shows the whole curve. Low 24, Low 12, Band, High, Notch around 1 kHz.
    const auto band = [](int32_t type, int32_t filter) {
        const bool second = filter == 2;
        auto d = make({{"o1level", 0.0f}, {"noise", 0.6f}, {"colour", 1.0f}, {"in2", second ? 1.0f : 0.0f},
            {"out", second ? 1.0f : 0.0f}, {second ? "f2type" : "f1type", step(type, 5)},
            {second ? "f2cut" : "f1cut", static_cast<float>(std::log2(1000.0 / 30.0) / 9.3)}, {"volume", 0.4f}});
        const auto v = note(*d, 60, 2.0);
        const auto around = [&v](double centre) {
            double e = 0.0;
            for (int32_t i = -12; i <= 12; ++i) {
                const double p = at(v, centre * (1.0 + i * 0.012), 0.2, 2.0);
                e += p * p;
            }
            return 10.0 * std::log10(e);
        };
        return std::vector<double>{around(120.0), around(1000.0), around(8000.0)};
    };
    for (const int32_t filter : {1, 2}) {
        INFO("filter " << filter);
        const auto low24 = band(0, filter), low12 = band(1, filter), mid = band(2, filter), high = band(3, filter),
                   notch = band(4, filter);
        CHECK(low12[0] - low12[2] > 25.0);
        CHECK(low24[0] - low24[2] > low12[0] - low12[2] + 20.0);
        CHECK((mid[1] - mid[0] > 8.0 && mid[1] - mid[2] > 8.0));
        CHECK(high[2] - high[0] > 25.0);
        CHECK((notch[0] - notch[1] > 5.0 && notch[2] - notch[1] > 5.0));
    }
}

TEST_CASE("Basalt: a route moves its knob by its amount") {
    // The same sound by hand and by route: macro 1 at full, +40 % on the cutoff.
    const auto by = [](float knob, float amount) {
        auto d = make({{"f1cut", knob}, {"k1", 1.0f}});
        if (amount != 0.0f) route(*d, 1, 9, "Filter 1 · Cutoff", amount);
        return note(*d, 45, 0.4);
    };
    CHECK(farthest(by(0.3f, 0.4f), by(0.7f, 0.0f)) < 1e-4);
    CHECK(farthest(by(0.7f, -0.4f), by(0.3f, 0.0f)) < 1e-4);
    CHECK(farthest(by(0.3f, 0.4f), by(0.3f, 0.0f)) > 0.01);

    // Every source reaches the sound.
    for (int32_t s = 1; s <= 20; ++s) {
        INFO("source " << s);
        auto plain = make({{"f1cut", 0.3f}}), moved = make({{"f1cut", 0.3f}});
        route(*moved, 3, s, "Filter 1 · Cutoff", 0.5f);
        for (auto* d : {plain.get(), moved.get()}) {
            edit(*d, {{"modwheel", 1.0f}});
            for (int32_t m = 1; m <= 8; ++m) edit(*d, {{("k" + std::to_string(m)).c_str(), 1.0f}});
            d->noteOn(72, 0.8f);
            d->noteExpression(72, nota::dsp::ExprPressure, 1.0f);
        }
        CHECK(farthest(run(*plain, 0.5), run(*moved, 0.5)) > 0.003);
    }
}

TEST_CASE("Basalt: every target answers") {
    auto names = make();
    const int32_t p = names->pluginParamIndexOfId("r1dst");
    int32_t checked = 0;
    for (int32_t t = 1; t < names->pluginParamSteps(p); ++t) {
        const std::string name = names->pluginParamStepText(p, t);
        if (name == "None") continue;
        INFO(name);
        ++checked;
        const auto play = [&name](float amount) {
            auto d = make({{"o1pos", 0.3f}, {"o1shape", 0.3f}, {"o2level", 0.4f}, {"o3level", 0.4f}, {"xbend", 0.2f},
                {"xring", 0.2f}, {"xmove", 0.2f}, {"noise", 0.3f}, {"feedback", 0.2f}, {"f1cut", 0.5f},
                {"f1reso", 0.3f}, {"f1drive", 0.3f}, {"f2cut", 0.5f}, {"f2reso", 0.3f}, {"f2drive", 0.3f},
                {"in2", 0.4f}, {"out", 0.5f}, {"unison", step(3, 8)}, {"i1type", step(1, 4)}, {"i1amt", 0.4f},
                {"i2type", step(3, 4)}, {"i2amt", 0.4f}, {"s1type", step(1, 4)}, {"s1amt", 0.4f},
                {"s2type", step(3, 4)}, {"s2amt", 0.4f}, {"k1", 1.0f}});
            route(*d, 1, 9, name, amount);
            return note(*d, 50, 0.4);
        };
        CHECK(farthest(play(0.0f), play(0.4f)) > 0.002);
    }
    CHECK(checked == 40);
}

TEST_CASE("Basalt: movers follow the song") {
    // Steps at 1/8 on the level: loud, silent, loud, silent, wherever the song starts.
    const auto play = [](double from) {
        auto d = make({{"o1level", 0.0f}, {"m1kind", step(1, 3)}, {"m1rate", step(1, 5)}, {"m1glide", 0.0f}});
        for (int32_t s = 1; s <= 16; ++s) edit(*d, {{("m1s" + std::to_string(s)).c_str(), s % 2 != 0 ? 1.0f : 0.0f}});
        route(*d, 1, 5, "Osc 1 · Level", 0.8f);
        d->setTransport(from * kSr / kSpb, kSpb, true);
        d->noteOn(57, 1.0f);
        return run(*d, 2.0, from, true);
    };
    const auto v = play(0.0);
    for (int32_t s = 0; s < 8; ++s) {
        INFO("step " << s);
        const double level = rms(v, s * 0.25 + 0.05, s * 0.25 + 0.24);
        if (s % 2 == 0) CHECK(level > 0.02);
        else
            CHECK(level < 1e-3);
    }
    // From the second step on, the pattern starts with silence.
    CHECK(rms(play(0.25), 0.05, 0.24) < 1e-3);

    // A phrase shape is half as long; Fall is loud at its start, Rise at its end.
    auto d = make({{"o1level", 0.0f}, {"m2kind", 1.0f}, {"m2rate", step(3, 5)}});
    for (int32_t s = 1; s <= 16; ++s) edit(*d, {{("m2p" + std::to_string(s)).c_str(), step(s % 2 != 0 ? 1 : 2, 7)}});
    route(*d, 1, 6, "Osc 1 · Level", 0.8f);
    d->noteOn(57, 1.0f);
    const auto phrase = run(*d, 1.0, 0.0, true);
    CHECK(rms(phrase, 0.03, 0.15) > 2.0 * rms(phrase, 0.35, 0.47));
    CHECK(rms(phrase, 0.85, 0.97) > 2.0 * rms(phrase, 0.53, 0.65));
}

TEST_CASE("Basalt: the cross oscillator bends, rings and moves") {
    // Ring at x1/2 with the oscillator an octave down in pitch: only sums and differences remain.
    auto ring = make({{"o1table", 0.0f}, {"o1pos", 1.0f}, {"f1cut", 1.0f}, {"xring", 1.0f}, {"xpitch", 0.0f}});
    const auto v = note(*ring, 69, 1.0);
    CHECK(at(v, 220.0, 0.2, 1.0) > 20.0 * at(v, 440.0, 0.2, 1.0));
    CHECK(at(v, 660.0, 0.2, 1.0) > 20.0 * at(v, 440.0, 0.2, 1.0));
    // Bend at x1/2 adds partials half way between.
    auto plain = make({{"xpitch", 0.0f}}), bent = make({{"xpitch", 0.0f}, {"xbend", 0.5f}});
    CHECK(at(note(*plain, 69, 1.0), 660.0, 0.2, 1.0) < 1e-4);
    const auto wave = note(*bent, 69, 1.0);
    CHECK(std::max({at(wave, 220.0, 0.2, 1.0), at(wave, 660.0, 0.2, 1.0), at(wave, 1100.0, 0.2, 1.0)}) >
          0.2 * at(wave, 440.0, 0.2, 1.0));
    // It goes to the oscillator it is pointed at: into a silent one, nothing changes.
    auto away = make({{"xpitch", 0.0f}, {"xbend", 0.5f}, {"xinto", 0.5f}}), same = make({{"xpitch", 0.0f}});
    CHECK(farthest(note(*away, 69, 0.4), note(*same, 69, 0.4)) < 1e-6);
}

TEST_CASE("Basalt: unison spreads, the bass stays in the middle") {
    const auto width = [](Edits edits) {
        auto d = make(edits);
        const auto v = note(*d, 57, 1.0);
        double side = 0.0, mid = 0.0;
        for (std::size_t i = frame(0.2); i < frame(1.0); ++i) {
            const auto l = static_cast<double>(v[i * 2]), r = static_cast<double>(v[i * 2 + 1]);
            side += (l - r) * (l - r);
            mid += (l + r) * (l + r);
        }
        return std::sqrt(side / mid);
    };
    CHECK(width({}) < 1e-6);
    CHECK(width({{"unison", 1.0f}, {"detune", 0.5f}}) > 0.2);
    CHECK(width({{"unison", 1.0f}, {"detune", 0.5f}, {"o1semi", step(12, 49)}}) < 1e-6);

    // Changing the number of voices under a held note doesn't click.
    auto d = make({{"o1table", 0.0f}, {"f1cut", 0.4f}, {"detune", 0.3f}});
    d->noteOn(45, 1.0f);
    const double before = roughest(run(*d, 0.5), 0.2, 0.5);
    edit(*d, {{"unison", 1.0f}});
    CHECK(roughest(run(*d, 0.3), 0.0, 0.3) < before * 4.0);
}

TEST_CASE("Basalt: Mono slides between overlapping notes") {
    auto d = make({{"mono", 1.0f}, {"e1s", 0.3f}, {"e1d", 0.2f}});
    d->noteOn(57, 1.0f);
    run(*d, 0.5);
    d->noteOn(64, 1.0f);
    const auto up = run(*d, 1.0);
    CHECK(d->activeVoiceCount() == 1);
    CHECK(std::fabs(cents(tuned(up, hz(64), 0.2, 1.0), hz(64))) <= 1.0);
    CHECK(rms(up, 0.0, 0.1) < rms(up, 0.5, 0.9) * 1.3); // the envelope went on, no new attack
    d->noteOff(64);
    const auto back = run(*d, 1.0);
    CHECK(std::fabs(cents(tuned(back, hz(57), 0.2, 1.0), hz(57))) <= 1.0);
    d->noteOff(57);
    run(*d, 0.5);
    CHECK(d->activeVoiceCount() == 0);

    // Glide takes its time, and starts from the last note.
    auto slow = make({{"glide", 1.0f}});
    slow->noteOn(45, 1.0f);
    run(*slow, 0.2);
    slow->noteOff(45);
    run(*slow, 0.2);
    slow->noteOn(57, 1.0f);
    const auto glided = run(*slow, 2.0);
    CHECK(at(glided, hz(57), 0.0, 0.06) < 0.5 * at(glided, hz(57), 1.0, 1.5));
    CHECK(std::fabs(cents(tuned(glided, hz(57), 1.2, 2.0), hz(57))) <= 1.0);
}

TEST_CASE("Basalt: sixteen notes, and taking one doesn't click") {
    auto d = make({{"volume", 0.3f}, {"f1cut", 0.35f}});
    for (int32_t i = 0; i < 16; ++i) d->noteOn(36 + i * 2, 0.6f);
    const double before = roughest(run(*d, 0.5), 0.2, 0.5);
    CHECK(d->activeVoiceCount() == 16);
    d->noteOn(70, 0.6f);
    CHECK(roughest(run(*d, 0.3), 0.0, 0.3) < before * 4.0);
    CHECK(d->activeVoiceCount() == 16);
    d->allNotesOff();
    run(*d, 1.0);
    CHECK(d->activeVoiceCount() == 0);

    // The same key again before the first lets go: one of them stays.
    d->noteOn(60, 1.0f);
    run(*d, 0.1);
    d->noteOn(60, 1.0f);
    d->noteOff(60);
    run(*d, 0.3);
    CHECK(d->activeVoiceCount() == 1);
}

TEST_CASE("Basalt: bend, wheel and pressure") {
    auto d = make({{"bend", 1.0f}}); // two semitones by default
    CHECK(std::fabs(cents(tuned(note(*d, 57, 1.0), hz(59), 0.2, 1.0), hz(59))) <= 1.0);
    auto note12 = make({{"bendrange", step(11, 24)}});
    note12->noteOn(57, 1.0f);
    note12->noteExpression(-1, nota::dsp::ExprBend, 1.0f);
    CHECK(std::fabs(cents(tuned(run(*note12, 1.0), hz(69), 0.2, 1.0), hz(69))) <= 1.0);
    d->controller(nota::dsp::kCtlModWheel, 0.75f);
    CHECK(std::fabs(d->pluginParamGet(d->pluginParamIndexOfId("modwheel")) - 0.75f) < 1e-6f);
    CHECK(d->supportsMpe());
}

TEST_CASE("Basalt: the spaces ring on, the echo keeps time") {
    // A short click of a note, then Echo: three sixteenths later on the left, the same again on the right.
    auto d = make({{"e1s", 0.0f}, {"e1d", 0.1f}, {"s1type", step(2, 4)}, {"s1amt", 1.0f}, {"s1size", 0.5f}});
    d->noteOn(69, 1.0f);
    const auto v = run(*d, 1.5);
    CHECK(rms(v, 0.25, 0.36, 0) < 0.1 * rms(v, 0.38, 0.45, 0));
    CHECK(rms(v, 0.38, 0.45, 0) > 0.003);
    CHECK(rms(v, 0.76, 0.83, 1) > 0.0015);
    CHECK(rms(v, 0.38, 0.45, 1) < 0.1 * rms(v, 0.76, 0.83, 1));

    for (const int32_t type : {1, 2, 3}) {
        INFO("space " << type);
        auto wet = make({{"e1s", 0.0f}, {"e1d", 0.15f}, {"s2type", step(type, 4)}, {"s2amt", 0.8f}});
        auto dry = make({{"e1s", 0.0f}, {"e1d", 0.15f}});
        CHECK(farthest(note(*wet, 60, 0.8), note(*dry, 60, 0.8)) > 0.005);
        wet->noteOff(60);
        run(*wet, 14.0);
        CHECK(wet->isIdle());
        // Switched off under a held note: no click.
        auto held = make({{"f1cut", 0.4f}, {"s1type", step(type, 4)}, {"s1amt", 0.8f}});
        const double before = roughest(note(*held, 45, 0.6), 0.3, 0.6);
        edit(*held, {{"s1type", 0.0f}});
        CHECK(roughest(run(*held, 0.5), 0.0, 0.5) < before * 3.0);
    }
}

TEST_CASE("Basalt: the EQ lifts its own band") {
    const auto level = [](const char* id, float v, double f) {
        auto d = make({{"o1pos", 0.0f}, {"volume", 0.3f}});
        if (id != nullptr) edit(*d, {{id, v}});
        return 20.0 * std::log10(at(note(*d, 33, 1.0), f, 0.2, 1.0));
    };
    CHECK(level("eqlow", 0.9f, 55.0) - level(nullptr, 0.0f, 55.0) > 9.0);
    CHECK(std::fabs(level("eqlow", 0.9f, 8800.0) - level(nullptr, 0.0f, 8800.0)) < 1.5);
    CHECK(level("eqmid", 0.9f, 880.0) - level(nullptr, 0.0f, 880.0) > 7.0);
    CHECK(level("eqhigh", 0.1f, 8800.0) - level(nullptr, 0.0f, 8800.0) < -8.0);
}

TEST_CASE("Basalt: any patch stays bounded at any rate") {
    std::mt19937 random(154);
    std::uniform_real_distribution<float> any(0.0f, 1.0f);
    for (const double sr : {44100.0, 48000.0, 96000.0})
        for (int32_t round = 0; round < 30; ++round) {
            INFO("rate " << sr << " round " << round);
            auto d = make({}, sr);
            for (int32_t i = 0; i < d->pluginParamCount(); ++i)
                if (d->pluginParamId(i) != "volume") d->pluginParamSet(i, any(random));
            d->noteOn(24 + round * 3, 1.0f);
            d->noteOn(36 + round * 2, 0.5f);
            const auto v = run(*d, 0.3, 0.1, true, kBlock, sr);
            bool fine = true;
            for (const float x : v) fine = fine && std::isfinite(x) && std::fabs(x) <= 0.81f;
            CHECK(fine);
        }
}
