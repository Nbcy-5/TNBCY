using Godot;
using System.Collections.Generic;

namespace TNBCY
{
    // v5.184 / APK 228: the metro viaduct (MainMetroFlyover.cs) no longer ends in the air. On BOTH sides it carries on in a smooth curve (radius 300 m) that turns away from the railway,
    // passes between and behind new buildings, and ends at a new elevated metro station (about 290 m beyond the old straight ends):
    //   - local frame as in MainMetroFlyover.cs: x across the railway, y up, z along the railway. The curve of a side starts at the end of the straight viaduct (x0 = left, x1 = right)
    //     with the same heading and turns 40 degrees over 210 m (left side towards +z, right side towards -z, like the S-shape of the preview), then runs straight for the station
    //     (station centre 254 m from the old end, 72 m long, end wall at 290 m);
    //   - every pillar site goes through the same scenery rules as the flyover (never between tracks, clear of crossings, foot-over-bridge, building zones and platforms). If a site is
    //     refused, the extension of that side is cut short there (at least 90 m, without a station, with an end wall); if less than 90 m fits there is none on that side;
    //   - small blocks of flats and shops (3 to 5 floors, 8 to 19 m) stand beside the curve, some higher than the deck so the line passes behind them; they keep clear of building zones, tracks and the embankment;
    //   - building zones are added along the curve so later scenery keeps away;
    //   - the moving metro train (v5.182) now follows the whole path: it appears standing at one end station, waits, runs over the viaduct, stops for a few seconds at the old station and at the
    //     far end station, and then goes out of sight (trains keep appearing at random, timed to cross the steel span when a train of the game goes under it).
    // Scenery only. Everything is inside try / catch in MainMetroFlyover.cs; a fault leaves the straight viaduct as it was.
    public partial class Main
    {
        const float MfoR = 300f, MfoArc = 210f, MfoStaStart = 218f, MfoStaLen = 72f, MfoExtFull = 290f;
        const float MfoYU = 12.5f, MfoGd = 1.2f, MfoYT = 13.7f, MfoWD = 9.6f, MfoWS = 11.6f;

        float mfoExtL, mfoExtR, mfoArcL, mfoArcR, mfoXa; bool mfoStaL, mfoStaR;
        Vector3 mfoZv;
        readonly List<float> mfoStops = new List<float>();
        int mfoTripDir, mfoStopIdx, mfoState; float mfoU, mfoSpeed, mfoDwell, mfoCruise;

        sealed class MfoBld { public float X, Z, Phi, W, D, H, Y; public int Col; }
        sealed class MfoPierSite { public float X, Z, Phi, Base; }

        // a point on the extension of one side (side -1 = left end, +1 = right end), s metres from the end of the straight viaduct
        static void MfoSidePt(int side, float s, float xEnd, float R, float arc, out float x, out float z, out float phi)
        {
            float phi0 = side < 0 ? Mathf.Pi : 0f;
            float a = Mathf.Min(s, arc);
            phi = phi0 - a / R;
            x = xEnd + R * (Mathf.Sin(phi0) - Mathf.Sin(phi));
            z = R * (Mathf.Cos(phi) - Mathf.Cos(phi0));
            if (s > arc) { float t = s - arc; x += Mathf.Cos(phi) * t; z += Mathf.Sin(phi) * t; }
        }

        // u = 0 at the far end of the left extension, growing to the right end
        void MfoPathAt(float u, out float x, out float z, out float phi)
        {
            float s0 = mfoX1 - mfoX0;
            if (u < mfoExtL) { MfoSidePt(-1, mfoExtL - u, mfoX0, MfoR, mfoArcL, out x, out z, out phi); phi += Mathf.Pi; }
            else if (u <= mfoExtL + s0) { x = mfoX0 + (u - mfoExtL); z = 0f; phi = 0f; }
            else { MfoSidePt(1, u - mfoExtL - s0, mfoX1, MfoR, mfoArcR, out x, out z, out phi); }
        }

        // ------------------------------------------------------------------ planning: how far does each side reach
        bool MfoExtSite(int side, float s, float xEnd, Vector3 pc, Vector3 rv, Vector3 dc, List<Vector3> xings)
        {
            float x, z, phi; MfoSidePt(side, s, xEnd, MfoR, MfoArc, out x, out z, out phi);
            Vector3 q = pc + rv * x + mfoZv * z; q.Y = 0f;
            if (ScnBetweenTracks(q, rv * side, dc, 60f)) return false;
            if (BushNear(xings, q, 16f)) return false;
            if (PfFobZone(q)) return false;
            if (HrdInZone(q, 6f)) return false;
            foreach (var f in fxPlat) { float ex = f.X - q.X, ez = f.Z - q.Z; if (ex * ex + ez * ez < 20f) return false; }
            return true;
        }

        void MfoExtPlan(Vector3 pc, Vector3 rv, Vector3 dc, float xa, List<Vector3> xings)
        {
            mfoZv = rv.Cross(Vector3.Up).Normalized(); mfoXa = xa;
            mfoExtL = mfoExtR = 0f; mfoArcL = mfoArcR = 0f; mfoStaL = mfoStaR = false;
            for (int side = -1; side <= 1; side += 2)
            {
                float xEnd = side < 0 ? mfoX0 : mfoX1, reach = 0f; bool allArc = true;
                for (float s = 30f; s <= 180f; s += 30f)
                {
                    if (!MfoExtSite(side, s, xEnd, pc, rv, dc, xings)) { allArc = false; break; }
                    reach = s;
                }
                float ext = 0f, arc = 0f; bool sta = false;
                if (allArc && MfoExtSite(side, 224f, xEnd, pc, rv, dc, xings) && MfoExtSite(side, 254f, xEnd, pc, rv, dc, xings) && MfoExtSite(side, 284f, xEnd, pc, rv, dc, xings))
                { sta = true; ext = MfoExtFull; arc = MfoArc; }
                else if (reach >= 90f) { ext = reach + 12f; arc = Mathf.Min(ext, MfoArc); }
                if (side < 0) { mfoExtL = ext; mfoArcL = arc; mfoStaL = sta; } else { mfoExtR = ext; mfoArcR = arc; mfoStaR = sta; }
            }
        }

        // the stops of the metro train, as positions u along the whole path (see MfoPathAt)
        void MfoMakeStops(float xa)
        {
            mfoStops.Clear();
            float s0 = mfoX1 - mfoX0;
            mfoStops.Add(mfoStaL ? mfoExtL - (MfoStaStart + MfoStaLen * .5f) : mfoExtL + 30f);
            mfoStops.Add(mfoExtL + (xa - 56f - mfoX0));                                                       // the old station
            mfoStops.Add(mfoStaR ? mfoExtL + s0 + MfoStaStart + MfoStaLen * .5f : mfoExtL + s0 - 30f);
        }

        // ------------------------------------------------------------------ building the extension (meshes, stations, zones)
        string MfoExtBuild(Node3D root, Vector3 pc, Vector3 rv, Vector3 dc, List<Vector3> xings)
        {
            var piers = new List<MfoPierSite>(); var blds = new List<MfoBld>();
            float d0 = EmbDepthAt(pc);
            string note = "";
            for (int side = -1; side <= 1; side += 2)
            {
                float ext = side < 0 ? mfoExtL : mfoExtR, arc = side < 0 ? mfoArcL : mfoArcR, xEnd = side < 0 ? mfoX0 : mfoX1; bool sta = side < 0 ? mfoStaL : mfoStaR;
                string nm = side < 0 ? "left" : "right";
                if (ext <= 0f) { note += ", no extension " + nm; continue; }
                note += ", " + nm + " extension " + (int)ext + " m" + (sta ? " + station" : " (cut short)");

                // pillars on the curve
                var sl = new List<float>();
                for (float s = 30f; s <= 180f && s <= ext - 6f; s += 30f) sl.Add(s);
                if (!sta) sl.Add(ext);
                foreach (float s in sl)
                {
                    float x, z, phi; MfoSidePt(side, s, xEnd, MfoR, arc, out x, out z, out phi);
                    Vector3 q = pc + rv * x + mfoZv * z; q.Y = 0f;
                    piers.Add(new MfoPierSite { X = x, Z = z, Phi = phi, Base = Mathf.Min(0f, d0 - EmbDepthAt(q)) - .3f });
                }

                // buildings beside the curve
                var brng = new RandomNumberGenerator { Seed = (ulong)(side < 0 ? 1823 : 2917) };
                int nb = 0;
                for (float s = 40f; s < ext - 8f && nb < 16; s += 24f + brng.Randf() * 10f)
                    for (int k2 = 0; k2 < 2; k2++)
                    {
                        float lat = (k2 == 0 ? 1f : -1f) * (13f + brng.Randf() * 9f);
                        float w = 9f + brng.Randf() * 7f, dp = 8f + brng.Randf() * 5f, h = 8f + brng.Randf() * 11f; int col = brng.RandiRange(0, 4);
                        if (brng.Randf() < .3f) continue;
                        float x, z, phi; MfoSidePt(side, s + (k2 == 0 ? 0f : 9f), xEnd, MfoR, arc, out x, out z, out phi);
                        float bx = x - Mathf.Sin(phi) * lat, bz = z + Mathf.Cos(phi) * lat;
                        Vector3 q = pc + rv * bx + mfoZv * bz; q.Y = 0f;
                        if (EmbDepthAt(q) > 1.5f) continue;
                        if (ScnBetweenTracks(q, rv * side, dc, 60f) || BushNear(xings, q, 22f) || PfFobZone(q) || HrdInZone(q, 9f)) continue;
                        bool near = false;
                        foreach (var o in blds) { float ex = o.X - bx, ez = o.Z - bz; if (ex * ex + ez * ez < 144f) { near = true; break; } }
                        if (near) continue;
                        blds.Add(new MfoBld { X = bx, Z = bz, Phi = phi, W = w, D = dp, H = h, Y = d0 - EmbDepthAt(q) - .5f, Col = col }); nb++;
                    }

                // building zones along the curve
                for (float s = 18f; s < ext + 18f; s += 36f)
                {
                    float x, z, phi; MfoSidePt(side, Mathf.Min(s, ext), xEnd, MfoR, arc, out x, out z, out phi);
                    Vector3 along = rv * Mathf.Cos(phi) + mfoZv * Mathf.Sin(phi), away = rv * -Mathf.Sin(phi) + mfoZv * Mathf.Cos(phi);
                    hrdZones.Add(new HrdZone { C = pc + rv * x + mfoZv * z, Along = along, Away = away, HA = 20f, A0 = -9f, A1 = 9f });
                }

                // the station
                if (sta)
                {
                    float x, z, phi; MfoSidePt(side, MfoStaStart + MfoStaLen * .5f, xEnd, MfoR, arc, out x, out z, out phi);
                    var sn = new Node3D { Position = new Vector3(x, 0f, z), Rotation = new Vector3(0f, -phi, 0f) };
                    root.AddChild(sn);
                    sn.AddChild(new MeshInstance3D { Mesh = MfoStationMesh(), VisibilityRangeEnd = 1300f });
                    for (int sd = -1; sd <= 1; sd += 2)
                    {
                        var lb = new Label3D
                        {
                            Text = side < 0 ? "METRO STATION 2" : "METRO STATION 3", FontSize = 48, PixelSize = .025f, Modulate = new Color(1f, 1f, 1f), OutlineSize = 8, OutlineModulate = new Color(0f, 0f, 0f, 1f),
                            Shaded = false, DoubleSided = false, Position = new Vector3(0f, 11.2f, sd * 6.12f), VisibilityRangeEnd = 450f
                        };
                        if (sd < 0) lb.RotationDegrees = new Vector3(0f, 180f, 0f);
                        sn.AddChild(lb);
                    }
                }
            }
            if (piers.Count > 0 || mfoExtL > 0f || mfoExtR > 0f)
            {
                root.AddChild(new MeshInstance3D { Mesh = MfoExtMesh(piers), VisibilityRangeEnd = 1500f });
                if (blds.Count > 0) root.AddChild(new MeshInstance3D { Mesh = MfoTownMesh(blds), VisibilityRangeEnd = 1100f });
            }
            return note + ", " + blds.Count + " buildings";
        }

        // deck, rails and pillars of the two curves (the stations are separate nodes)
        ArrayMesh MfoExtMesh(List<MfoPierSite> piers)
        {
            var k = new LmkKit();
            Material conc = LmkFlat(new Color(.66f, .65f, .62f), .9f), concD = LmkFlat(new Color(.52f, .51f, .49f), .9f),
                slab = LmkFlat(new Color(.30f, .30f, .31f), .95f), rail = LmkFlat(new Color(.62f, .60f, .57f), .5f);
            for (int side = -1; side <= 1; side += 2)
            {
                float ext = side < 0 ? mfoExtL : mfoExtR, arc = side < 0 ? mfoArcL : mfoArcR, xEnd = side < 0 ? mfoX0 : mfoX1; bool sta = side < 0 ? mfoStaL : mfoStaR;
                if (ext <= 0f) continue;
                float deckEnd = sta ? MfoStaStart : ext;
                for (float s0 = 0f; s0 < deckEnd - .01f; s0 += 8f)
                {
                    float s1 = Mathf.Min(s0 + 8f, deckEnd);
                    float ax, az, ap, bx, bz, bp; MfoSidePt(side, s0, xEnd, MfoR, arc, out ax, out az, out ap); MfoSidePt(side, s1, xEnd, MfoR, arc, out bx, out bz, out bp);
                    float dx = bx - ax, dz = bz - az, len = Mathf.Sqrt(dx * dx + dz * dz) + .25f, pc2 = Mathf.Atan2(dz, dx);
                    float mx = (ax + bx) * .5f, mz = (az + bz) * .5f, nx = -Mathf.Sin(pc2), nz = Mathf.Cos(pc2);
                    var rot = new Basis(Vector3.Up, -pc2);
                    k.BoxR(conc, new Vector3(mx, MfoYU + MfoGd * .5f, mz), rot, len, MfoGd, MfoWD);
                    k.BoxR(slab, new Vector3(mx, MfoYT + .06f, mz), rot, len, .12f, 7.4f);
                    for (int tr = -1; tr <= 1; tr += 2)
                        for (int rl = -1; rl <= 1; rl += 2)
                        {
                            float o = tr * 1.8f + rl * .72f;
                            k.BoxR(rail, new Vector3(mx + nx * o, MfoYT + .205f, mz + nz * o), rot, len, .17f, .07f);
                        }
                    for (int sd = -1; sd <= 1; sd += 2)
                    {
                        float o = sd * (MfoWD * .5f - .15f);
                        k.BoxR(conc, new Vector3(mx + nx * o, MfoYT + .5f, mz + nz * o), rot, len, 1.0f, .3f);
                    }
                }
                if (!sta)
                {
                    float ex, ez, ep; MfoSidePt(side, ext + .5f, xEnd, MfoR, arc, out ex, out ez, out ep);
                    k.BoxR(concD, new Vector3(ex, MfoYU + (MfoGd + 2.2f) * .5f, ez), new Basis(Vector3.Up, -ep), 1.0f, MfoGd + 2.2f, MfoWD + .4f);      // end wall
                }
            }
            foreach (var p in piers)
            {
                const float fl = 2.2f, cap = 1.0f;
                float sh = MfoYU - cap - fl - p.Base;
                k.Pipe(conc, p.X, p.Base, p.Z, 1.25f, 1.0f, sh, 16);
                k.Pipe(conc, p.X, p.Base + sh, p.Z, 1.0f, 2.0f, fl, 16);
                k.BoxR(conc, new Vector3(p.X, MfoYU - cap * .5f, p.Z), new Basis(Vector3.Up, -p.Phi), 4.2f, cap, 7.2f);
            }
            return k.Done();
        }

        // an elevated station in its own frame: x along the viaduct (centred), z across, y up; the end wall is at +x
        static ArrayMesh MfoStationMesh()
        {
            var k = new LmkKit();
            Material conc = LmkFlat(new Color(.66f, .65f, .62f), .9f), concD = LmkFlat(new Color(.52f, .51f, .49f), .9f), steelD = LmkFlat(new Color(.28f, .31f, .35f), .6f),
                slab = LmkFlat(new Color(.30f, .30f, .31f), .95f), rail = LmkFlat(new Color(.62f, .60f, .57f), .5f), glass = LmkFlat(new Color(.10f, .16f, .22f), .3f),
                beige = LmkFlat(new Color(.85f, .78f, .62f), .9f), roofM = LmkFlat(new Color(.90f, .91f, .90f), .5f), yel = LmkFlat(new Color(.90f, .72f, .10f), .8f),
                blue = LmkFlat(new Color(.12f, .33f, .62f), .5f);
            const float yU = MfoYU, gd = MfoGd, yT = MfoYT, L = MfoStaLen;
            k.Box(conc, 0f, yU, 0f, L, gd, MfoWS);
            k.Box(slab, 0f, yT, 0f, L, .12f, 7.4f);
            for (int tr = -1; tr <= 1; tr += 2)
                for (int rl = -1; rl <= 1; rl += 2) k.Box(rail, 0f, yT + .12f, tr * 1.8f + rl * .72f, L, .17f, .07f);
            foreach (float px in new[] { -30f, 30f })
            {
                const float fl = 2.2f, cap = 1.0f; float sh = yU - cap - fl + 1f;
                k.Pipe(conc, px, -1f, 0f, 1.25f, 1.0f, sh, 16);
                k.Pipe(conc, px, -1f + sh, 0f, 1.0f, 2.0f, fl, 16);
                k.Box(conc, px, yU - cap, 0f, 4.2f, cap, 7.2f);
            }
            k.Box(concD, L * .5f + .5f, yU, 0f, 1.0f, gd + 2.2f, MfoWS + .4f);
            float rx0 = -28f, rx1 = 28f, ry = yT + 3.2f;
            for (int sd = -1; sd <= 1; sd += 2)
            {
                k.Box(concD, 0f, yT, sd * 4.5f, 56f, .15f, 2.2f);
                k.Box(yel, 0f, yT + .15f, sd * 3.5f, 56f, .02f, .45f);
                for (float rp = rx0 + 2f; rp <= rx1; rp += 8f) k.Pipe(steelD, rp, yT, sd * 6.2f, .1f, .1f, 3.3f, 8);
            }
            const int RS = 10;
            for (int i = 0; i < RS; i++)
            {
                float a0 = Mathf.Pi * i / RS, a1 = Mathf.Pi * (i + 1) / RS;
                float rz0 = 6.4f * Mathf.Cos(a0), ry0 = ry + 3.6f * Mathf.Sin(a0), rz1 = 6.4f * Mathf.Cos(a1), ry1 = ry + 3.6f * Mathf.Sin(a1);
                float dz = rz1 - rz0, dy = ry1 - ry0;
                k.BoxR(roofM, new Vector3(0f, (ry0 + ry1) * .5f, (rz0 + rz1) * .5f), new Basis(Vector3.Right, Mathf.Atan2(-dy, dz)), rx1 - rx0, .16f, Mathf.Sqrt(dz * dz + dy * dy) + .05f);
            }
            k.Box(beige, 0f, 6.0f, 0f, 24f, yU - 6.0f, 12.0f);
            for (int sd = -1; sd <= 1; sd += 2)
            {
                k.Box(glass, 0f, 8.2f, sd * 6.02f, 20f, 1.6f, .06f);
                k.Box(blue, 0f, 10.6f, sd * 6.03f, 14f, 1.2f, .08f);
                for (int sx = -1; sx <= 1; sx += 2) k.Pipe(conc, sx * 10.5f, 0f, sd * 5f, .6f, .6f, 6.0f, 10);
            }
            for (int sx = -1; sx <= 1; sx += 2)
                for (int j = 0; j < 16; j++)
                {
                    float sh2 = 6.0f - (j + 1) * (6.0f / 17f);
                    k.Box(concD, sx * (12f + (j + .5f) * .3f), 0f, 0f, .3f, sh2, 2.4f);
                }
            return k.Done();
        }

        // small blocks of flats and shops beside the curve
        static ArrayMesh MfoTownMesh(List<MfoBld> blds)
        {
            var k = new LmkKit();
            Material[] wall =
            {
                LmkFlat(new Color(.80f, .74f, .62f), .95f), LmkFlat(new Color(.86f, .84f, .78f), .95f), LmkFlat(new Color(.68f, .74f, .80f), .95f),
                LmkFlat(new Color(.78f, .60f, .46f), .95f), LmkFlat(new Color(.62f, .62f, .60f), .95f)
            };
            Material roofD = LmkFlat(new Color(.34f, .33f, .32f), .95f), win = LmkFlat(new Color(.14f, .20f, .26f), .4f);
            foreach (var b in blds)
            {
                var rot = new Basis(Vector3.Up, -b.Phi);
                float nx = -Mathf.Sin(b.Phi), nz = Mathf.Cos(b.Phi);
                k.BoxR(wall[b.Col % wall.Length], new Vector3(b.X, b.Y + b.H * .5f, b.Z), rot, b.W, b.H, b.D);
                k.BoxR(roofD, new Vector3(b.X, b.Y + b.H + .1f, b.Z), rot, b.W + .4f, .2f, b.D + .4f);
                int nf = Mathf.Max(1, (int)((b.H - 1.5f) / 3.2f));
                for (int f = 0; f < nf; f++)
                    for (int sd = -1; sd <= 1; sd += 2)
                    {
                        float o = sd * (b.D * .5f + .03f);
                        k.BoxR(win, new Vector3(b.X + nx * o, b.Y + 2.7f + f * 3.2f, b.Z + nz * o), rot, b.W * .8f, 1.1f, .06f);
                    }
            }
            return k.Done();
        }

        // ------------------------------------------------------------------ the moving metro train (every frame)
        void MfoOnFrame()
        {
            if (!GodotObject.IsInstanceValid(this) || !IsInsideTree()) return;
            ulong now = Time.GetTicksMsec();
            float dt = Mathf.Min((now - mfoLastMs) / 1000f, .25f); mfoLastMs = now;
            try
            {
                if (mfoRoot == null || !GodotObject.IsInstanceValid(mfoRoot) || mfoTrain == null || !GodotObject.IsInstanceValid(mfoTrain)) return;
                var tree = GetTree(); if (tree == null || tree.Paused) return;
                if (mfoRun) { MfoTripStep(dt); return; }
                if (mfoCool > 0f) { mfoCool -= dt; return; }
                mfoEval += dt; if (mfoEval < .5f) return;
                mfoEval = 0f;
                if (sc == null || sc.Graph == null || cam == null || mfoStops.Count < 2) return;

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
                    if (mfoRng.Randf() < .55f) MfoTripStart(Mathf.Clamp(bestD / Mathf.Max(bestV, 3f), 4f, 60f));      // it crosses the steel span when that train is under it
                    else mfoCool = 20f;                                                                                // not this time: try again in 20 seconds
                    return;
                }
                Vector3 cp = cam.GlobalPosition; float cx = cp.X - mfoPc.X, cz = cp.Z - mfoPc.Z;
                if (cx * cx + cz * cz < 900f * 900f && mfoRng.Randf() < .012f) MfoTripStart(0f);                      // now and then on its own, when the camera is near
            }
            catch (System.Exception ex) { GD.PrintErr("Metro train: " + ex.Message); mfoRun = false; mfoCool = 60f; }
        }

        // the train appears standing at the first station of a trip (a random end), waits there, then runs. syncT > 0: the wait is chosen so that it reaches the steel span after about that many seconds
        void MfoTripStart(float syncT)
        {
            mfoTripDir = mfoRng.Randf() < .5f ? 1 : -1;
            mfoStopIdx = mfoTripDir > 0 ? 0 : mfoStops.Count - 1;
            mfoU = mfoStops[mfoStopIdx]; mfoSpeed = 0f; mfoCruise = mfoRng.RandfRange(16f, 21f);
            float uMid = mfoExtL + (mfoXc - mfoX0), dist = Mathf.Abs(uMid - mfoU);
            float tTravel = dist / 15f + 14f + (mfoTripDir > 0 ? 5f : 0f);          // a rough time from standing to the middle of the span (speeding up, running, one stop)
            mfoDwell = 5f;
            if (syncT > 0f) { if (syncT - tTravel > 5f) mfoDwell = syncT - tTravel; else mfoCruise = 24f; }
            mfoState = 1; mfoRun = true; mfoTrain.Visible = true;
            MfoPlaceTrain();
        }

        void MfoPlaceTrain()
        {
            float x, z, phi; MfoPathAt(mfoU, out x, out z, out phi);
            if (mfoTripDir < 0) phi += Mathf.Pi;
            mfoTrain.Position = new Vector3(x - Mathf.Sin(phi) * MfoTrackZ, MfoTrainY, z + Mathf.Cos(phi) * MfoTrackZ);      // one track each way
            mfoTrain.Rotation = new Vector3(0f, -phi, 0f);
        }

        void MfoTripStep(float dt)
        {
            int last = mfoTripDir > 0 ? mfoStops.Count - 1 : 0;
            if (mfoState == 1)
            {
                mfoDwell -= dt;
                if (mfoDwell > 0f) return;
                if (mfoStopIdx == last)
                {
                    mfoRun = false; mfoState = 0; mfoTrain.Visible = false;
                    mfoCool = mfoRng.RandfRange(30f, 80f);          // the next one is not sent for a while
                    return;
                }
                mfoState = 2;
            }
            int nextIdx = mfoStopIdx + mfoTripDir;
            float target = mfoStops[nextIdx], dist = Mathf.Abs(target - mfoU);
            float vmax = Mathf.Sqrt(2f * 1.1f * Mathf.Max(dist - .3f, 0f));
            float want = Mathf.Max(Mathf.Min(mfoCruise, vmax), 1f);
            mfoSpeed = Mathf.MoveToward(mfoSpeed, want, 1.1f * dt);
            mfoU += mfoTripDir * mfoSpeed * dt;
            bool arrived = (mfoTripDir > 0 && mfoU >= target - .05f) || (mfoTripDir < 0 && mfoU <= target + .05f) || (dist < 2f && mfoSpeed < .3f);
            if (arrived)
            {
                mfoU = target; mfoSpeed = 0f; mfoStopIdx = nextIdx; mfoState = 1;
                mfoDwell = nextIdx == last ? 8f : 5f;
            }
            MfoPlaceTrain();
        }
    }
}
