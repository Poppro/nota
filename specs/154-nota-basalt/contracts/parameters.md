# Nota Basalt parameters (kind 21)

335 parameters, all 0…1. Saved by id. A choice of *n* is index / (*n* − 1).

| Ids | Name | Values |
|---|---|---|
| `o1`…`o3` + `table` | Osc n · Table | Edge, Throat, Glass, Reed, Grit |
| `mode` | Osc n · Mode | Bend, Sync, Formant: what Shape does |
| `semi` | Osc n · Semitones | −24…24 st, 0.5 = 0 |
| `pos` `shape` `level` | Position, Shape, Level | 0…100 % |
| `xinto` | Cross · Into | Osc 1, 2, 3 |
| `xbend` `xring` `xmove` | Cross · Bend, Ring, Move | 0…100 % |
| `xpitch` | Cross · Pitch | ×1/2, ×1, ×2, ×4, ×8 |
| `noise` `colour` `feedback` | Noise · Level, Colour; Feedback | 0…100 % |
| `f1` `f2` + `type` | Filter n · Type | Low 24, Low 12, Band, High, Notch |
| `cut` `reso` `drive` | Cutoff, Resonance, Drive | Cutoff on a log scale |
| `in2` `out` | Path | filter 2 fed by filter 1 … by the oscillators; output from filter 1 … 2 |
| `e1`…`e4` + `a d s r loop` | Env n | Env 1 is the volume |
| `m1`…`m4` + `kind` | Move n · Kind | LFO, Steps, Phrase |
| `rate` | Move n · Rate | 1/16, 1/8, 1/4, 1/2, 1/1 |
| `blend` `glide` | Sine to Saw, Glide | LFO; Steps |
| `s1`…`s16` | Move n · Step | 0…100 % |
| `p1`…`p16` | Move n · Shape | Hold, Fall, Rise, Bump, Pluck, Gate, Rest |
| `r1`…`r32` + `src dst amt` | Route n | source 0…20, target 0…40, −100…100 % (0.5 = 0) |
| `k1`…`k8`, `k1name`…`k8name` | Macro n | 0…100 %; one of 41 names |
| `i1` `i2` + `type amt tone` | Insert n | Off, Drive, Crush, Fold |
| `s1` `s2` + `type amt size` | Space n | Off, Room, Echo, Chorus |
| `eqlow` `eqmid` `eqhigh` | EQ | 0.5 = 0 dB |
| `unison` `detune` | Unison, Detune | 1…8 voices; 0…50 ct |
| `glide` `mono` `volume` | Glide, Mono, Volume | Volume 0.7 = 0 dB |
| `bend` `bendrange` `modwheel` | the wheels | bend range ±1…24 st |

`s1`/`s2` alone name the spaces' fields (`s1amt`); a mover's steps carry its own prefix (`m1s1`).

**Sources**: 1–4 Env, 5–8 Move, 9–16 Macro, 17 Velocity, 18 Key, 19 Mod wheel, 20 Pressure.
**Targets**, 1–40 in this order: `o1pos`, `o1shape`, `o1level`, `o1semi`, `o2pos`, `o2shape`, `o2level`,
`o2semi`, `o3pos`, `o3shape`, `o3level`, `o3semi`, `xbend`, `xring`, `xmove`, `xpitch`, `noise`, `colour`,
`feedback`, `f1cut`, `f1reso`, `f1drive`, `f2cut`, `f2reso`, `f2drive`, `in2`, `out`, `detune`, `i1amt`,
`i1tone`, `i2amt`, `i2tone`, `s1amt`, `s1size`, `s2amt`, `s2size`, `eqlow`, `eqmid`, `eqhigh`, `unison`.

Route 1 starts as Mod wheel → Filter 1 · Cutoff at +30 %.

**Pressure** makes a note up to 1.5 times as loud, as on the other synths; the source comes on top.

**Telemetry** (`scopeRead`, 66 floats): beat modulo 64, voices, output peak, playing; then 21 source values
and 41 target values of the newest voice, in the order above (index 0 of each is unused).
