// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.
//
// Nota Basalt parameters — names, defaults and texts. See BasaltParams.h.
#include "BasaltParams.h"
#include "BasaltMotion.h"
#include <algorithm>
#include <array>
#include <cmath>
#include <cstddef>
#include <cstdint>
#include <cstdio>
#include <string>

namespace nota::basalt {
namespace {
using Words = const char*;

struct Field {
    Words id;
    Words name;
    float initial;
    int32_t steps;
};

constexpr std::array<Field, kOscFields> kOscSpecs{
    {{"table", "Table", 0.0f, kTables}, {"mode", "Mode", 0.0f, kModes}, {"semi", "Pitch", 0.5f, kSemis},
        {"pos", "Position", 0.0f, 0}, {"shape", "Shape", 0.0f, 0}, {"level", "Level", 0.0f, 0}}};
constexpr std::array<Field, kFilterFields> kFilterSpecs{{{"type", "Type", 0.0f, kFilterTypes},
    {"cut", "Cutoff", 0.6f, 0}, {"reso", "Resonance", 0.15f, 0}, {"drive", "Drive", 0.0f, 0}}};
constexpr std::array<Field, kEnvFields> kEnvSpecs{{{"a", "Attack", 0.01f, 0}, {"d", "Decay", 0.35f, 0},
    {"s", "Sustain", 0.0f, 0}, {"r", "Release", 0.15f, 0}, {"loop", "Loop", 0.0f, 2}}};
constexpr std::array<Field, 4> kMoverSpecs{{{"kind", "Kind", 0.0f, kKinds}, {"rate", "Rate", 0.5f, kRates},
    {"blend", "Sine to Saw", 0.0f, 0}, {"glide", "Glide", 0.15f, 0}}};
constexpr std::array<Field, kRouteFields> kRouteSpecs{
    {{"src", "Source", 0.0f, kSourceSteps}, {"dst", "Target", 0.0f, kTargetSteps}, {"amt", "Amount", 0.5f, 0}}};
constexpr std::array<Field, kSlotFields> kInsertSpecs{
    {{"type", "Type", 0.0f, kInsertTypes}, {"amt", "Amount", 0.0f, 0}, {"tone", "Tone", 0.5f, 0}}};
constexpr std::array<Field, kSlotFields> kSpaceSpecs{
    {{"type", "Type", 0.0f, kSpaceTypes}, {"amt", "Amount", 0.0f, 0}, {"size", "Size", 0.4f, 0}}};
// The parameters that stand alone, by index.
struct Single {
    int32_t param;
    Field field;
};
constexpr std::array<Single, 21> kSingles{{{CrossInto, {"xinto", "Cross · Into", 0.0f, kOscs}},
    {CrossBend, {"xbend", "Cross · Bend", 0.0f, 0}}, {CrossRing, {"xring", "Cross · Ring", 0.0f, 0}},
    {CrossMove, {"xmove", "Cross · Move", 0.0f, 0}}, {CrossPitch, {"xpitch", "Cross · Pitch", 0.5f, kCrossPitches}},
    {Noise, {"noise", "Noise · Level", 0.0f, 0}}, {Colour, {"colour", "Noise · Colour", 0.5f, 0}},
    {Feedback, {"feedback", "Feedback", 0.0f, 0}}, {In2, {"in2", "Path · Filter 2 In", 0.0f, 0}},
    {Out, {"out", "Path · Out", 0.0f, 0}}, {Unison, {"unison", "Unison", 0.0f, 0}},
    {Detune, {"detune", "Detune", 0.2f, 0}}, {Glide, {"glide", "Glide", 0.0f, 0}}, {Mono, {"mono", "Mono", 0.0f, 2}},
    {Volume, {"volume", "Volume", 0.7f, 0}}, {EqLow, {"eqlow", "EQ · Low", 0.5f, 0}},
    {EqMid, {"eqmid", "EQ · Mid", 0.5f, 0}}, {EqHigh, {"eqhigh", "EQ · High", 0.5f, 0}},
    {Bend, {"bend", "Pitch Bend", 0.5f, 0}}, {BendRange, {"bendrange", "Bend Range", 1.0f / 23.0f, kBendRanges}},
    {Wheel, {"modwheel", "Mod Wheel", 0.0f, 0}}}};

constexpr std::array<Words, kTables> kTableNames{"Edge", "Throat", "Glass", "Reed", "Grit"};
constexpr std::array<Words, kModes> kModeNames{"Bend", "Sync", "Formant"};
constexpr std::array<Words, kFilterTypes> kFilterNames{"Low 24", "Low 12", "Band", "High", "Notch"};
constexpr std::array<Words, kKinds> kKindNames{"LFO", "Steps", "Phrase"};
constexpr std::array<Words, kRates> kRateNames{"1/16", "1/8", "1/4", "1/2", "1/1"};
constexpr std::array<Words, kShapes> kShapeNames{"Hold", "Fall", "Rise", "Bump", "Pluck", "Gate", "Rest"};
constexpr std::array<Words, kInsertTypes> kInsertNames{"Off", "Drive", "Crush", "Fold"};
constexpr std::array<Words, kSpaceTypes> kSpaceNames{"Off", "Room", "Echo", "Chorus"};
constexpr std::array<Words, kCrossPitches> kCrossNames{"x1/2", "x1", "x2", "x4", "x8"};
constexpr std::array<Words, kMacroNames> kMacroWords{"Macro", "Growl", "Bite", "Open", "Dirt", "Wobble", "Air", "Room",
    "Width", "Bright", "Snap", "Space", "Shine", "Body", "Echo", "Soft", "Step", "Peak", "Edge", "Drive", "Tone",
    "Ring", "Detune", "Vowel", "Breath", "Glow", "Low", "Chorus", "Motion", "Attack", "Decay", "Release", "Noise",
    "Punch", "Warmth", "Metal", "Blend", "Speed", "Depth", "Grain", "Weight"};
constexpr std::array<int32_t, kSteps> kStepDefaults{90, 20, 60, 10, 100, 35, 70, 0, 90, 20, 60, 45, 100, 10, 80, 30};
constexpr std::array<int32_t, kSteps> kShapeDefaults{1, 1, 6, 4, 1, 6, 4, 4, 1, 1, 6, 3, 5, 6, 4, 2};

template <std::size_t N> std::string word(const std::array<Words, N>& words, float value) {
    return words[static_cast<std::size_t>(indexOf(value, static_cast<int32_t>(N)))];
}

// A number with its unit, with a sign when it can go both ways.
std::string number(double v, int32_t decimals, const char* unit, bool sign = false) {
    std::array<char, 64> b{};
    if (sign) std::snprintf(b.data(), b.size(), "%+.*f %s", decimals, v, unit);
    else
        std::snprintf(b.data(), b.size(), "%.*f %s", decimals, v, unit);
    return b.data();
}

// A parameter as one of its family: what it is called there and which one it belongs to.
struct Place {
    Field field{};
    std::string id, name;
};

Place grouped(int32_t at, int32_t fields, const Field* specs, const char* id, const char* name) {
    const int32_t n = at / fields + 1;
    const Field& f = specs[at % fields];
    return {f, id + std::to_string(n) + f.id, name + (" " + std::to_string(n)) + " · " + f.name};
}

Place place(int32_t p) {
    if (p < CrossInto) {
        Place at = grouped(p, kOscFields, kOscSpecs.data(), "o", "Osc");
        if (p == oscParam(0, OLevel)) at.field.initial = 0.8f;
        return at;
    }
    if (p >= Filter && p < In2) {
        Place at = grouped(p - Filter, kFilterFields, kFilterSpecs.data(), "f", "Filter");
        if (p == filterParam(1, FCutoff)) at.field.initial = 1.0f;
        if (p == filterParam(1, FReso)) at.field.initial = 0.0f;
        return at;
    }
    if (p >= Env && p < Mover) {
        Place at = grouped(p - Env, kEnvFields, kEnvSpecs.data(), "e", "Env");
        if (p == envParam(0, EDecay)) at.field.initial = 0.3f;
        if (p == envParam(0, ESustain)) at.field.initial = 0.8f;
        if (p == envParam(0, ERelease)) at.field.initial = 0.12f;
        return at;
    }
    if (p >= Mover && p < Route) {
        const int32_t at = p - Mover, field = at % kMoverFields;
        if (field < MStep) {
            const Field& f = kMoverSpecs[static_cast<std::size_t>(field)];
            const std::string n = std::to_string(at / kMoverFields + 1);
            return {f, "m" + n + f.id, "Move " + n + " · " + f.name};
        }
        const bool shape = field >= MShape;
        const int32_t step = field - (shape ? MShape : MStep);
        const auto k = static_cast<std::size_t>(step);
        const std::string n = std::to_string(at / kMoverFields + 1), s = std::to_string(step + 1);
        const float initial = shape ? static_cast<float>(kShapeDefaults[k]) / static_cast<float>(kShapes - 1)
                                    : static_cast<float>(kStepDefaults[k]) * 0.01f;
        return {{"", "", initial, shape ? kShapes : 0}, "m" + n + (shape ? "p" : "s") + s,
            "Move " + n + (shape ? " · Shape " : " · Step ") + s};
    }
    if (p >= Route && p < Macro) {
        Place at = grouped(p - Route, kRouteFields, kRouteSpecs.data(), "r", "Route");
        // The first route: the mod wheel opens the first filter.
        if (p == routeParam(0, RSource)) at.field.initial = static_cast<float>(SrcWheel) / (kSourceSteps - 1);
        if (p == routeParam(0, RTarget))
            at.field.initial = static_cast<float>(targetOf(filterParam(0, FCutoff))) / (kTargetSteps - 1);
        if (p == routeParam(0, RAmount)) at.field.initial = 0.65f;
        return at;
    }
    if (p >= Macro && p < Unison) {
        const bool name = p >= MacroName;
        const std::string n = std::to_string((p - Macro) % kMacros + 1);
        return {{"", "", 0.0f, name ? kMacroNames : 0}, "k" + n + (name ? "name" : ""),
            "Macro " + n + (name ? " · Name" : "")};
    }
    if (p >= Insert && p < Space) return grouped(p - Insert, kSlotFields, kInsertSpecs.data(), "i", "Insert");
    if (p >= Space && p < EqLow) return grouped(p - Space, kSlotFields, kSpaceSpecs.data(), "s", "Space");
    for (const auto& s : kSingles)
        if (s.param == p) return {s.field, s.field.id, s.field.name};
    return {};
}

struct Table {
    std::array<Place, kParams> places;
    Table() {
        for (int32_t i = 0; i < kParams; ++i) places[static_cast<std::size_t>(i)] = place(i);
    }
};

const Place& at(int32_t p) {
    static const Table table;
    return table.places[static_cast<std::size_t>(p)];
}

std::string percent(float v) {
    return number(static_cast<double>(v) * 100.0, 0, "%");
}

std::string sourceText(int32_t s) {
    if (s >= SrcEnv && s < SrcMover) return "Env " + std::to_string(s - SrcEnv + 1);
    if (s >= SrcMover && s < SrcMacro) return "Move " + std::to_string(s - SrcMover + 1);
    if (s >= SrcMacro && s < SrcVelocity) return "Macro " + std::to_string(s - SrcMacro + 1);
    switch (s) {
    case SrcVelocity: return "Velocity";
    case SrcKey: return "Key";
    case SrcWheel: return "Mod Wheel";
    case SrcPressure: return "Pressure";
    default: return "None";
    }
}
} // namespace

float defaultOf(int32_t p) {
    return at(p).field.initial;
}

int32_t stepsOf(int32_t p) {
    return at(p).field.steps;
}

int32_t indexOf(float v, int32_t steps) {
    return std::clamp(static_cast<int32_t>(std::lround(v * static_cast<float>(steps - 1))), 0, steps - 1);
}

const std::string& idOf(int32_t p) {
    return at(p).id;
}

const std::string& nameOf(int32_t p) {
    return at(p).name;
}

std::string textOf(int32_t p, float v) {
    const auto real = static_cast<double>(v);
    if (p < CrossInto) switch (p % kOscFields) {
        case OTable: return word(kTableNames, v);
        case OMode: return word(kModeNames, v);
        case OSemi: return number(indexOf(v, kSemis) - kSemis / 2, 0, "st", true);
        default: return percent(v);
        }
    if (p >= Filter && p < In2) {
        if ((p - Filter) % kFilterFields == FType) return word(kFilterNames, v);
        if ((p - Filter) % kFilterFields == FCutoff) return number(cutoffHz(real), 0, "Hz");
        return percent(v);
    }
    if (p >= Env && p < Mover) {
        const int32_t f = (p - Env) % kEnvFields;
        if (f == ELoop) return v >= 0.5f ? "On" : "Off";
        return f == ESustain ? percent(v) : number(envSeconds(real), 3, "s");
    }
    if (p >= Mover && p < Route) {
        const int32_t f = (p - Mover) % kMoverFields;
        if (f == MKind) return word(kKindNames, v);
        if (f == MRate) return word(kRateNames, v);
        return f >= MShape ? word(kShapeNames, v) : percent(v);
    }
    if (p >= Route && p < Macro) {
        const int32_t f = (p - Route) % kRouteFields;
        if (f == RSource) return sourceText(indexOf(v, kSourceSteps));
        if (f == RAmount) return number((real - 0.5) * 200.0, 0, "%", true);
        const int32_t t = indexOf(v, kTargetSteps);
        return t > 0 && t < kTargets ? nameOf(kTargetParams[static_cast<std::size_t>(t)]) : "None";
    }
    if (p >= MacroName && p < Unison) return word(kMacroWords, v);
    if (p >= Insert && p < EqLow) {
        const bool space = p >= Space;
        if ((p - Insert) % kSlotFields == SType) return space ? word(kSpaceNames, v) : word(kInsertNames, v);
        return percent(v);
    }
    switch (p) {
    case CrossInto: return "Osc " + std::to_string(indexOf(v, kOscs) + 1);
    case CrossPitch: return word(kCrossNames, v);
    case Unison: return number(unisonOf(real), 0, "voices");
    case Detune: return number(real * 50.0, 0, "ct");
    case Mono: return v >= 0.5f ? "Mono" : "Poly";
    case EqLow:
    case EqMid:
    case EqHigh: return number((real - 0.5) * 30.0, 1, "dB", true);
    case Bend: return number((real - 0.5) * 200.0, 0, "%", true);
    case BendRange: return number(indexOf(v, kBendRanges) + 1, 0, "st");
    default: return percent(v);
    }
}
} // namespace nota::basalt
