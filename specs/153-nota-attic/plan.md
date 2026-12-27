# Implementation Plan: Nota Attic

**Spec**: [spec.md](spec.md) · **Parameters and telemetry**: [contracts/parameters.md](contracts/parameters.md)

## Design

- **Engine** `modules/devices/src/effects/attic/`: `AtticParams.h` (table), `AtticTape.h` (the delay line,
  the wobble, dropouts, tape stop), `AtticStages.h` (sampler, dust, tone, room), `Attic.h` / `Attic.cpp`.
- **Order**: tape → Drive → Sampler → Dust → Tone → Room → Gain, mixed with the dry sound.
- **Wobble**: five sines in cents, turned into a delay by integration. The delay is worked out from the
  song's position, so a seek, a loop and an export agree.
- **Delay is part of the sound**: a few ms at the defaults, up to about 35 ms. It isn't reported as
  latency, because it moves.
- **Control steps**: slow values move every 16 samples on a grid of the device's own, so the host's block
  size never shows in the sound. A change of Speed glides over 200 ms.
- **Card**: `AtticDeviceBody` on `CardLayout`, `AtticGraph`, `HoldButton`, wired with `EffectControls`.
- **One wobble in C#**: `Nota.Application/Displays/AtticMotion.cs`, for the card and the controller
  picture. The smoke test compares it with the engine's text 2.

## Constitution check

No allocation, lock or system call on the audio thread. No new dependency. No JUCE. P/Invoke untouched.
