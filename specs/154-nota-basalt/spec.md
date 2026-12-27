# Feature Specification: Nota Basalt — a wavetable synth built around movement

**Feature Branch**: `live-look` (this fork)

**Created**: 2026-12-26

**Status**: Implemented

**Input**: User description: "and create plugin like massive for me"

**Mockup**: [`mockup.html`](mockup.html) — the 700 × 260 card in Live Dark and Live Light, its four tabs, a
connection being dragged. Agreed with the user. Added since: a Poly / Mono switch beside the macros.

## Nota Context

**Feature area**: engine (C++), managed app, UI. A built-in instrument, end to end (`nota-instrument`).
Its names, waves, shapes, drawings and sounds are its own.

## User Scenarios & Testing

### User Story 1 - Make a bass that moves (Priority: P1)

A producer adds Basalt, picks a wave and drags Move 1 onto the filter's cutoff. The bass wobbles in time.

1. **Given** a new Basalt, **When** a source is dropped on a knob, **Then** it is connected at +35 % and
   the knob shows how far it moves.
2. **Given** a connection, **When** the knob is dragged with ⌥ held, **Then** its depth changes.
   A right-click lists what moves the knob, adds a source and removes one.
3. **Given** the song plays, **Then** the movers follow its position; a seek lands them on the new place.

### User Story 2 - Start from a sound (Priority: P1)

Sixteen factory sounds: basses, leads, keys and plucks, pads. Each has named macros that change it.

### User Story 3 - Draw the movement (Priority: P2)

A mover is an LFO, sixteen steps to draw, or a phrase of sixteen shapes to click through. An envelope is
dragged in its graph.

### Edge Cases

- All 32 connections used: the next one isn't made, and the card says so.
- Several sources on one knob: they add up and stop at the knob's ends.
- A seventeenth note takes the oldest voice without a click.
- Another number of unison voices while a note is held: it changes without a click.

## Requirements

- **FR-001**: Three wavetable oscillators (five tables) with Position, Shape (Bend, Sync, Formant), Level
  and semitones; a fourth, Cross, that bends, rings or moves the one it points at; noise with a colour;
  feedback.
- **FR-002**: Two filters (Low 24, Low 12, Band, High, Notch) with Cutoff, Resonance and Drive, from one
  after the other to side by side, and a blend of their outputs.
- **FR-003**: Four envelopes, each can loop; Env 1 is the volume. Four movers in the song's time.
- **FR-004**: Eight macros. With velocity, key, mod wheel and pressure there are twenty sources for forty
  controls, over 32 connections of −100…100 %.
- **FR-005**: Two inserts (Drive, Crush, Fold), two spaces (Room, Echo, Chorus) and a three-band EQ.
- **FR-006**: 16 voices, 1–8 unison voices with detune, glide, Poly / Mono, sustain pedal, pitch bend and
  per-note expression.
- **FR-007**: The graphs show the wave, the filter, the envelope and the mover as the engine plays them.
- **FR-008**: Every control is a parameter: automation, MIDI Learn, presets, undo, save and reload.
- **FR-009**: 16 factory presets, controller pages and pictures, an MCP profile, tools and skill.

## Success Criteria

- **SC-001**: In tune within 1 cent; aliasing under −50 dB.
- **SC-002**: The same sound at any block size.
- **SC-003**: The first 12 partials of the drawn waves are within 0.08 of the played ones, the drawn filters
  within 2 dB, and the drawn envelopes and movers follow the running ones.
- **SC-004**: The loudest 400 ms of every factory preset are between −24 and −15 dB, with peaks under 0.9.
- **SC-005**: Every parameter comes back after save and reload.
