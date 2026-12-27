// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.
//
// Nota Basalt parameters (specs/154). Values are normalized 0…1. The order is the saved layout:
// append only. Sources and targets of a route keep room for more (kSourceSteps, kTargetSteps), so a
// new one never moves the old ones.
#pragma once
#include <array>
#include <cstdint>
#include <string>

namespace nota::basalt {
inline constexpr int32_t kOscs = 3, kFilters = 2, kEnvs = 4, kMovers = 4, kSteps = 16, kRoutes = 32, kMacros = 8,
                         kInserts = 2, kSpaces = 2;
inline constexpr int32_t kTables = 5, kModes = 3, kFilterTypes = 5, kKinds = 3, kRates = 5, kShapes = 7,
                         kInsertTypes = 4, kSpaceTypes = 4, kCrossPitches = 5, kSemis = 49, kMacroNames = 41,
                         kBendRanges = 24;
inline constexpr int32_t kSourceSteps = 32, kTargetSteps = 64;

enum OscField : int32_t { OTable, OMode, OSemi, OPosition, OShape, OLevel, kOscFields };
enum FilterField : int32_t { FType, FCutoff, FReso, FDrive, kFilterFields };
enum EnvField : int32_t { EAttack, EDecay, ESustain, ERelease, ELoop, kEnvFields };
enum MoverField : int32_t {
    MKind,
    MRate,
    MBlend,
    MGlide,
    MStep,
    MShape = MStep + kSteps,
    kMoverFields = MShape + kSteps
};
enum RouteField : int32_t { RSource, RTarget, RAmount, kRouteFields };
enum SlotField : int32_t { SType, SAmount, STone, kSlotFields }; // an insert, or a space (Tone = Size)

enum Param : int32_t {
    Osc = 0,
    CrossInto = Osc + kOscs * kOscFields,
    CrossBend,
    CrossRing,
    CrossMove,
    CrossPitch,
    Noise,
    Colour,
    Feedback,
    Filter,
    In2 = Filter + kFilters * kFilterFields, // Filter 2 hears Filter 1 (0) … the oscillators (1)
    Out,                                     // the voice hears Filter 1 (0) … Filter 2 (1)
    Env,
    Mover = Env + kEnvs * kEnvFields,
    Route = Mover + kMovers * kMoverFields,
    Macro = Route + kRoutes * kRouteFields,
    MacroName = Macro + kMacros,
    Unison = MacroName + kMacros,
    Detune,
    Glide,
    Mono,
    Volume,
    Insert,
    Space = Insert + kInserts * kSlotFields,
    EqLow = Space + kSpaces * kSlotFields,
    EqMid,
    EqHigh,
    Bend,
    BendRange,
    Wheel,
    kParams
};

constexpr int32_t oscParam(int32_t osc, int32_t field) {
    return Osc + osc * kOscFields + field;
}
constexpr int32_t filterParam(int32_t filter, int32_t field) {
    return Filter + filter * kFilterFields + field;
}
constexpr int32_t envParam(int32_t env, int32_t field) {
    return Env + env * kEnvFields + field;
}
constexpr int32_t moverParam(int32_t mover, int32_t field) {
    return Mover + mover * kMoverFields + field;
}
constexpr int32_t routeParam(int32_t route, int32_t field) {
    return Route + route * kRouteFields + field;
}
constexpr int32_t insertParam(int32_t slot, int32_t field) {
    return Insert + slot * kSlotFields + field;
}
constexpr int32_t spaceParam(int32_t slot, int32_t field) {
    return Space + slot * kSlotFields + field;
}

// Where a route comes from.
enum Source : int32_t {
    SrcNone = 0,
    SrcEnv = 1,
    SrcMover = SrcEnv + kEnvs,
    SrcMacro = SrcMover + kMovers,
    SrcVelocity = SrcMacro + kMacros,
    SrcKey, // 0 at C3; +100 % on a cutoff follows the keys exactly
    SrcWheel,
    SrcPressure,
    kSources
};

// Where a route goes: the parameter behind each target, 0 = none.
inline constexpr std::array<int32_t, 41> kTargetParams{-1, oscParam(0, OPosition), oscParam(0, OShape),
    oscParam(0, OLevel), oscParam(0, OSemi), oscParam(1, OPosition), oscParam(1, OShape), oscParam(1, OLevel),
    oscParam(1, OSemi), oscParam(2, OPosition), oscParam(2, OShape), oscParam(2, OLevel), oscParam(2, OSemi), CrossBend,
    CrossRing, CrossMove, CrossPitch, Noise, Colour, Feedback, filterParam(0, FCutoff), filterParam(0, FReso),
    filterParam(0, FDrive), filterParam(1, FCutoff), filterParam(1, FReso), filterParam(1, FDrive), In2, Out, Detune,
    insertParam(0, SAmount), insertParam(0, STone), insertParam(1, SAmount), insertParam(1, STone),
    spaceParam(0, SAmount), spaceParam(0, STone), spaceParam(1, SAmount), spaceParam(1, STone), EqLow, EqMid, EqHigh,
    Unison};
inline constexpr int32_t kTargets = static_cast<int32_t>(kTargetParams.size());

// The index of a parameter among the targets, 0 when it isn't one.
constexpr int32_t targetOf(int32_t param) {
    for (int32_t t = 1; t < kTargets; ++t)
        if (kTargetParams[static_cast<std::size_t>(t)] == param) return t;
    return 0;
}

float defaultOf(int32_t param);
// How many values a stepped parameter has, 0 = continuous.
int32_t stepsOf(int32_t param);
// A stepped parameter's value as its index.
int32_t indexOf(float normalized, int32_t steps);
const std::string& idOf(int32_t param);
const std::string& nameOf(int32_t param);
std::string textOf(int32_t param, float value);
} // namespace nota::basalt
