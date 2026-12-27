---
name: nota-basalt
description: How to build moving wavetable sounds with Nota Basalt — growls, wobbles, plucks and pads — and connect anything to anything.
kind: device
version: 1.0.0
author: Nota contributors
license: CC-BY-4.0
tags: [instrument, synth, wavetable, bass, growl, wobble, pad, pluck, modulation]
targets:
  device: { family: instrument, kind: 21, version: 1 }
---

# Nota Basalt

## What it is for

A wavetable synth made for sounds that move: growling and talking basses, wide leads, plucks and slow
pads. Three oscillators, two filters, eight sources of movement and up to 32 connections.

## Signal flow

Oscillators 1–3 and noise (a fourth oscillator, Cross, bends, rings or moves the one it points at) →
filter 1 and filter 2, one after the other or side by side → Env 1 is the volume → insert 1 → insert 2 →
space 1 → space 2 → EQ → "volume".

## Parameters that matter

Every raw parameter is 0…1, set with `set_device_params` raw edits by the ids the `guide` lists.

- "o1table": 0 Edge (saw to square), .25 Throat (vowels), .5 Glass, .75 Reed (pulse), 1 Grit. "o1pos" moves
  through the table; "o1shape" acts as "o1mode" says: 0 Bend, .5 Sync, 1 Formant.
- "f1type": 0 Low 24, .25 Low 12, .5 Band, .75 High, 1 Notch. "f1cut" .5 is near 630 Hz.
- "m1kind": 0 LFO, .5 Steps, 1 Phrase. "m1rate": 0 1/16, .25 1/8, .5 1/4, .75 1/2, 1 1/1. All follow the song.
- "k1"…"k8": the macros. A macro is a source like any other: it does nothing until it is connected.

Connections are the values `source`, `target` and `depthPercent` of `set_device_params`: one per call.

## Recipes

- **Wobble bass**: "mono" 1, Edge an octave down, "f1cut" .3, then Move 1 → "f1cut" at 45 %.
- **Growl**: Throat in Formant mode, Move 1 as Phrase → "o1pos" at 45 % and → "f1cut" at 35 %, drive on insert 1.
- **Pluck**: Env 1 with sustain 0, Env 2 → "f1cut" at 45 % with a short decay, "f1cut" low.
- **Slow pad**: Env 1 attack .45 and release .6, Move 1 at 1/1 → "o1pos" at 40 %, chorus and room.

## Common mistakes

- Connecting a source to a knob already at its end: the sum stops at 0 and 1, so leave room for the depth.
- Turning up "o2pos" while "o2level" is 0: only oscillator 1 sounds at first.
- Setting a macro and hearing nothing: look in `routes` for what it moves.

## What to check

- `get_device_state`: `summary`, `oscillators`, `filters`, `movers`, `effects` in words; `routes` with each
  depth and where its source is now; `macros` with their names; `activeVoices`; `guide` for the ids.
