# Secunderabad Jn - full track rebuild from the hand-drawn sketch (DRAFT)

Code: `Scripts/Core/SecunderabadSketchStation.cs` (called first in `LimitBuilder.Expand`). Based on `main` at v121. `VERSION.txt` is not changed.

## How the sketch was read (photo turned 90 degrees)
- Left = platforms, the vertical line = "platforms starting points (signals should be here)", right = main lines. z = -1300 - 0.85 x (pixel - 470).
- P1 to P10 are straight parallel tracks, x = -2.25 / 2.25 / 12.65 / 17.15 / 27.55 / 32.05 / 42.45 / 46.95 / 57.35 / 61.85 m (same as before, so the platforms, FOB, building and shed stay where they are).
- The **Main line Down = P3** and the **Main line Up = P4**. They run on and join the route at D900 / U900 by two S-curves (`sk_down_link`, `sk_up_link`).
- No ladders: all links are the 13 crossovers below.

| Crossover | Joins | Position (sketch px) |
|---|---|---|
| xo_SK_p2_p1 | P1 - P2 | 612 -> 720 |
| xo_SK_p3_p2 | P2 - P3 | 820 -> 1000 |
| xo_SK_p3_p4 | P4 - P3 | 620 -> 765 |
| xo_SK_p3_p4b | P4 - P3 | 930 -> 1075 |
| xo_SK_p4_p3 | P3 - P4 | 1075 -> 1250 |
| xo_SK_p3_p4c | P4 - P3 | 1250 -> 1340 |
| xo_SK_p4_p5 | P5 - P4 | 710 -> 875 |
| xo_SK_p5_p6 | P6 - P5 | 810 -> 945 |
| xo_SK_p6_p7 | P7 - P6 | 605 -> 735 |
| xo_SK_p4_p9 | P9 - P4 (long diagonal) | 580 -> 1140 |
| xo_SK_p4_p10 | P10 - P4 (long diagonal) | 735 -> 1290 |
| xo_SK_p9_p10 | P10 - P9 | 825 -> 1085 |
| xo_SK_p8_p9 | P9 - P8 | 1140 -> 1320 |

## What changed in the game data (done at start-up, nothing in the JSON route file was edited)
- Old yard tracks A-H, the ladder turnouts and the limit SC (X1-X4) are removed.
- `d0` (P1) and `u17` (P2) keep their ids and platform marks but now end in the throat. P3..P10 are straight chains cut where crossovers attach; the platform piece keeps its old id (`sc_yard_*_seg*`) so platform labels, platform objects and the timetable start edge keep working.
- Every track and crossover has its hidden reverse twin; each crossover has two guard signals; starter signals `SC-Pn-START-U/D` stand at the vertical line.
- `LimitBuilder.Expand`: the rebuild runs first; when it removes the only limit, the Charlapalli Platforms 1-2 hook (`CharlapalliYard.AddTracks`) still runs.
- `Train.PickNext`: the computer-driven train may follow the new `xo_SK_*` crossovers (other crossovers are still skipped by it).
- `Data/trains.json`: Cherlapalli starts at offset 1225 (the new Platform 4 mark).
- If the rebuild fails for any structural reason, the route data is put back and the old station runs (then the Cherlapalli start offset is wrong, set it back to 425).

## Known limits of the drawing as read (to check against the photo)
- The three small strokes P7-P6, P6-P5 and P5-P4 do not chain up to the mains, so trains cannot route between the main lines and P6, P7 and P8 (P8 only from P9, going down). P1-P5, P9 and P10 are reachable. Moving those strokes a little would fix it.
- The computer-driven trains only choose switches for arrivals (the controller); a departure that must cross (for example Cherlapalli from P4 to P3) needs its first switch set.
- Crossing angles are shallow (about 1 in 12), so the rail frog is not drawn where a long diagonal crosses a track (existing rule in `RTCrossoverFrogs`).
- Not built or run yet (no Godot in the chat).
