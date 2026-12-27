// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.

// Nota Pump (specs/152): a beat ducker. A curve pulls the volume down once per Length, in time
// with the song (Trigger Beat) or from every hit in the key (Trigger Audio: this track or a
// sidechain). Lows only ducks what is under Split and leaves the rest alone. No latency.
//
// Beat: while the transport plays the phase is read from the song position, restarted on every
// bar, so a seek, a loop or an export always lands on the same place in the curve. Stopped, the
// clock free-runs at the song's tempo so a live input still pumps.
#pragma once
#include "PumpCurves.h"
#include "PumpDetector.h"
#include "PumpParams.h"
#include <nota/dsp/Device.h>
#include <nota/dsp/primitives/SvfFilter.h>
#include <nota/dsp/rt/Parameter.h>
#include <array>
#include <atomic>
#include <cstdint>
#include <memory>
#include <string>

namespace nota::devices {
class Pump final : public dsp::Device {
  public:
    Pump();
    const char* displayName() const override { return "Nota Pump"; }
    int32_t builtinKind() const override { return 32; }
    int32_t paramCount() const override { return pump::Count; }
    const char* paramName(int32_t index) const override;
    float paramMin(int32_t index) const override;
    float paramMax(int32_t index) const override;
    float getParam(int32_t index) const override;
    void setParam(int32_t index, float value) override;
    std::shared_ptr<dsp::Device> clone() const override;
    void setSampleRate(double sr, int32_t maxBlock) override;
    void setTransport(double beatStart, double samplesPerBeat, bool playing) override;
    void setTransportInfo(const dsp::TransportInfo& info) override;
    void process(float* buf, int32_t frames) override;
    int32_t scopeRead(float* out, int32_t maxSamples) const override;
    std::string deviceText(int32_t id) const override;

    bool acceptsSidechain() const override { return true; }
    int32_t sidechainSourceTrackId() const override { return source_.load(std::memory_order_relaxed); }
    void setSidechainSourceTrackId(int32_t id) override { source_.store(id, std::memory_order_relaxed); }
    void setSidechain(const float* interleaved, int32_t frames) override {
        scBuf_ = interleaved;
        scFrames_ = frames;
    }

    // Scope: the scalars, then one bar of history in kBins places (output peak, lowest gain, hit) (specs/152 § Telemetry). A place
    // is a position in the bar, not a time ago, so the picture stands still while the playhead runs.
    enum Scalar : int32_t {
        S_Gain = 0, // the gain now, linear
        S_InPk,
        S_OutPk,
        S_KeyPk,
        S_ExtKey,
        S_Hits,     // hits heard since load
        S_BarPos,   // 0…1, the playhead
        S_BarBeats, // beats across the graph
        S_Playing,
        S_Bpm,
        kScope
    };
    static constexpr int32_t kBins = 512;

  private:
    static constexpr int32_t kSplitFade = 1024;
    float get(int32_t i) const { return params_[static_cast<std::size_t>(i)].load(std::memory_order_relaxed); }

    std::array<std::atomic<float>, pump::Count> params_{};
    std::atomic<int32_t> source_{-1};
    const float* scBuf_ = nullptr;
    int32_t scFrames_ = 0;
    double sr_ = 48000.0;

    double beat_ = 0.0, spb_ = 0.0, barBeats_ = 4.0; // the song
    bool playing_ = false;
    double sinceHit_ = 1e9; // Audio: beats since the last hit

    pump::CurveTable table_;
    pump::HitDetector detector_;
    dsp::BlockRamp mixRamp_;
    float gain_ = 1.0f, fastSlew_ = 1.0f, slowSlew_ = 1.0f;
    std::array<dsp::Lr4Splitter, 2> split_{};
    float splitHz_ = -1.0f;
    bool splitOn_ = false;
    int32_t splitFade_ = 0;

    std::atomic<float> gainA_{1.0f}, inA_{0.0f}, outA_{0.0f}, keyA_{0.0f}, extA_{0.0f}, posA_{0.0f}, barA_{4.0f};
    std::atomic<float> playA_{0.0f}, bpmA_{120.0f};
    std::atomic<int32_t> hits_{0};
    std::array<std::atomic<float>, kBins> binOut_{}, binGain_{}, binHit_{};
    int32_t bin_ = -1;
    float binPeak_ = 0.0f, binLow_ = 1.0f, binMark_ = 0.0f;
};
} // namespace nota::devices
