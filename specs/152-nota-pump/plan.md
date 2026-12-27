# Implementation Plan: Nota Pump

**Spec**: [spec.md](spec.md) · **Parameters and telemetry**: [contracts/parameters.md](contracts/parameters.md)

## Design

- **Engine** `modules/devices/src/effects/pump/`: `PumpParams.h` (table), `PumpCurves.h` (formulas and a
  1024-point table rebuilt only when Curve or Slope changes), `PumpDetector.h` (fast against slow
  follower, so a hit is found by how sharply it rises), `Pump.h` / `Pump.cpp`.
- **Phase**: in Beat it is read from the song position within the bar at every sample, never
  integrated, so a seek, a loop and an export agree. In Audio it counts beats since the last hit.
- **Clicks**: the gain follows its target over 1 ms, and over 12 ms when an Audio pass runs out.
- **Lows only**: the shared LR4 splitter; turning it on or off cross-fades over 1024 samples.
- **Card**: `PumpDeviceBody` on `CardLayout`, `PumpGraph`, `PumpCurvePicker`. The control wiring is in
  the new `EffectControls`, which the next effect cards use too.
- **One set of curves in C#**: `Nota.Application/Displays/PumpCurves.cs`, for the card and the
  controller picture. The smoke test compares it with the engine's text 2.

## Constitution check

No allocation, lock or system call on the audio thread. No new dependency. No JUCE. P/Invoke untouched.
