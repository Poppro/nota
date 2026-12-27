# Feature Specification: Nota Attic — worn tape in one device

**Feature Branch**: `live-look` (this fork)

**Created**: 2026-12-26

**Status**: Implemented

**Input**: User description: "and make a warble lofi hiphop vintage plugin"

**Mockup**: [`mockup.html`](mockup.html) — the L (700 × 260) and S (260 × 260) cards in Live Dark and
Live Light, every stage open, with four presets. Agreed with the user.

## Nota Context

**Feature area**: engine (C++), managed app, UI. A built-in audio effect, end to end (`nota-instrument`).

## User Scenarios & Testing

### User Story 1 - Make a clean part sound old (Priority: P1)

A producer drops Attic on keys, a guitar or a loop. It wobbles, crackles and closes in at once; one
knob, Age, makes all of it stronger or weaker.

1. **Given** the defaults, **When** a clip plays, **Then** the pitch drifts and dust is heard under it.
2. **Given** Age 0 %, **Then** only Drive and Gain are left. **Given** Dry/wet 0 %, **Then** the output
   is the input.
3. **Given** the same project played or exported twice, **Then** the pitch and the dropouts fall in the
   same places.

### User Story 2 - Use one stage alone (Priority: P2)

Each of the six stages (Warble, Dust, Sampler, Dropouts, Room, Tone) has a switch and an amount. With
only Warble on, the device is a tape wobble and nothing else.

### User Story 3 - Stop the tape (Priority: P2)

Holding the button (or automating Tape Stop) slows the sound to a stop. Letting go brings it back in time.

### Edge Cases

- Stopped, empty project: silent. Dust plays with the song, or while something comes in.
- Seek and loop: the wobble lands at once on the new place.
- The card goes away while the stop button is held: the tape starts again.
- Dry/wet part way: the tape stop still silences the dry sound.

## Requirements

- **FR-001**: Six stages, each with a switch and an amount; Age (0–200 %) scales every amount.
- **FR-002**: Warble: Wow, Flutter, Speed, Uneven, Stereo. It follows the song's position.
- **FR-003**: Dust: Crackle, Hiss, Hum, Duck. Sampler: Crush, Bits, Rate. Dropouts: Depth, Often, Length.
  Room: amount, Size, Dark. Tone: Close, Highs, Lows, Bump.
- **FR-004**: Tape stop in 0.7 s, back in time on release.
- **FR-005**: Drive, Gain ±9 dB, Dry/wet.
- **FR-006**: The graph shows the last 6.4 s of the sound with the pitch over it, in cents.
- **FR-007**: A press on a stage opens its other settings beside the graph.
- **FR-008**: Every control is a parameter: automation, MIDI Learn, presets, undo, save and reload.
- **FR-009**: 16 factory presets, controller pages and pictures, and an MCP profile and skill.

## Success Criteria

- **SC-001**: The measured pitch is within 1.5 cents of the drawn line at 32 places over 6.4 s.
- **SC-002**: Starting mid-song matches playing from the start within 0.3 % of full scale.
- **SC-003**: Dropouts, the tape stop and switching Warble while playing make no clicks.
- **SC-004**: With every stage off the output is the input, bit for bit.
- **SC-005**: Every factory preset plays within 0.5–1.8 times the input's peak.
