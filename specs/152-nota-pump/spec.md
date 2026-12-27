# Feature Specification: Nota Pump — a beat ducker

**Feature Branch**: `live-look` (this fork)

**Created**: 2026-12-26

**Status**: Implemented

**Input**: User description: "let's make a plugin like Nicky Romero Kickstart 2"

**Mockup**: [`mockup.html`](mockup.html) — the L (700 × 260) and S (260 × 260) cards in Live Dark and
Live Light, Beat and Audio, playing and without input, on and turned off. Agreed with the user.

Its own name, curves and design; nothing is taken from the product named in the request.

## Nota Context

**Feature area**: engine (C++), managed app, UI. A built-in audio effect, end to end (`nota-instrument`).

## User Scenarios & Testing

### User Story 1 - Pump in time with the song (Priority: P1)

A producer drops Pump on a bass or a pad, picks a curve and turns Dry/wet. The sound ducks on every
beat without routing a kick.

1. **Given** a held sound at 120 BPM, **When** playback runs at the defaults, **Then** it is silent at
   each beat and back to full level before the next.
2. **Given** playback starts in the middle of a bar, **Then** the curve is where it would have been
   had the song played from the start.
3. **Given** Dry/wet 0 %, **Then** the output is the input.

### User Story 2 - Follow a kick that is not on every beat (Priority: P2)

With Trigger on Audio and another track (or one pad of it) as the source, each hit plays the curve once.
Loop repeats it until the next hit.

1. **Given** kicks between the beats, **Then** the sound ducks on the kicks and not on the beats.
2. **Given** quiet and loud hits, **Then** both count. **Given** a held note, **Then** it counts once.

### User Story 3 - Duck only the low end (Priority: P2)

With Lows only on, what is under Split ducks and the rest stays as it was.

### Edge Cases

- Stopped transport: the clock runs on at the song's tempo, so a live input still pumps.
- 3/4 and other meters: a curve restarts on the bar.
- Slope and curve changes while playing, gates, loops and seeks: no clicks.
- No source routed with Audio: the device listens to its own track.

## Requirements

- **FR-001**: Sixteen curves, picked with one click, each named on hover.
- **FR-002**: Slope (±100) brings the volume back later or sooner without changing the depth.
- **FR-003**: Length 1/8, 1/4, 1/2, 1/1, in the song's time.
- **FR-004**: Trigger Beat or Audio; Audio has a source, Sensitivity and Loop.
- **FR-005**: Lows only with Split 40–1000 Hz.
- **FR-006**: Dry/wet 0–100 % and a read-out of the deepest point.
- **FR-007**: The graph shows one bar of the sound with the volume over it, the hits and the playhead;
  dragging it moves Slope.
- **FR-008**: Every control is a parameter: automation, MIDI Learn, presets, undo, save and reload.
- **FR-009**: No latency.
- **FR-010**: 16 factory presets, a controller page and picture, and an MCP profile and skill.

## Success Criteria

- **SC-001**: On a held tone the level at each beat is under 7 % and over 97 % late in the beat.
- **SC-002**: Starting mid-song matches playing from the start within 0.3 %.
- **SC-003**: The largest step between two samples of a ducked constant is under 4 % of its level, for
  every curve at Slope −100, 0 and +100.
- **SC-004**: The card draws the same curves the engine plays.
