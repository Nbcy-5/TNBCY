using Godot;
using System.Collections.Generic;

namespace TNBCY
{
    // v5.179 / APK 223: a railway flyover for the Malkajgiri line.
    //  It carries a Down and an Up track (4.5 m apart) from km 3.0 (south of the mains) to km 3.3 (north of the mains) and crosses OVER the Down and Up mains.
    //  Measured along the mains it covers 300 m (RfoKm0 .. RfoKm1); the start is RfoSide metres south of the mains and the end RfoSide metres north of them, so it heads north-east.
    //  Over all the tracks a steel truss span (its pillars stand 11.5 m outside the outermost track), on both sides a concrete viaduct on round flared pillars every 30 m.
    //  The deck is level, its underside RfoUnder (9.5 m) above the rails, clear of the 25 kV messenger wire (7.15 m).
    //  Geography: the route Secunderabad -> Ghatkesar runs along -Z = east, so +X is south (see MainCompass.cs).
    // v5.180: when the Malkajgiri line exists (MalkajgiriLine.Ready) the tracks on the flyover are real raised edges (mk_d_run, mk_u_run); the game builds their rails, ballast and deck (MainMalkajgiri.cs),
    //  so this file then builds only the truss, the pillars and the cross beams, on the exact axis of the tracks (MalkajgiriLine.FlyA / FlyB). Without the line it builds the whole scenery as in 5.179 (deck, rails, abutment walls).
    // SCENERY RULES (SCENERY_RULES.txt): every pillar goes through ScnBetweenTracks, keeps clear of level crossings, the foot-over-bridge, platforms and building zones. A pillar that fails a rule is left out (the deck spans the gap).
    // Started by RfoTick (called from CompassUpdate, MainCompass.cs) once the metro flyover step (MainMetroFlyover.cs) has run. Every step is inside try / catch, so a fault leaves the old scene as it was.
    public partial class Main
    {
        bool rfoDone; object rfoGraph;
        string rfoNote = "not run";
        readonly List<Node> rfoNodes = new List<Node>();
        const float RfoKm0 = 3000f, RfoKm1 = 3300f, RfoSide = 90f, RfoUnder = 9.5f;

        internal void RfoTick()
        {
            if (sc == null || sc.Graph == null) return;
            if (rfoDone && !ReferenceEquals(rfoGraph, sc.Graph)) RfoClear();
            if (rfoDone) return;
            if (!mfoDone || !ReferenceEquals(mfoGraph, sc.Graph)) return;      // wait until the walls, the embankment and the metro flyover step have run
            rfoDone = true; rfoGraph = sc.Graph;
            try { RfoBuild(); } catch (System.Exception ex) { GD.PrintErr("Rail flyover: " + ex.Message); rfoNote = "ERROR " + ex.Message; }
        }

        void RfoClear()
        {
            foreach (var n in rfoNodes) if (n != null && GodotObject.IsInstanceValid(n)) n.QueueFree();
            rfoNodes.Clear(); rfoNote = "not run"; rfoDone = false; rfoGraph = null;
        }

        bool RfoPierOk(Vector3 q, Vector3 away, Vector3 d, List<Vector3> xings)
        {
            q.Y = 0f;
            if (ScnBetweenTracks(q, away, d, 60f)) return false;
            if (BushNear(xings, q, 16f)) return false;
            if (PfFobZone(q)) return false;
            if (HrdInZone(q, 6f)) return false;
            foreach (var f in fxPlat) { float ex = f.X - q.X, ez = f.Z - q.Z; if (ex * ex + ez * ez < 20f) return false; }
            return true;
        }

        // pillar foot (local y, 0 = rail level): the ground under it, a little below
        float RfoBase(Vector3 q, float railY) { return Mathf.Clamp(-EmbDepthAt(q) - railY - 1.5f, -14f, 2f); }

        void RfoBuild()
        {
            var rc = new RouteCentre(sc.Graph);
            float s0 = EmbDatum + RfoKm0, s1 = EmbDatum + RfoKm1, sm = (s0 + s1) * .5f;
            if (s0 < 40f || s1 > rc.Total - 40f) { rfoNote = "route too short for km 3.0 to 3.3"; GD.Print("Rail flyover: " + rfoNote); return; }
            rc.At(s0, out Vector3 p0, out Vector3 d0); rc.At(s1, out Vector3 p1, out Vector3 d1); rc.At(sm, out Vector3 pm, out Vector3 dm);
            float railY = pm.Y;
            p0.Y = 0f; p1.Y = 0f; pm.Y = 0f; d0.Y = 0f; d1.Y = 0f; dm.Y = 0f;
            if (d0.LengthSquared() < 1e-6f || d1.LengthSquared() < 1e-6f || dm.LengthSquared() < 1e-6f) { rfoNote = "no direction of the route at km 3"; return; }
            d0 = d0.Normalized(); d1 = d1.Normalized(); dm = dm.Normalized();
            Vector3 r0 = Right(d0), r1 = Right(d1), rm = Right(dm);
            float sg = rm.X >= 0f ? 1f : -1f;                     // +X is south: sg * Right points south
            Vector3 A = p0 + r0 * sg * RfoSide, B = p1 - r1 * sg * RfoSide;
            bool real = MalkajgiriLine.Ready;
            if (real) { A = MalkajgiriLine.FlyA; B = MalkajgiriLine.FlyB; }      // the exact axis of the real tracks
            Vector3 ab = B - A; ab.Y = 0f; float len = ab.Length();
            if (len < 100f) { rfoNote = "flyover too short"; return; }
            Vector3 a = ab / len;

            // the tracks under the crossing: extent across the route at km 3.15, as lateral offsets towards the south
            float e0, e1; ScnExtent(pm, dm, rm, out e0, out e1);
            float m0 = sg > 0f ? e0 : -e1, m1 = sg > 0f ? e1 : -e0;
            float cmax = m1 + 11.5f, cmin = m0 - 11.5f;           // truss pillars 11.5 m outside the outermost tracks
            float ta = (RfoSide - cmax) * len / (2f * RfoSide), tb = (RfoSide - cmin) * len / (2f * RfoSide);
            if (ta < 20f || tb > len - 20f || tb - ta < 20f) { rfoNote = "crossing does not fit (truss " + (int)ta + " to " + (int)tb + " of " + (int)len + " m)"; GD.Print("Rail flyover: " + rfoNote); return; }

            var xings = BushCrossings();
            var piers = new List<Vector2>(); int refused = 0;
            var cand = new List<float>(); cand.Add(ta); cand.Add(tb);
            for (float t = ta - 30f; t > 12f; t -= 30f) cand.Add(t);
            for (float t = tb + 30f; t < len - 12f; t += 30f) cand.Add(t);
            foreach (float t in cand)
            {
                Vector3 q = A + a * t; bool south = t < (ta + tb) * .5f;
                Vector3 away = south ? r0 * sg : -r0 * sg;
                if (!RfoPierOk(q, away, dm, xings)) { refused++; continue; }
                piers.Add(new Vector2(t, RfoBase(q, railY)));
            }

            Vector3 xv = Vector3.Up.Cross(a).Normalized();
            var root = new Node3D(); AddChild(root); rfoNodes.Add(root);
            root.Transform = new Transform3D(new Basis(xv, Vector3.Up, a), new Vector3(A.X, railY, A.Z));
            var mi = new MeshInstance3D { Mesh = RfoMesh(len, ta, tb, piers, RfoBase(A, railY), RfoBase(B, railY), !real), VisibilityRangeEnd = 1300f };
            root.AddChild(mi);

            // building zones: trees, bushes and houses keep away from the footprint
            Vector3 mid = (A + B) * .5f;
            hrdZones.Add(new HrdZone { C = mid, Along = a, Away = xv, HA = len * .5f + 2f, A0 = -6.5f, A1 = 6.5f });
            hrdSeen.Clear();
            try { RefreshVisibilityAnchors(); } catch (System.Exception ex) { GD.PrintErr("Rail flyover anchors: " + ex.Message); }

            rfoNote = (real ? "truss and pillars for the real tracks, " : "scenery only, ") + "km 3.0 to 3.3, " + (int)len + " m long, steel truss " + (int)(tb - ta) + " m, " + piers.Count + " pillars" + (refused > 0 ? " (" + refused + " pillars left out by the scenery rules)" : "");
            GD.Print("Rail flyover: " + rfoNote);
        }

        // ------------------------------------------------------------------ the mesh (local: x across the bridge, y up with 0 = rail level of the mains, z along the bridge from the south end)
        // full = false: the real tracks bring their own deck, rails and ballast, so only the pillars and the truss are built
        static ArrayMesh RfoMesh(float len, float ta, float tb, List<Vector2> piers, float baseA, float baseB, bool full)
        {
            var k = new LmkKit();
            Material conc = LmkFlat(new Color(.66f, .65f, .62f), .9f), concD = LmkFlat(new Color(.52f, .51f, .49f), .9f),
                steel = LmkFlat(new Color(.50f, .56f, .62f), .6f), steelD = LmkFlat(new Color(.28f, .31f, .35f), .6f),
                bed = LmkFlat(new Color(.36f, .35f, .34f), .95f), slp = LmkFlat(new Color(.30f, .28f, .26f), .9f), rail = LmkFlat(new Color(.62f, .60f, .57f), .5f);
            const float yU = RfoUnder, gd = 1.2f, W = 10.4f, TH = 5.0f;
            float yD = yU + gd, yTop = yD + TH;

            if (full)
            {
                // deck, ballast, sleepers, rails (Down and Up track 4.5 m apart), parapet walls
                k.Box(conc, 0f, yU, len * .5f, W, gd, len);
                k.Box(bed, 0f, yD, len * .5f, 8.2f, .35f, len);
                for (float z = .5f; z < len - .3f; z += .8f)
                    for (int tr = -1; tr <= 1; tr += 2) k.Box(slp, tr * 2.25f, yD + .35f, z, 2.6f, .2f, .26f);
                for (int tr = -1; tr <= 1; tr += 2)
                    for (int rl = -1; rl <= 1; rl += 2) k.Box(rail, tr * 2.25f + rl * .72f, yD + .55f, len * .5f, .07f, .17f, len);
                for (int sd = -1; sd <= 1; sd += 2) k.Box(conc, sd * (W * .5f - .15f), yD, len * .5f, .3f, 1.0f, len);

                // abutment walls at both ends
                k.Box(concD, 0f, baseA, 1.2f, W + .4f, yD - baseA, 2.4f);
                k.Box(concD, 0f, baseB, len - 1.2f, W + .4f, yD - baseB, 2.4f);
            }

            // round pillars flared to a hammer head under the deck
            foreach (var pv in piers)
            {
                const float fl = 2.2f, cap = 1.0f;
                float tz = pv.X, by = pv.Y, sh = yU - cap - fl - by;
                k.Pipe(conc, 0f, by, tz, 1.25f, 1.0f, sh, 16);
                k.Pipe(conc, 0f, by + sh, tz, 1.0f, 2.0f, fl, 16);
                k.Box(conc, 0f, yU - cap, tz, 7.4f, cap, 4.2f);
            }

            // steel truss span over all the tracks: two side trusses with chords, posts and diagonals, cross beams on top
            float S = tb - ta;
            int N = Mathf.Max(4, Mathf.RoundToInt(S / 6f));
            float pw = S / N, dl = Mathf.Sqrt(pw * pw + TH * TH), da = Mathf.Atan2(TH, pw);
            for (int sd = -1; sd <= 1; sd += 2)
            {
                float xc = sd * 4.55f;
                k.Box(steel, xc, yU, ta + S * .5f, .5f, gd, S);
                k.Box(steel, xc, yTop, ta + S * .5f, .5f, .5f, S);
                for (int i = 0; i <= N; i++)
                {
                    float pz = ta + i * pw;
                    k.Box(steel, xc, yD, pz, .35f, TH, (i == 0 || i == N) ? .5f : .35f);
                    if (i == N) continue;
                    k.BoxR(steel, new Vector3(xc, yD + TH * .5f, pz + pw * .5f), new Basis(Vector3.Right, (i % 2 == 0 ? 1f : -1f) * da), .26f, .26f, dl);
                }
            }
            for (int i = 0; i <= N; i++) k.Box(steelD, 0f, yTop, ta + i * pw, 9.4f, .4f, .3f);

            return k.Done();
        }
    }
}
