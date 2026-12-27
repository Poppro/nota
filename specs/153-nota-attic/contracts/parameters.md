# Nota Attic parameters (kind 33)

Raw units. The order is the saved layout: append only. A stage's effect is amount × Age, at most 100 %.

| # | Name | Range | Default | Notes |
|---|---|---|---|---|
| 0 | Age | 0…200 % | 100 | scales every stage’s amounts |
| 1 | Dry/Wet | 0…100 % | 100 |  |
| 2 | Drive | 0…100 % | 20 |  |
| 3 | Gain | −9…9 dB | 0 |  |
| 4 | Warble On | 0, 1 | 1 |  |
| 5 | Wow | 0…100 % | 45 | slow drift, 42 cents at most |
| 6 | Flutter | 0…100 % | 20 | quiver at 8.3 and 11.1 Hz |
| 7 | Speed | 0.2…3 Hz | 0.8 |  |
| 8 | Uneven | 0…100 % | 55 | regular … wandering |
| 9 | Stereo | 0…100 % | 25 | the sides drift apart |
| 10 | Dust On | 0, 1 | 1 |  |
| 11 | Crackle | 0…100 % | 40 |  |
| 12 | Hiss | 0…100 % | 25 |  |
| 13 | Hum | 0…100 % | 0 |  |
| 14 | Duck | 0…100 % | 50 | the sound pushes the dust down |
| 15 | Sampler On | 0, 1 | 1 |  |
| 16 | Crush | 0…100 % | 55 | the stage’s amount |
| 17 | Bits | 6…16 | 10 |  |
| 18 | Rate | 6000…44100 Hz | 13300 |  |
| 19 | Dropouts On | 0, 1 | 0 |  |
| 20 | Depth | 0…100 % | 60 | the stage’s amount |
| 21 | Often | 0…100 % | 30 |  |
| 22 | Length | 30…330 ms | 120 |  |
| 23 | Tape Stop | 0, 1 | 0 | 1 slows to a stop in 0.7 s |
| 24 | Room On | 0, 1 | 1 |  |
| 25 | Room | 0…100 % | 30 | the stage’s amount |
| 26 | Size | 0…100 % | 35 |  |
| 27 | Dark | 0…100 % | 70 |  |
| 28 | Tone On | 0, 1 | 1 |  |
| 29 | Close | 0…100 % | 60 | the stage’s amount: how far Highs and Lows close in |
| 30 | Highs | 1200…16000 Hz | 5000 |  |
| 31 | Lows | 20…500 Hz | 60 |  |
| 32 | Bump | 0…100 % | 20 | a lift where Highs starts to close |
| 33 | View | 0, 1 | 0 | card size, L or S |

**Telemetry** (`scopeRead`): input peak, output peak, pitch now in cents, dropout level, the tape's time in
seconds, how far it runs behind in ms, stopping, one spare; then 640 output peaks of 10 ms, oldest first.

**Text**: 0 summary, 1 live reading, 2 the wobble in cents at 33 points over 6.4 s.
