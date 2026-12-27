# Nota Pump parameters (kind 32)

Raw units. The order is the saved layout: append only.

| # | Name | Range | Default | Notes |
|---|---|---|---|---|
| 0 | Dry/Wet | 0…100 % | 100 | depth of the duck |
| 1 | Curve | 0…15 | 0 | Classic, Tight, Round, Late, Ramp, Hold, Snap, Half, Shallow, Dip, Valley, Double, Triplet, Stairs, Bounce, Swell |
| 2 | Slope | −100…100 | 0 | bends the time by 2^(slope/50) |
| 3 | Length | 0…3 | 1 | 1/8, 1/4, 1/2, 1/1 |
| 4 | Trigger | 0, 1 | 0 | Beat, Audio |
| 5 | Sensitivity | 0…100 % | 60 | Audio |
| 6 | Loop | 0, 1 | 0 | Audio: repeat until the next hit |
| 7 | Lows Only | 0, 1 | 0 | |
| 8 | Split | 40…1000 Hz | 180 | 24 dB/oct |
| 9 | View | 0, 1 | 0 | card size, L or S |

**Telemetry** (`scopeRead`): gain, input peak, output peak, key peak, external key, hits, bar position,
beats per bar, playing, tempo; then one bar in 512 places, as output peak, lowest gain and hit.

**Text**: 0 summary, 1 live reading, 2 the current curve in 33 points.
