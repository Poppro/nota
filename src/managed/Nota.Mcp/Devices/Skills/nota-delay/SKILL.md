---
name: nota-delay
description: How to use Nota Delay for synced echoes, ping-pong, slapback and tape-style feedback, and how to keep repeats out of the way.
kind: device
version: 1.0.0
author: Nota contributors
license: CC-BY-4.0
tags: [delay, echo, tape, pingpong, space]
targets:
  device: { family: audio, kind: 3, version: 1 }
---

# Nota Delay

## What it is for

Echoes synced to the song or in milliseconds: vocal throws, rhythmic guitar echoes, slapback,
ping-pong width, tape-like wobble and self-oscillating dub feedback.

## Signal flow

Input → delay lines (`Sync` with `Div L` / `Div R`, or `Time L` / `Time R`; `Link L/R`, `Spread`,
`Ping-Pong`) → feedback loop (`Feedback`, `Diffuse`, `Low Cut`, `High Cut`, `Tape Mode`, `Wow Rate`
/ `Wow Depth`) → `Width`, `Bass Mono` → `Dry/Wet` with `Dry Level` (or `Wet Only` on a return) →
`Output`. `Freeze` loops what is in the buffer.

## Parameters that matter

No profile: raw parameters with `set_device_params` raw edits; text id 0 shows the divisions or
times the values make. All run 0..1 except `Div L` / `Div R`, which step in sevenths from −4/7:
1/64 −0.571 · 1/32T −0.429 · 1/32 −0.286 · 1/16T −0.143 · 1/16 0 · 1/8T 0.143 · 1/8 0.286 ·
1/8 dotted 0.429 · 1/4T 0.571 · 1/4 0.714 · 1/4 dotted 0.857 · 1/2 1.

## Recipes

- **Vocal throw**: Delay on a return with `Wet Only`, Sync 1/4 dotted or 1/8, Feedback 30–40 %,
  Low Cut 300 Hz, High Cut 5 kHz; automate the send on the last word of a phrase.
- **Slapback**: Sync off, Time about 80–120 ms, Feedback low, Dry/Wet 20 %.
- **Tick roll from one hit**: Sync 1/32, `Link L/R` on, Feedback 85–94 %, Dry/Wet 50 % on a drum pad;
  Feedback sets how long the roll lasts.
- **Ping-pong width**: Ping-Pong on, Sync 1/8, Feedback 35 %.
- **Dub swell**: Tape Mode on, Feedback high, automate High Cut down while it builds.

## Common mistakes

- Full-range repeats: they clash with the dry part; filter the feedback.
- Too much feedback for too long: the repeats pile up; clear the loop (action 0) after Freeze.

## What to check

- Text id 0 = a one-line summary of what it is doing now (sync division or free times, ping-pong,
  feedback, mix, or that it is frozen). `get_device_state` raw true gives the values.
- `run_device_action` id 0 clears the loop (empties the delay buffer, so whatever is still
  circulating stops; useful after Freeze).
