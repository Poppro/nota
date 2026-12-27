---
name: nota-attic
description: How to make a sound warbly, dusty and old with Nota Attic, from a light tape feel to a broken deck.
kind: device
version: 1.0.0
author: Nota contributors
license: CC-BY-4.0
tags: [lofi, tape, warble, wow, flutter, vinyl, crackle, vintage, hiphop]
targets:
  device: { family: audio, kind: 33, version: 1 }
---

# Nota Attic

## What it is for

Worn tape and an old sampler in one device: the pitch drifts, dust crackles, the top closes in. Use it
on keys, guitar, a drum loop or a whole beat for a lo-fi hip-hop sound.

## Signal flow

Tape (Warble, Dropouts, `Tape Stop`) → `Drive` → Sampler → Dust → Tone → Room → `Gain`, mixed with
`Dry/Wet`. Each stage has its own switch. `Age` scales the amounts of all six at once.

## Parameters that matter

Raw parameters are in their units, set with `set_device_params` raw edits:

- `Age` 0…200 %: one knob for how old it all is. 100 is as set; 0 leaves only Drive and Gain.
- Warble (`Warble On`): `Wow` (slow drift, up to 42 cents), `Flutter` (a quiver), `Speed` 0.2…3 Hz,
  `Uneven` (0 regular, 100 wandering), `Stereo` (the sides drift apart).
- Dust (`Dust On`): `Crackle`, `Hiss`, `Hum`, `Duck` (the sound pushes the dust down).
- Sampler (`Sampler On`): `Crush` (the amount), `Bits` 6…16, `Rate` 6000…44100 Hz.
- Dropouts (`Dropouts On`): `Depth`, `Often`, `Length` 30…330 ms.
- Room (`Room On`): `Room` (the amount), `Size`, `Dark`.
- Tone (`Tone On`): `Close` (the amount), `Highs` 1200…16000 Hz, `Lows` 20…500 Hz, `Bump`.
- `Tape Stop` 0 / 1: at 1 the tape slows to a stop in 0.7 s; at 0 it is back in time.
- `Drive` 0…100 %, `Gain` −9…9 dB, `Dry/Wet` 0…100 %.

## Recipes

- **Lo-fi piano**: the defaults; raise `Wow` to 60 for more drift.
- **Only the wobble**: every switch off but Warble, `Drive` 0.
- **Dusty drum loop**: `Crush` 85, `Bits` 9, `Rate` 16000, `Wow` under 15 so the beat stays firm.
- **Tape stop at the end of a phrase**: automate `Tape Stop` to 1 for the last beat, back to 0 on the bar.

## Common mistakes

- `Dry/Wet` around 50 with Warble on: the two copies beat against each other like a chorus. Use 100 for tape.
- A lot of `Wow` on a bass: it sounds out of tune. Keep it under 20.
- Expecting dust in a stopped project: it plays with the song, or while sound comes in.

## What to check

- `get_device_state`: `stagesOn`, `pitchCents` now, `tapeLevelDb` (the dropouts), `behindMs` (how far the
  tape runs behind, part of the sound), `stopping`, `inputDb`, `outputDb`.
- Text ids: 0 = a one-line summary, 1 = the live reading, 2 = 33 points of the wobble in cents over 6.4 s.
