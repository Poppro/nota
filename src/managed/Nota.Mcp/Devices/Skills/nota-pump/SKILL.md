---
name: nota-pump
description: How to make a bass, pad or bus duck in time with the song, or on every kick, with Nota Pump.
kind: device
version: 1.0.0
author: Nota contributors
license: CC-BY-4.0
tags: [sidechain, ducking, pump, volume, dynamics, house, edm]
targets:
  device: { family: audio, kind: 32, version: 1 }
---

# Nota Pump

## What it is for

A beat ducker: a curve pulls the volume down and brings it back once per `Length`. It gives the
pumping of a sidechained compressor without routing a kick, and it does the same thing on every beat.
Put it on what should make room (bass, pads, a synth bus), not on the kick. It adds no latency.

## Signal flow

What starts the curve (`Trigger`: 0 the song, 1 hits in the key) → the curve (`Curve`, bent in time
by `Slope`, one pass per `Length`) → how deep (`Dry/Wet`) → applied to the whole signal, or only to
what is under `Split` when `Lows Only` is on. The key is this track, or another track routed with
`set_device_sidechain`.

## Parameters that matter

Raw parameters are in their units, set with `set_device_params` raw edits:

- `Curve` 0…15: 0 Classic, 1 Tight (back quickly), 2 Round, 3 Late (a long swell), 4 Ramp, 5 Hold,
  6 Snap and 7 Half (gates), 8 Shallow (never below −6 dB), 9 Dip (a short notch), 10 Valley,
  11 Double, 12 Triplet, 13 Stairs, 14 Bounce, 15 Swell.
- `Dry/Wet` 0…100 %: the depth. 100 reaches silence on most curves.
- `Slope` −100…100: + brings the volume back later, − sooner.
- `Length` 0 = 1/8, 1 = 1/4, 2 = 1/2, 3 = 1/1.
- `Trigger` 0 Beat / 1 Audio. With Audio: `Sensitivity` 0…100 % (higher hears softer hits) and
  `Loop` 0 / 1 (repeat the curve until the next hit).
- `Lows Only` 0 / 1 and `Split` 40…1000 Hz: duck only the low end.

## Recipes

- **Four-on-the-floor pump**: Curve 0, Length 1, Dry/Wet 100 on the bass and 60–80 on the pads.
- **Room for the kick, nothing audible**: Lows Only 1, Split 100–150, Curve 1.
- **Offbeat bass from a held note**: Curve 7, Length 1.
- **A kick that is not on every beat**: Trigger 1, `set_device_sidechain` with the kick's track, Curve 1.

## Common mistakes

- Putting it on the kick itself: the kick loses its start.
- Trigger Audio with no source routed: it then listens to its own track.
- Length 1/4 in a song whose kick plays half time: use 1/2, or Trigger Audio.

## What to check

- `get_device_state`: `curve`, `length`, `trigger`, `gainDb` now, `lowestDb` over the last bar, `bar`
  (the last bar in 16 steps with gain, output and hits), `hits`, `externalKey`, `keySourceTrackId`.
- Text ids: 0 = a one-line summary, 1 = the live reading, 2 = 33 points of the current curve.
