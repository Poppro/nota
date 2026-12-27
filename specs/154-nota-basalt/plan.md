# Implementation Plan: Nota Basalt

**Spec**: [spec.md](spec.md) · **Parameters and telemetry**: [contracts/parameters.md](contracts/parameters.md)

## Design

- **Engine** `modules/devices/src/instruments/basalt/`: `BasaltParams` (table, names, texts), `BasaltTables`
  (the waves, one set for all instances, a copy per octave without partials that would alias), `BasaltMotion.h`
  (envelopes and movers), `BasaltPatch.h` (the parameters a chunk plays with and its connections),
  `BasaltVoice`, `BasaltSpaces.h` (inserts, spaces, EQ), `Basalt` (notes, voices, mix).
- **Control steps**: sources and knobs move in chunks on a grid of the instrument's own and are smoothed in
  between, so the host's block size never shows in the sound.
- **Movers** are shared by the voices and worked out from the song's position. Stopped, they go on from where
  they were.
- **Connections** are parameters (source, target, amount), so presets, undo and automation need nothing more.
- **Card**: `BasaltInstrumentCard`, `BasaltPatch` (connections by name), `BasaltViews` (graphs) and
  `BasaltRouteViews` (`BasaltTarget` around a knob, `BasaltSourceStrip`). `Knob.Depths` draws the ring.
- **One set of formulas in C#**: `Nota.Application/Displays/BasaltShapes.cs`, for the card and the controller
  picture. The smoke test holds them to the engine's sound and live readings.
- **Kinds**: `InstrumentKinds.Of` replaces the fixed upper limits that project, preset and browser each had.

## Constitution check

No allocation, lock or system call on the audio thread. No new dependency. No JUCE. The one new import,
`nota_engine_add_basalt_track`, is in `Nota.Engine/Interop`.
