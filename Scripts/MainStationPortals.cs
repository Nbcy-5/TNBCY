using Godot;
using System.Collections.Generic;

namespace TNBCY
{
    // v5.155: large portal gantries over every track of Moula Ali and Charlapalli (the same kind as Secunderabad's, see MainSecPortals.cs).
    //  - Before this the platform lines of Moula Ali and Charlapalli had the ordinary single masts, 3.7 m beside each track, and on the platform side those masts stood ON the platforms.
    //  - Moula Ali: portals every 75 m from the rail end of the Down tail (start throat) to the end throat at D3800, so every track in between is covered: the Down and Up platform lines,
    //    both skip lines, the two tails and the yard lead. The two masts stand just outside the platform walls (x = MlyMastL / MlyMastR), 52 m apart, so no pole stands on a platform,
    //    on a track or between tracks. The girder is deeper and stronger than Secunderabad's because of the long span. No portal within 20 m of a foot over bridge or 15 m of the water tank.
    //  - Charlapalli: portals every 75 m over all six tracks of the station (D5000 - D6200), masts 3 m outside the outermost track.
    //  - Inside these zones the single masts are left out (RTInPortalZone, MainSecPortals.cs); the wires are unchanged (they are built per track edge as before).
    //  - Everything is inside try / catch: a fault here leaves the single masts out but never stops the game.
    public partial class Main
    {
        const float MlyOheZ0 = -9400f, MlyOheZ1 = -6280f, MlyOheX0 = -273f, MlyOheX1 = -217f;       // Moula Ali area (no single masts inside)
        const float MlyMastL = -270.6f, MlyMastR = -218.9f;                                          // portal masts: just outside the two platform walls (-268.5 and -221.2)
        const float ChzOheZ0 = -15370f, ChzOheZ1 = -12355f, ChzOheX0 = -146f, ChzOheX1 = -92f;       // Charlapalli area (D5000 - D6200, all six tracks)
        const float StationPortalStep = 75f;
        bool stationPortalsDone;

        // true inside the Moula Ali and Charlapalli areas
        static bool RTInStationOhe(Vector3 p)
        {
            if (MoulaliStation.Applied && p.Z > MlyOheZ0 && p.Z < MlyOheZ1 && p.X > MlyOheX0 && p.X < MlyOheX1) return true;
            return p.Z > ChzOheZ0 && p.Z < ChzOheZ1 && p.X > ChzOheX0 && p.X < ChzOheX1;
        }

        void RTStationPortals()
        {
            if (stationPortalsDone) return;
            stationPortalsDone = true;
            int made = 0;
            try
            {
                var sigZ = new List<float>();
                foreach (var sg in sc.Graph.Signals)
                {
                    var sp = sg.Edge.PosAt(sg.Offset);
                    if (RTInStationOhe(sp)) sigZ.Add(sp.Z);
                }
                if (MoulaliStation.Applied)
                {
                    float zb = (MlyZ0 + MlyZ1) * .5f;
                    var avoid = new List<Vector2> { new Vector2(zb, 20f), new Vector2(zb + 170f, 20f), new Vector2(-7735f, 15f) };      // the two foot over bridges (with their stair roofs) and the water tank
                    made += RTZonePortals(MlyOheZ1 - 12f, MlyOheZ0 + 8f, MlyOheX0, MlyOheX1, MlyMastL, MlyMastR, avoid, sigZ);
                }
                made += RTZonePortals(ChzOheZ1 - 25f, ChzOheZ0 + 15f, ChzOheX0, ChzOheX1, float.NaN, float.NaN, new List<Vector2>(), sigZ);
                GD.Print("Station portals built (Moula Ali, Charlapalli): " + made);
            }
            catch (System.Exception ex) { GD.PrintErr("Station portals failed: " + ex.Message); }
        }

        // portals from zFrom down to zTo (z falls towards Ghatkesar); avoid = (z, half length) windows without a portal
        int RTZonePortals(float zFrom, float zTo, float xMin, float xMax, float mastL, float mastR, List<Vector2> avoid, List<float> sigZ)
        {
            int made = 0;
            for (float zc = zFrom; zc > zTo; zc -= StationPortalStep)
            {
                bool ok = false;
                for (int tryI = 0; tryI < 7 && !ok; tryI++)
                {
                    float z0 = zc + ((tryI + 1) / 2) * 6f * (tryI % 2 == 1 ? 1f : -1f);
                    ok = z0 < zFrom + 5f && z0 > zTo - 5f;
                    if (ok) foreach (var a in avoid) if (Mathf.Abs(z0 - a.X) < a.Y) { ok = false; break; }
                    if (ok) foreach (var sz in sigZ) if (Mathf.Abs(sz - z0) < 7f) { ok = false; break; }
                    if (ok)
                    {
                        int n = RTZonePortal(z0, xMin, xMax, mastL, mastR);
                        if (n > 0) made += n; else ok = false;      // a mast would stand in a track here: try a few metres further
                    }
                }
            }
            return made;
        }

        // One portal over all tracks that cross the line z = z0 inside the zone. Fixed masts (mastL / mastR) or masts 3 m outside the outermost track (NaN).
        int RTZonePortal(float z0, float xMin, float xMax, float mastL, float mastR)
        {
            bool fixedMasts = !float.IsNaN(mastL);
            var tr = new List<PortalTrack>();
            foreach (var e in sc.Graph.Edges.Values)
            {
                if (e.Virtual || e.Pts.Count < 2 || e.Cum.Count != e.Pts.Count) continue;
                float s;
                if (!RTPortalCross(e, z0, out s)) continue;
                Vector3 p = e.PosAt(s);
                if (Mathf.Abs(e.DirAt(s).Z) < .8f) continue;
                if (fixedMasts ? (p.X < mastL + 2.5f || p.X > mastR - 2.5f) : (p.X < xMin || p.X > xMax)) continue;
                tr.Add(new PortalTrack { E = e, S = s, X = p.X });
            }
            if (tr.Count == 0) return 0;
            tr.Sort((a, b) => a.X.CompareTo(b.X));
            for (int i = tr.Count - 1; i > 0; i--) if (tr[i].X - tr[i - 1].X < .3f) tr.RemoveAt(i);      // two edges that meet at a joint: one set of hangers
            float xl = fixedMasts ? mastL : tr[0].X - PortalMastOff, xr = fixedMasts ? mastR : tr[tr.Count - 1].X + PortalMastOff;
            if (RTPortalClear(xl, z0) < 2.2f || RTPortalClear(xr, z0) < 2.2f) return 0;      // never a pole in a track
            float cx = (xl + xr) * .5f, hl = (xr - xl) * .5f;
            bool big = hl > 16f;                                                             // wide span: deeper girder, heavier masts
            float yb = big ? 8.5f : 8.1f, yt = big ? 9.7f : 8.9f, zp = big ? .42f : .28f, mastH = big ? 10.8f : 9.6f, mw = big ? .44f : .3f, bay = big ? 2.6f : 1.5f;
            var mesh = BuildMesh(st =>
            {
                Color steel = new Color(.58f, .60f, .62f), gal = new Color(.70f, .72f, .74f), conc = new Color(.60f, .59f, .56f), ins = new Color(.42f, .27f, .18f), dark = new Color(.12f, .12f, .13f);
                for (int m = 0; m < 2; m++)
                {
                    float mx = m == 0 ? -hl : hl;
                    AddBoxC(st, new Vector3(mx, .25f, 0f), new Vector3(mw + .6f, .6f, mw + .6f), conc);                         // foundation
                    AddBoxC(st, new Vector3(mx, mastH * .5f, -mw * .47f), new Vector3(mw, mastH, .034f), steel);                  // I-section flanges
                    AddBoxC(st, new Vector3(mx, mastH * .5f, mw * .47f), new Vector3(mw, mastH, .034f), steel);
                    AddBoxC(st, new Vector3(mx, mastH * .5f, 0f), new Vector3(.034f, mastH, mw), steel);                          // web
                    AddBoxC(st, new Vector3(mx, mastH + .05f, 0f), new Vector3(mw + .06f, .08f, mw + .06f), dark);                // top cap
                    for (float by = 1.6f; by < mastH - .5f; by += 2f) AddBoxC(st, new Vector3(mx, by, 0f), new Vector3(mw + .04f, .03f, mw + .04f), dark);
                    AddBoxC(st, new Vector3(mx, (yb + yt) * .5f, 0f), new Vector3(mw + .2f, yt - yb + .3f, zp * 2f + .3f), dark);  // girder seat
                }
                int nb = Mathf.Max(2, Mathf.CeilToInt(2f * hl / bay)); float dx = 2f * hl / nb;
                for (int pl = -1; pl <= 1; pl += 2)
                {
                    float z = pl * zp;
                    RTBar(st, new Vector3(-hl, yb, z), new Vector3(hl, yb, z), big ? .16f : .12f, gal);                          // bottom chord
                    RTBar(st, new Vector3(-hl, yt, z), new Vector3(hl, yt, z), big ? .16f : .12f, gal);                          // top chord
                    for (int k = 0; k <= nb; k++)
                    {
                        float x = -hl + k * dx;
                        RTBar(st, new Vector3(x, yb, z), new Vector3(x, yt, z), .07f, steel);
                        if (k < nb)
                        {
                            if ((k & 1) == 0) RTBar(st, new Vector3(x, yb, z), new Vector3(x + dx, yt, z), .07f, steel);
                            else RTBar(st, new Vector3(x, yt, z), new Vector3(x + dx, yb, z), .07f, steel);
                        }
                    }
                }
                for (int k = 0; k <= nb; k++)
                {
                    float x = -hl + k * dx;
                    RTBar(st, new Vector3(x, yt, -zp), new Vector3(x, yt, zp), .05f, steel);
                    if ((k & 1) == 0) RTBar(st, new Vector3(x, yb, -zp), new Vector3(x, yb, zp), .05f, steel);
                }
                for (int t = 0; t < tr.Count; t++)
                {
                    var pt = tr[t];
                    float hx = pt.X - cx;
                    float mh = RTMessH(pt.E, pt.S);
                    float stg = RTStagger(pt.E, pt.S);
                    float kx = hx + Right(pt.E.DirAt(pt.S)).X * stg;
                    RTBar(st, new Vector3(hx, yb, -zp), new Vector3(hx, yb, zp), .05f, steel);                                  // tie under the girder where the hanger hangs
                    RTBar(st, new Vector3(hx, yb, 0f), new Vector3(hx, 7.95f, 0f), .05f, steel);                                // hanger from the girder
                    for (int q = 0; q < 4; q++) AddBoxC(st, new Vector3(hx, 7.9f - q * .06f, 0f), new Vector3(.15f, .035f, .15f), ins);
                    RTBar(st, new Vector3(hx, 7.62f, 0f), new Vector3(hx, mh, 0f), .03f, steel);                               // down to the messenger wire
                    AddBoxC(st, new Vector3(hx, mh, 0f), new Vector3(.08f, .06f, .08f), dark);
                    RTBar(st, new Vector3(hx, mh, 0f), new Vector3(hx, 6.4f, 0f), .035f, steel);                               // drop tube
                    RTBar(st, new Vector3(hx - .8f, 6.4f, 0f), new Vector3(kx, OheContact + .04f, 0f), .045f, gal);            // registration arm
                    AddBoxC(st, new Vector3(kx, OheContact, 0f), new Vector3(.07f, .07f, .07f), dark);
                }
            });
            var inst = new MeshInstance3D { Mesh = mesh, MaterialOverride = rtMatMast, Position = new Vector3(cx, 0f, z0) };
            AddChild(inst); Far(inst, 900f);
            return 1;
        }
    }
}
