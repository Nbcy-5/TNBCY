using Godot;
using System.Collections.Generic;

namespace TNBCY
{
    // v5.175 / APK 219: a metro flyover over the railway at km 0 (EmbDatum) of Secunderabad, for scenery only (the metro does not run on rails of the game).
    //  The metro line crosses the railway at a right angle, high above the wires (deck underside 12.5 m, the 25 kV messenger wire is at 7.15 m, the foot-over-bridge roof at about 10.2 m):
    //   - in the middle a steel truss span over ALL the tracks (it starts and ends 11.5 m outside the outermost track, so the pillars stand clear of the platforms),
    //   - on the left side (the side of -Right of the line) a viaduct on a flared pillar leads to an elevated metro station: curved roof, concourse with a name board, two stair flights, columns,
    //   - on the right side the viaduct goes on on flared pillars (shape of the metro pillar in the reference photo: round shaft, widening to a hammer head).
    //  Everything is boxes, pipes and balls of one mesh (LmkKit of MainSecLandmarks.cs); the mesh is built in a local frame (x = across the railway, y up, z = along the railway) and placed once.
    // v5.180 / APK 224:
    //   - the viaduct is 100 m longer on BOTH sides (left: 84 m -> 184 m beyond the steel span, right: 102 m -> 202 m), with more pillars and an end wall at each end;
    //   - the metro train is no longer standing on the span: a 3-car metro train MOVES over the viaduct (both tracks, either way) and appears at random:
    //       * when a train of the game (yours or the computer's) comes near the flyover (within 450 m) it may cross the span at the moment that train goes under it;
    //       * now and then, when the camera is near, one crosses on its own.
    //     It enters at one end of the viaduct, runs over the span and leaves at the other end (MfoOnFrame, every frame; not while the game is paused).
    // SCENERY RULES (SCENERY_RULES.txt): every pillar goes through ScnBetweenTracks (never between tracks), keeps clear of level crossings, the foot-over-bridge, platforms and building zones.
    //  The spot is searched from km 0 up to 240 m either way along the line. If no spot passes all the rules, a second round keeps only the extent of the tracks (the status line says so).
    // Started by BushAuto (MfoTick, twice a second) once the walls, fences and the embankment have run. Every step is inside try / catch, so a fault leaves the old scene as it was.
    // The result is shown in the scenery status line (MainScnStatus.cs, mfoNote).
    public partial class Main
    {
        bool mfoDone; object mfoGraph; int mfoWait, mfoIdle;
        string mfoNote = "not run";
        readonly int[] mfoWhy = new int[6];
        static readonly string[] mfoWhyNames = { "between tracks", "crossing", "foot-over-bridge", "building", "platform", "too wide" };
        readonly List<Node> mfoNodes = new List<Node>();

        // the moving metro train (v5.180)
        const float MfoLeftExt = 184f, MfoRightExt = 202f, MfoTrainHalf = 28.5f, MfoTrainY = 14.04f, MfoTrackZ = 1.8f;      // viaduct reach beyond the steel span, half length of the train, height of its floor, track offset
        bool mfoFrameArmed, mfoRun; int mfoDir; float mfoPos, mfoVel, mfoEval, mfoCool = 12f, mfoTrainZ; ulong mfoLastMs;
        Node3D mfoRoot, mfoTrain; Vector3 mfoPc; float mfoX0, mfoX1, mfoXc;
        readonly RandomNumberGenerator mfoRng = new RandomNumberGenerator();

        internal void MfoTick()
        {
            if (sc == null || sc.Graph == null) return;
            if (mfoDone && !ReferenceEquals(mfoGraph, sc.Graph)) { MfoClear(); }
            if (mfoDone) return;
            bool ready = secDone && sbmEdgeId == "d0" && bwlBuilt && bwlPlanted && soDone && sfDone && (embReady || embGiveUp);
            if (!ready) { if (++mfoIdle < 240) { mfoWait = 0; return; } }      // wait for the walls and the embankment, but never for ever (2 minutes)
            if (++mfoWait < 8) return;
            mfoDone = true; mfoGraph = sc.Graph;
            try { MfoBuild(); } catch (System.Exception ex) { GD.PrintErr("Metro flyover: " + ex.Message); mfoNote = "ERROR " + ex.Message; }
        }

        void MfoClear()
        {
            foreach (var n in mfoNodes) if (n != null && GodotObject.IsInstanceValid(n)) n.QueueFree();
            mfoNodes.Clear(); mfoNote = "not run"; mfoDone = false; mfoGraph = null; mfoWait = 0; mfoIdle = 0;
            mfoRoot = null; mfoTrain = null; mfoRun = false; mfoCool = 12f;
        }

        bool MfoNo(int why) { mfoWhy[why]++; return false; }

        // every pillar of the flyover (local x across the railway, local z = 0) must pass the scenery rules
        bool MfoSiteOk(Vector3 p, Vector3 d, Vector3 r, float xa, float xb, List<Vector3> xings)
        {
            float[] xs = { xa, xa - 28f, xa - 42f, xa - 56f, xa - 70f, xa - 84f, xa - 109f, xa - 134f, xa - 159f, xa - 184f,
                           xb, xb + 30f, xb + 60f, xb + 90f, xb + 120f, xb + 150f, xb + 180f, xb + 202f };
            foreach (float px in xs)
            {
                Vector3 q = p + r * px; q.Y = 0f;
                Vector3 away = px < 0f ? -r : r;
                if (ScnBetweenTracks(q, away, d, 60f)) return MfoNo(0);
                if (BushNear(xings, q, 16f)) return MfoNo(1);
                if (PfFobZone(q)) return MfoNo(2);
                if (HrdInZone(q, 6f)) return MfoNo(3);
                foreach (var f in fxPlat) { float ex = f.X - q.X, ez = f.Z - q.Z; if (ex * ex + ez * ez < 20f) return MfoNo(4); }
            }
            return true;
        }

        void MfoBuild()
        {
            for (int i = 0; i < mfoWhy.Length; i++) mfoWhy[i] = 0;
            var rc = new RouteCentre(sc.Graph);
            var xings = BushCrossings();
            bool found = false, relaxed = false;
            Vector3 pc = Vector3.Zero, dc = Vector3.Forward, rv = Vector3.Right; float xa = 0f, xb = 0f, sFound = 0f;
            for (int pass = 0; pass < 2 && !found; pass++)
                for (int oi = 0; oi <= 20 && !found; oi++)
                    for (int sg = -1; sg <= 1 && !found; sg += 2)
                    {
                        if (oi == 0 && sg == -1) continue;
                        float s = EmbDatum + sg * oi * 12f;
                        if (s < 40f || s > rc.Total - 40f) continue;
                        rc.At(s, out Vector3 p, out Vector3 d); p.Y = 0f; d.Y = 0f;
                        if (d.LengthSquared() < 1e-6f) continue;
                        d = d.Normalized(); Vector3 r = Right(d);
                        float lmin = 0f, lmax = 0f;
                        for (int j = -1; j <= 1; j++)
                        {
                            rc.At(s + j * 6f, out Vector3 pj, out Vector3 dj); pj.Y = 0f; dj.Y = 0f;
                            if (dj.LengthSquared() < 1e-6f) continue;
                            dj = dj.Normalized();
                            float e0, e1; ScnExtent(pj, dj, Right(dj), out e0, out e1);
                            float sh = (pj.X - p.X) * r.X + (pj.Z - p.Z) * r.Z;
                            lmin = Mathf.Min(lmin, e0 + sh); lmax = Mathf.Max(lmax, e1 + sh);
                        }
                        float ya = lmin - 11.5f, yb = lmax + 11.5f;
                        if (yb - ya > 120f) { mfoWhy[5]++; continue; }
                        if (pass == 0 && !MfoSiteOk(p, d, r, ya, yb, xings)) continue;
                        found = true; relaxed = pass == 1; pc = p; dc = d; rv = r; xa = ya; xb = yb; sFound = s;
                    }

            string why = "";
            for (int i = 0; i < mfoWhy.Length; i++) if (mfoWhy[i] > 0) why += (why.Length > 0 ? ", " : "") + mfoWhyNames[i] + " " + mfoWhy[i];
            if (!found) { mfoNote = "no spot found near km 0" + (why.Length > 0 ? " (refused: " + why + ")" : ""); GD.Print("Metro flyover: " + mfoNote); return; }

            float gy = -EmbDepthAt(pc);
            Vector3 xv = rv, zv = rv.Cross(Vector3.Up).Normalized();
            var root = new Node3D(); AddChild(root); mfoNodes.Add(root);
            root.Transform = new Transform3D(new Basis(xv, Vector3.Up, zv), new Vector3(pc.X, gy, pc.Z));
            var mi = new MeshInstance3D { Mesh = MfoMesh(xa, xb), VisibilityRangeEnd = 1300f };
            root.AddChild(mi);
            for (int sd = -1; sd <= 1; sd += 2)
            {
                var lb = new Label3D
                {
                    Text = "SECUNDERABAD METRO", FontSize = 48, PixelSize = .025f, Modulate = new Color(1f, 1f, 1f), OutlineSize = 8, OutlineModulate = new Color(0f, 0f, 0f, 1f),
                    Shaded = false, DoubleSided = false, Position = new Vector3(xa - 56f, 11.2f, sd * 6.12f), VisibilityRangeEnd = 450f
                };
                if (sd < 0) lb.RotationDegrees = new Vector3(0f, 180f, 0f);
                root.AddChild(lb);
            }

            // the moving metro train (v5.180): hidden until it is sent over the viaduct by MfoOnFrame
            mfoTrain = new Node3D { Visible = false };
            root.AddChild(mfoTrain);
            mfoTrain.AddChild(new MeshInstance3D { Mesh = MfoTrainMesh(), VisibilityRangeEnd = 1300f });
            mfoRoot = root; mfoPc = pc; mfoX0 = xa - MfoLeftExt; mfoX1 = xb + MfoRightExt; mfoXc = (xa + xb) * .5f;
            mfoRun = false; mfoCool = 12f; mfoEval = 0f; mfoLastMs = Time.GetTicksMsec();
            mfoRng.Randomize();
            if (!mfoFrameArmed)
            {
                var tree = GetTree();
                if (tree != null) { tree.ProcessFrame += MfoOnFrame; mfoFrameArmed = true; }
            }

            // building zones: trees, bushes and houses keep away from the footprint
            float sMid = (xa + xb) * .5f;
            hrdZones.Add(new HrdZone { C = pc + rv * sMid, Along = rv, Away = dc, HA = (xb - xa) * .5f + 2f, A0 = -6f, A1 = 6f });
            hrdZones.Add(new HrdZone { C = pc + rv * (xa - 56f), Along = rv, Away = dc, HA = 30f, A0 = -7f, A1 = 7f });
            hrdZones.Add(new HrdZone { C = pc + rv * (xb + 51f), Along = rv, Away = dc, HA = 53f, A0 = -6f, A1 = 6f });
            hrdZones.Add(new HrdZone { C = pc + rv * (xa - 134f), Along = rv, Away = dc, HA = 52f, A0 = -6f, A1 = 6f });      // v5.180: the longer left viaduct
            hrdZones.Add(new HrdZone { C = pc + rv * (xb + 153f), Along = rv, Away = dc, HA = 52f, A0 = -6f, A1 = 6f });      // v5.180: the longer right viaduct
            hrdSeen.Clear();
            try { RefreshVisibilityAnchors(); } catch (System.Exception ex) { GD.PrintErr("Metro flyover anchors: " + ex.Message); }

            mfoNote = "placed at km " + KmkFmt((sFound - EmbDatum) / 1000f) + ", steel span " + (int)(xb - xa) + " m, viaduct " + (int)(xb - xa + MfoLeftExt + MfoRightExt) + " m, moving metro" + (relaxed ? " (rules relaxed)" : "") + (why.Length > 0 ? " (refused first: " + why + ")" : "");
            GD.Print("Metro flyover: " + mfoNote);
        }

        // ------------------------------------------------------------------ the moving metro train
        // every frame: moves the train, and decides (twice a second) whether to send one
        void MfoOnFrame()
        {
            if (!GodotObject.IsInstanceValid(this) || !IsInsideTree()) return;
            ulong now = Time.GetTicksMsec();
            float dt = Mathf.Min((now - mfoLastMs) / 1000f, .25f); mfoLastMs = now;
            try
            {
                if (mfoRoot == null || !GodotObject.IsInstanceValid(mfoRoot) || mfoTrain == null || !GodotObject.IsInstanceValid(mfoTrain)) return;
                var tree = GetTree(); if (tree == null || tree.Paused) return;
                if (mfoRun)
                {
                    mfoPos += mfoVel * dt;
                    mfoTrain.Position = new Vector3(mfoPos, MfoTrainY, mfoTrainZ);
                    if ((mfoDir > 0 && mfoPos >= mfoX1 - MfoTrainHalf) || (mfoDir < 0 && mfoPos <= mfoX0 + MfoTrainHalf))
                    {
                        mfoRun = false; mfoTrain.Visible = false;
                        mfoCool = mfoRng.RandfRange(30f, 80f);          // the next one is not sent for a while
                    }
                    return;
                }
                if (mfoCool > 0f) { mfoCool -= dt; return; }
                mfoEval += dt; if (mfoEval < .5f) return;
                mfoEval = 0f;
                if (sc == null || sc.Graph == null || cam == null) return;

                // the nearest train of the game to the flyover
                float bestD = 1e9f, bestV = 0f;
                foreach (var t in sc.ActiveTrains)
                {
                    if (t == null) continue;
                    var e = t.FrontSeg.Edge; if (e == null) continue;
                    Vector3 q = e.PosAt(Mathf.Clamp(t.FrontOffset, 0f, e.Length));
                    float dx = q.X - mfoPc.X, dz = q.Z - mfoPc.Z, d = Mathf.Sqrt(dx * dx + dz * dz);
                    if (d < bestD) { bestD = d; bestV = t.Speed; }
                }
                if (bestD < 450f)
                {
                    if (mfoRng.Randf() < .55f) MfoSend(Mathf.Clamp(bestD / Mathf.Max(bestV, 3f), 4f, 40f));      // it crosses the span when that train is under it
                    else mfoCool = 20f;                                                                         // not this time: try again in 20 seconds
                    return;
                }
                Vector3 cp = cam.GlobalPosition; float cx = cp.X - mfoPc.X, cz = cp.Z - mfoPc.Z;
                if (cx * cx + cz * cz < 900f * 900f && mfoRng.Randf() < .012f) MfoSend(0f);                     // now and then on its own, when the camera is near
            }
            catch (System.Exception ex) { GD.PrintErr("Metro train: " + ex.Message); mfoRun = false; mfoCool = 60f; }
        }

        // sends one train over the viaduct from a random end. syncT > 0: it is timed to reach the middle of the span after about that many seconds (as far as its speed allows)
        void MfoSend(float syncT)
        {
            mfoDir = mfoRng.Randf() < .5f ? 1 : -1;
            float start = mfoDir > 0 ? mfoX0 + MfoTrainHalf : mfoX1 - MfoTrainHalf;
            float dist = Mathf.Abs(mfoXc - start);
            float speed = syncT > 0f ? Mathf.Clamp(dist / syncT, 9f, 24f) : mfoRng.RandfRange(13f, 19f);
            mfoPos = start; mfoVel = speed * mfoDir; mfoTrainZ = mfoDir > 0 ? MfoTrackZ : -MfoTrackZ;       // one track each way
            mfoTrain.Position = new Vector3(mfoPos, MfoTrainY, mfoTrainZ);
            mfoTrain.Visible = true; mfoRun = true;
        }

        // ------------------------------------------------------------------ the mesh (local: x across the railway, +x = right of the line, y up, z along the railway)
        // a 3-car metro train centred on x = 0, z = 0, floor at y = 0 (it looks the same from both ends, so it runs either way)
        static ArrayMesh MfoTrainMesh()
        {
            var k = new LmkKit();
            Material white = LmkFlat(new Color(.93f, .94f, .95f), .5f), blue = LmkFlat(new Color(.12f, .33f, .62f), .5f), glass = LmkFlat(new Color(.10f, .16f, .22f), .3f),
                concD = LmkFlat(new Color(.52f, .51f, .49f), .9f), door = LmkFlat(new Color(.72f, .76f, .80f), .5f), lamp = LmkFlat(new Color(.98f, .93f, .70f), .4f);
            const int nc = 3;
            float tot = nc * 18.6f + (nc - 1) * .4f;
            for (int i = 0; i < nc; i++)
            {
                float cx = -tot * .5f + 9.3f + i * 19.0f;
                k.Box(white, cx, 0f, 0f, 18.6f, 3.5f, 2.9f);
                k.Box(blue, cx, .5f, 0f, 18.62f, .8f, 2.94f);
                k.Box(glass, cx, 1.55f, 0f, 15.6f, 1.0f, 2.95f);
                k.Box(concD, cx, 3.5f, 0f, 17.6f, .22f, 2.2f);
                for (int sd = -1; sd <= 1; sd += 2)
                    foreach (float dx in new[] { -6.5f, -2.2f, 2.2f, 6.5f })
                        k.Box(door, cx + dx, .3f, sd * 1.46f, 1.3f, 2.3f, .06f);
                if (i == 0) { k.Box(glass, cx - 9.31f, 1.3f, 0f, .04f, 1.5f, 2.0f); k.Box(lamp, cx - 9.32f, .55f, -.9f, .04f, .22f, .3f); k.Box(lamp, cx - 9.32f, .55f, .9f, .04f, .22f, .3f); }
                if (i == nc - 1) { k.Box(glass, cx + 9.31f, 1.3f, 0f, .04f, 1.5f, 2.0f); k.Box(lamp, cx + 9.32f, .55f, -.9f, .04f, .22f, .3f); k.Box(lamp, cx + 9.32f, .55f, .9f, .04f, .22f, .3f); }
            }
            return k.Done();
        }

        static ArrayMesh MfoMesh(float xa, float xb)
        {
            var k = new LmkKit();
            Material conc = LmkFlat(new Color(.66f, .65f, .62f), .9f), concD = LmkFlat(new Color(.52f, .51f, .49f), .9f),
                steel = LmkFlat(new Color(.50f, .56f, .62f), .6f), steelD = LmkFlat(new Color(.28f, .31f, .35f), .6f),
                slab = LmkFlat(new Color(.30f, .30f, .31f), .95f), rail = LmkFlat(new Color(.62f, .60f, .57f), .5f),
                glass = LmkFlat(new Color(.10f, .16f, .22f), .3f), beige = LmkFlat(new Color(.85f, .78f, .62f), .9f),
                roofM = LmkFlat(new Color(.90f, .91f, .90f), .5f), yel = LmkFlat(new Color(.90f, .72f, .10f), .8f), blue = LmkFlat(new Color(.12f, .33f, .62f), .5f);
            const float yU = 12.5f, gd = 1.2f, yT = yU + gd, WD = 9.6f, WS = 11.6f;
            float S = xb - xa;

            // deck piece with track slab and rails (two tracks, 3.6 m apart); par = parapet walls on both edges
            void Deck(float d0, float d1, float w, bool par)
            {
                float len = d1 - d0, mid = (d0 + d1) * .5f;
                k.Box(conc, mid, yU, 0f, len, gd, w);
                k.Box(slab, mid, yT, 0f, len, .12f, 7.4f);
                for (int tr = -1; tr <= 1; tr += 2)
                    for (int rl = -1; rl <= 1; rl += 2)
                        k.Box(rail, mid, yT + .12f, tr * 1.8f + rl * .72f, len, .17f, .07f);
                if (par) for (int sd = -1; sd <= 1; sd += 2) k.Box(conc, mid, yT, sd * (w * .5f - .15f), len, 1.0f, .3f);
            }
            // metro pillar: round shaft, flared to a hammer head under the deck
            void Pier(float pxx)
            {
                const float fl = 2.2f, cap = 1.0f;
                float sh = yU - cap - fl;
                k.Pipe(conc, pxx, 0f, 0f, 1.25f, 1.0f, sh, 16);
                k.Pipe(conc, pxx, sh, 0f, 1.0f, 2.0f, fl, 16);
                k.Box(conc, pxx, yU - cap, 0f, 4.2f, cap, 7.2f);
            }

            // decks (v5.180: 100 m longer on both sides)
            Deck(xa - 28f, xa, WD, true);
            Deck(xa, xb, WD, false);
            Deck(xb, xb + MfoRightExt, WD, true);
            Deck(xa - 84f, xa - 28f, WS, false);
            Deck(xa - MfoLeftExt, xa - 84f, WD, true);
            k.Box(concD, xa - MfoLeftExt - .5f, yU, 0f, 1.0f, gd + 2.2f, WD + .4f);          // end walls of the two viaduct ends
            k.Box(concD, xb + MfoRightExt + .5f, yU, 0f, 1.0f, gd + 2.2f, WD + .4f);

            // pillars: the two ends of the steel span, the left viaduct, the right viaduct
            Pier(xa); Pier(xb); Pier(xa - 28f);
            Pier(xb + 30f); Pier(xb + 60f); Pier(xb + 90f); Pier(xb + 120f); Pier(xb + 150f); Pier(xb + 180f); Pier(xb + MfoRightExt);
            Pier(xa - 109f); Pier(xa - 134f); Pier(xa - 159f); Pier(xa - MfoLeftExt);
            foreach (float cx in new[] { xa - 42f, xa - 56f, xa - 70f, xa - 84f })
            {
                for (int sd = -1; sd <= 1; sd += 2) k.Pipe(conc, cx, 0f, sd * 3.3f, .7f, .6f, yU - .9f, 12);
                k.Box(conc, cx, yU - .9f, 0f, 1.6f, .9f, 9.0f);
            }

            // steel truss span: two side trusses with chords, posts and diagonals, cross beams on top
            int N = Mathf.Max(4, Mathf.RoundToInt(S / 6f));
            float pw = S / N; const float TH = 5.0f; float yTop = yT + TH;
            float dl = Mathf.Sqrt(pw * pw + TH * TH), da = Mathf.Atan2(TH, pw);
            for (int sd = -1; sd <= 1; sd += 2)
            {
                float zc = sd * 4.55f;
                k.Box(steel, xa + S * .5f, yU, zc, S, gd, .5f);
                k.Box(steel, xa + S * .5f, yTop, zc, S, .5f, .5f);
                for (int i = 0; i <= N; i++)
                {
                    float px = xa + i * pw;
                    k.Box(steel, px, yT, zc, (i == 0 || i == N) ? .5f : .35f, TH, .35f);
                    if (i == N) continue;
                    k.BoxR(steel, new Vector3(px + pw * .5f, yT + TH * .5f, zc), new Basis(Vector3.Back, (i % 2 == 0 ? 1f : -1f) * da), dl, .26f, .26f);
                }
            }
            for (int i = 0; i <= N; i++) k.Box(steelD, xa + i * pw, yTop, 0f, .3f, .4f, 9.4f);

            // (v5.180: the metro train that stood on the span is gone: a moving one is sent over the viaduct, see MfoOnFrame)

            // elevated station on the left: platforms, curved roof, concourse with name board, stairs
            float xc = xa - 56f, rx0 = xa - 82f, rx1 = xa - 30f, ry = yT + 3.2f;
            for (int sd = -1; sd <= 1; sd += 2)
            {
                k.Box(concD, xc, yT, sd * 4.5f, 56f, .15f, 2.2f);
                k.Box(yel, xc, yT + .15f, sd * 3.5f, 56f, .02f, .45f);
                for (float rp = rx0 + 2f; rp <= rx1; rp += 8f) k.Pipe(steelD, rp, yT, sd * 6.2f, .1f, .1f, 3.3f, 8);
            }
            const int RS = 10;
            for (int i = 0; i < RS; i++)
            {
                float a0 = Mathf.Pi * i / RS, a1 = Mathf.Pi * (i + 1) / RS;
                float rz0 = 6.4f * Mathf.Cos(a0), ry0 = ry + 3.6f * Mathf.Sin(a0), rz1 = 6.4f * Mathf.Cos(a1), ry1 = ry + 3.6f * Mathf.Sin(a1);
                float dz = rz1 - rz0, dy = ry1 - ry0;
                k.BoxR(roofM, new Vector3((rx0 + rx1) * .5f, (ry0 + ry1) * .5f, (rz0 + rz1) * .5f), new Basis(Vector3.Right, Mathf.Atan2(-dy, dz)), rx1 - rx0, .16f, Mathf.Sqrt(dz * dz + dy * dy) + .05f);
            }
            k.Box(beige, xc, 6.0f, 0f, 24f, yU - 6.0f, 12.0f);
            for (int sd = -1; sd <= 1; sd += 2)
            {
                k.Box(glass, xc, 8.2f, sd * 6.02f, 20f, 1.6f, .06f);
                k.Box(blue, xc, 10.6f, sd * 6.03f, 14f, 1.2f, .08f);
                for (int sx = -1; sx <= 1; sx += 2) k.Pipe(conc, xc + sx * 10.5f, 0f, sd * 5f, .6f, .6f, 6.0f, 10);
            }
            for (int sx = -1; sx <= 1; sx += 2)
                for (int j = 0; j < 16; j++)
                {
                    float sh2 = 6.0f - (j + 1) * (6.0f / 17f);
                    k.Box(concD, xc + sx * (12f + (j + .5f) * .3f), 0f, 0f, .3f, sh2, 2.4f);
                }

            return k.Done();
        }
    }
}
