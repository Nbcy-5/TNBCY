# Secunderabad Jn station throat - from the hand-drawn sketch (DRAFT)

Based on `main` at **v120**. This branch does not change `VERSION.txt` so it can merge cleanly; set the version at merge time.

## What the sketch shows (photo turned 90 degrees)

| Sketch item | Meaning in the game |
|---|---|
| Platform P1 .. P10 | ten platform tracks, P1 = Down main (`d0`), P2 = Up main (`u17`), P3..P6 = yard tracks A..D, P7..P10 = yard tracks E..H |
| Main line Down / Main line Up | `d1..` / `u16..` towards Moula Ali, Charlapalli, Ghatkesar |
| Crossovers (intersection) | crossovers that cross each other (scissors / X) in the throat |
| Join point / link | where the platform tracks join the mains (the fan of turnouts D -> E -> F -> G -> H and the P1/P2 crossovers) |
| Platforms, starting points, signals, shed | platform number boards, stop marks, starter signals (`SC-Pn-START-U/D`), shed (`MainShed.cs`) |

## Track positions already in the game (x across, z along; z = 0 is the buffer end, more negative is towards the mains)

| Platform | Track | x (m) | Throat nodes (z) |
|---|---|---|---|
| P1 | `d0` Down main | -2.25 | `U~r~D~d0@2030`, `U~r~D~d0@2000`, `U~r~D900` |
| P2 | `u17` Up main | 2.25 | `U~u17@...` (about -2030, -1900) |
| P3 | A | 12.65 | `SC_YARD_A_J1700` (-1700) |
| P4 | B | 17.15 | `SC_YARD_B_J1600`, `J1400` |
| P5 | C | 27.55 | `SC_YARD_C_J1300`, `J1200` |
| P6 | D | 32.05 | `SCY_D` (-1300), `SC_YARD_D_J1100` |
| P7 | E | 42.45 | `SC_YARD_E_J1150` |
| P8 | F | 46.95 | `SC_YARD_F_J1060` |
| P9 | G | 57.35 | `SC_YARD_G_J950`, `SC_YARD_G_J700` |
| P10 | H | 61.85 | `SCY_H1` (-910), `SC_YARD_H_J860`, `SC_YARD_H_J700` |

Tracks are 4.5 m apart inside a pair (P1/P2, P3/P4, P5/P6, P7/P8, P9/P10) and 10.4 m apart between pairs (a platform lies there), so a crossover can only join the two tracks of one pair, inside the throat.

## What this draft adds (step 1)

`Scripts/Core/SecunderabadSketchLayout.cs` adds the opposite-leaning crossover of each pair, so two crossovers cross each other:

- P5/P6: `xo_SC_sketch_p5_p6` (C J1300 -> D J1100) crosses `xo_SC_sketch_p6_p5` (SCY_D -> C J1200)
- P9/P10: `xo_SC_sketch_p9_p10` (G J950 -> H J700) crosses `xo_SC_sketch_p10_p9` (SCY_H1 -> G J700)

Every new crossover has its hidden reverse twin and two guard signals, defaults to MAIN, and is skipped (route left as it was) if any safety check fails. The frogs where the two cross are drawn by the existing `RTCrossoverFrogs()`.
One line in `LimitBuilder.Expand` calls it after `YardExtension.AddCrossovers(net)`. Set `SecunderabadSketchLayout.Enabled = false` to switch it off.

## Still to do (next steps, in this order)

1. Build in Godot and look at the throat at P5/P6 and P9/P10 (crossing angle is shallow, about 1 in 10; the frog is skipped below 0.10).
2. P7/P8 and P3/P4 scissors need one more node on those tracks (cut the track) so the two crossovers cross at a usable angle.
3. P1/P2 scissors between the two mains just before the platforms.
4. Check Charlapalli (P3 -> main line D) and the AI timetable still run through the new switches.
5. Platform number boards, starter signals and shed positions against the sketch.
