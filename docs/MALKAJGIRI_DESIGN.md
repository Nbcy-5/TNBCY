# Malkajgiri line - design notes (work in progress, not built yet)

Written so the work can continue in any session (chat or a machine with Godot). Nothing in this file changes the game.

## What the owner wants (from the hand sketch, photo 1000304674.jpg, and the chat)
- A NEW pair of Down and Up lines between Secunderabad and Moula Ali, separate from the existing "new tracks" (L3/L4/L5), the Up-side tracks and the outer tracks. All of those stay.
- The new pair runs on the LEFT of the Down main (travelling Down toward Ghatkesar), further left than everything that exists there.
- It connects to the Secunderabad main lines at the Secunderabad end and joins the Moula Ali main tracks at the other end (Moula Ali tracks go on toward Ghatkesar).
- Malkajgiri station on it: THREE tracks. Platform 1 track = Down line, Platform 2 track = Up line, and a LOOP LINE in the middle between the two platform tracks. Both mains are connected to the loop at both ends (crossovers), so a train can skip the station when needed.
- The pair crosses OVER the existing mainline on a bridge ("terrain cut", "track below bridge" in the sketch): the old mainline runs below the bridge in a cutting. The owner chose a FULL raised bridge, and both flyovers (Secunderabad end and Moula Ali end), because the Up main is on the right of the Down main and the new Up line has to cross to reach it.
- The scribbled area in the middle of the sketch is "don't consider this".
- Later (version 2 and 3): scenery - a Moula Ali style town, a factory with a chimney and smoke, a military compound with walls and fences, embankments, retaining walls, trees.

## Engine facts that matter (checked in the code)
- The track graph is nodes and edges built from `NetworkSpec` (`Scripts/Core/Specs.cs`, `TrackGraph.cs`). Positions are flat (Y = 0) EXCEPT since PR #112: a via point may be `[x, z, y]` (height above ground in metres). `TEdge.MaxY` is the highest point. Rails, ballast and sleepers follow Y automatically (they are built from `PosAt`).
- `Scripts/MainMalkajgiri.cs` (merged in PR #112) builds the earth embankment (below 5.5 m) and the concrete bridge deck with parapets and piers (above it) under any edge with `MaxY >= 0.3`. It builds nothing for flat edges. Not yet tested in the game.
- NOT done yet for height: cars do not pitch on a slope (`UpdateTrain` in `MainTrain.cs` sets `fwd.Y = 0`; wheels would be about 0.1-0.2 m off on a 15-25 permil ramp), `Gradient` of an edge must be set by hand to the real slope, overhead wire masts / signals / ground cutting under the bridge have not been checked for Y.
- Route set-up order: `Scenario` ctor -> `LimitBuilder.Expand(net)` -> `ExtraSignals.Add(net)` first, which calls in this order `MoulaliStation.Apply`, `NewTracks.Add`, `UpTracks.Add`, `OuterTracks.Add`, then adds the extra block signals. Then `SecunderabadSketchStation.Apply` (rebuilds the Secunderabad throat from the sketch and removes the old yard and SC limit), `YardExtension`, `CharlapalliYard`, the limits, then in `Scenario`: `AddYardLinks` (splits edge `d1` 120 m after D900), `AddYardLadders`, diamonds, `TrackGraph.Build`.
- The right place to add the Malkajgiri line is a new `Scripts/Core/MalkajgiriLine.cs` (same style as `OuterTracks.cs`: `Enabled` flag, everything in try/catch, ALL-OR-NOTHING, prints "added" / "not added"), called from `ExtraSignals.Add` right after `OuterTracks.Add`. Use `RouteCentre` (in `NewTracks.cs`) to place nodes by distance `s` along the Down main and lateral offset `lat` (negative = left).
- The first edge out of a node is MAIN. Every new switch must default to MAIN. Edges: `dir` "D" or "U", `turnout` "L"/"R" for a diverging track, `gradientPermil` by hand.
- Loops with crossovers at both ends normally come from a `LimitSpec` (see `LimitBuilder`), which makes the reverse twins, four crossovers between the Down and Up mains and the signals. In this layout the loop sits BETWEEN the two mains, so the generated Down-main to Up-main crossovers would cut across it. Needs a hand-made solution (own crossover edges and signals, or loop-only limit).

## What is already occupying the corridor (lat = metres right of the Down main, s = metres along the Down main from D0)
- Down main lat 0, Up main lat +4.5. D900 at s=2250, D1200 at s=2987, D2500 at s=6147, D2600 at s=6397. Km 5 (stabling buffer stops) at s=5765.
- LEFT side: L3 loop -8.5, L4 -20, L5 -26.5 (all from D1200 to D2500), outer loop -31.3, outer siding -35.8 (dead end km 4.5). Left side before D1200 (s < 2987) is free.
- RIGHT side: UL3 loop +13 (leaves the Up main at U2500, merges at NU_M near z=-2400, s about 2400-2550), UL4 siding +20, outer loop +27, outer siding +31.5.
- Secunderabad end: ten parallel platform tracks x=-2.25..61.85, mains P3/P4 join D900/U900 by S-curves `sk_down_link` / `sk_up_link` at z=-2250.
- Moula Ali end: rebuilt by `MoulaliStation.cs` (NOT read yet) - Down loop `dl_one` from D2600, Up loop `ul_one` at U3800/U2600, station at d7 offset 1275 (Down) / u10 offset 2335 (Up).

## Open problems (decide before coding)
1. Up-line flyover at the Secunderabad end: the ground on the right of the Up main is free only between U900 (s=2250) and the UL3 merge (s about 2400). A ramp down to ground there is only about 150 m, but 8.3 m of clearance needs 330 m at 25 permil. Either the Up line passes over the UL3 merge (low clearance) or the ramp is built over the left side and the Up line joins the Up main from the right by a short, steep section, or UL3's merge is moved.
2. Down line junction: leave D900 (a new switch next to the `sk_down_link` merge) or split `d1` before D1200 (AddYardLinks splits d1 later; keep `d1` as the first piece and keep its length above 240 m).
3. Moula Ali end: read `MoulaliStation.cs` and decide where both lines join; the Up line needs the second flyover.
4. Clearance: deck bottom must be above the overhead wire (pantograph rises 6.32 m): track height about 8.3 m over the mains.
5. Loop crossovers between the mains and the loop (see above), guard signals, station stop marks for Malkajgiri on both platform tracks.
6. Cars pitch on ramps, `Gradient` values, mast / signal heights on raised track.

## Suggested build order
1. Down line only, flat, with the Malkajgiri platform tracks and loop, rejoining before Moula Ali (tests the junction and the station).
2. Up line and the Secunderabad flyover (uses the raised-track code).
3. Moula Ali flyover and join.
4. Scenery (town, factory with smoke, military compound with fences, embankments, trees).
Each step is its own version: bump `VERSION.txt`, `Updater.cs`, `export_presets.cfg`, `CHANGES.txt`; check the current version on GitHub main before and after every push.
