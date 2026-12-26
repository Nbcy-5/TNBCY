using Godot;
using System.Collections.Generic;

namespace TNBCY
{
    // v5.116: long hedge-style bushes beside the tracks and in the empty gaps between tracks.
    //  - Hedge rows (2 to 6 pieces of 7.6 m each, so up to roughly 45 m long) within 1.5 km of Secunderabad, mostly in the yard gaps and beside the yard tracks,
    //    and more rows at random places elsewhere on the route (not within 300 m of a station).
    //  - A hedge is about 1.4 m wide, so it needs a gap: a piece is used only where no track is closer than about 3.8 m (the train is about 3.4 m wide), it is not on a platform,
    //    a boundary wall, the foot-over-bridge stairs, a level crossing (read from Data/triggers.json) or one of the rusted-rail / concrete-sleeper stacks of MainYardClutter.cs.
    //    A row stops where a piece would not fit.
    //  - NO FLICKER: every bush is solid closed geometry with smooth normals and vertex colours. There is no alpha-cut or transparency and no texture, so nothing can shimmer,
    //    z-fight or pop. (Alpha-cut leaf cards are what flickers in the distance.)
    // v5.119: the bushes were rebuilt after reference photos and a video of real Indian railway bushes (dense, lumpy, bright and dark greens, yellow-green new growth, some dry patches):
    //  - every piece is now about 24 smaller lumps with 4 spiky leaf tufts each, every small facet has its own brightness, the lower part is darker and the top is lit;
    //  - the greens are the real railway greens (the old ones were pale), with dark, mid, bright, yellow-green and (on one shape) olive dry lumps;
    //  - more rows (70 near Secunderabad, 80 on the rest of the route);
    //  - new: banana plants in small groups behind the hedges and tall wild grass tufts;
    //  - new: along the km 3.0 to 3.5 embankment (MainEmbank.cs) a dense hedge belt on the slope, another at the foot, grass tufts and banana groups. Everything is placed at the
    //    height of the lowered ground there (EmbDepthAt).
    // Started by the tiny autoload BushAuto (Scripts/BushAuto.cs, registered in project.godot) once Secunderabad and its yard clutter exist.
    // Every step is wrapped in try / catch: if anything fails, the earlier scene simply stays.
    public partial class Main
    {
        struct BushItem { public Transform3D T; public int Kind; public Color C; }

        bool bshDone; int bshWait, bshEmbWait; object bshGraph;
        ArrayMesh[] bshMesh; StandardMaterial3D bshMat;
        readonly List<Node> bshNodes = new List<Node>();
        List<Vector3> bshStackCache; object bshStackGraph;      // result of BushStacks, so that the scene is searched only once

        static readonly Vector3[] BshOct = { new Vector3(1, 0, 0), new Vector3(-1, 0, 0), new Vector3(0, 1, 0), new Vector3(0, -1, 0), new Vector3(0, 0, 1), new Vector3(0, 0, -1) };
        static readonly int[,] BshFaces = { { 0, 2, 4 }, { 4, 2, 1 }, { 1, 2, 5 }, { 5, 2, 0 }, { 4, 3, 0 }, { 1, 3, 4 }, { 5, 3, 1 }, { 0, 3, 5 } };

        // the greens (linear colours: the old ones looked pale)
        static readonly Color BshDark = new Color(.025f, .10f, .012f), BshMid = new Color(.055f, .22f, .02f), BshBright = new Color(.11f, .36f, .035f);
        static readonly Color BshYellow = new Color(.21f, .40f, .05f), BshOlive = new Color(.19f, .18f, .045f);

        // ------------------------------------------------------------------ start
        internal void BushTick()
        {
            try
            {
                if (sc == null || sc.Graph == null || !secDone) return;
                try { EmbTick(); } catch (System.Exception ex) { embGiveUp = true; GD.PrintErr("Embankment tick: " + ex.Message); }
                if (bshGraph != null && !ReferenceEquals(bshGraph, sc.Graph)) { BushClear(); bshDone = false; bshWait = 0; bshEmbWait = 0; }
                if (bshDone) return;
                if (!embReady && !embGiveUp && ++bshEmbWait < 240) return;         // the lowered ground at km 3.0 to 3.5 comes first (at most about 2 minutes)
                if (!(bwlBuilt && bwlPlanted) && ++bshWait < 240) return;         // wait for the yard clutter (at most about 2 minutes)
                bshDone = true; bshGraph = sc.Graph;
                BushBuild();
            }
            catch (System.Exception ex) { bshDone = true; GD.PrintErr("Bushes: " + ex.Message); }
        }

        void BushClear()
        {
            foreach (var n in bshNodes) if (n != null && IsInstanceValid(n)) n.QueueFree();
            bshNodes.Clear();
        }

        // ------------------------------------------------------------------ meshes
        static float BushNoise(Vector3 u, int seed)
        {
            float x = Mathf.Sin(u.X * 127.1f + u.Y * 311.7f + u.Z * 74.7f + seed * 1.37f) * 43758.5453f;
            return x - Mathf.Floor(x);
        }

        static Color BushScale(Color c, float k) { return new Color(Mathf.Min(1f, c.R * k), Mathf.Min(1f, c.G * k), Mathf.Min(1f, c.B * k), 1f); }

        static Color BushPick(RandomNumberGenerator rng, int style)
        {
            float r = rng.Randf();
            if (style == 3 && r > .78f) return BshOlive;
            if (r < .16f) return BshDark;
            if (r < .52f) return BshMid;
            if (r < (style == 1 ? .70f : .86f)) return BshBright;
            return BshYellow;
        }

        // one corner of a lump: displaced outwards by noise, dark near the ground, lit on top; fv is the brightness of the small facet it belongs to
        static void BushVert2(SurfaceTool st, Vector3 c, float rx, float ry, float rz, Color lo, Color hi, float topY, int seed, Vector3 u, float fv)
        {
            float k = 1f + .24f * (BushNoise(u * 1.7f, seed) - .5f) * 2f;
            Vector3 pos = c + new Vector3(u.X * rx * k, u.Y * ry * k, u.Z * rz * k);
            if (pos.Y < 0f) pos.Y = 0f;
            Vector3 nrm = new Vector3(u.X / rx, u.Y / ry, u.Z / rz).Normalized();
            float t = Mathf.Clamp(pos.Y / topY, 0f, 1f);
            Color col = lo.Lerp(hi, Mathf.Sqrt(t));
            st.SetColor(new Color(Mathf.Min(1f, col.R * fv), Mathf.Min(1f, col.G * fv), Mathf.Min(1f, col.B * fv), 1f));
            st.SetNormal(nrm);
            st.AddVertex(pos);
        }

        static void BushTri2(SurfaceTool st, Vector3 c, float rx, float ry, float rz, Color lo, Color hi, float topY, int seed, Vector3 a, Vector3 b, Vector3 d)
        {
            float fv = .78f + .40f * BushNoise((a + b + d) * 2.1f, seed + 17);        // every small facet has its own brightness: leaf clusters, not a smooth ball
            BushVert2(st, c, rx, ry, rz, lo, hi, topY, seed, a, fv);
            BushVert2(st, c, rx, ry, rz, lo, hi, topY, seed, b, fv);
            BushVert2(st, c, rx, ry, rz, lo, hi, topY, seed, d, fv);
        }

        static void BushBlob2(SurfaceTool st, Vector3 c, float rx, float ry, float rz, Color lo, Color hi, float topY, int seed)
        {
            for (int f = 0; f < 8; f++)
            {
                Vector3 a = BshOct[BshFaces[f, 0]], b = BshOct[BshFaces[f, 1]], d = BshOct[BshFaces[f, 2]];
                Vector3 ab = (a + b).Normalized(), bc = (b + d).Normalized(), ca = (d + a).Normalized();
                BushTri2(st, c, rx, ry, rz, lo, hi, topY, seed, a, ab, ca);
                BushTri2(st, c, rx, ry, rz, lo, hi, topY, seed, ab, b, bc);
                BushTri2(st, c, rx, ry, rz, lo, hi, topY, seed, ca, bc, d);
                BushTri2(st, c, rx, ry, rz, lo, hi, topY, seed, ab, bc, ca);
            }
        }

        static void BushSt(SurfaceTool st, Vector3 a, Vector3 b, Vector3 c, Vector3 nn, Color cb, Color ct)
        {
            st.SetColor(cb); st.SetNormal(nn); st.AddVertex(a);
            st.SetColor(cb); st.SetNormal(nn); st.AddVertex(b);
            st.SetColor(ct); st.SetNormal(nn); st.AddVertex(c);
        }

        // a small three-sided leaf tuft sticking out of a lump (solid, it breaks up the round outline)
        static void BushSpike(SurfaceTool st, Vector3 p, Vector3 n, float len, float w, Color cb, Color ct)
        {
            Vector3 helper = Mathf.Abs(n.Y) > .9f ? Vector3.Right : Vector3.Up;
            Vector3 s1 = n.Cross(helper).Normalized() * w, s2 = n.Cross(s1).Normalized() * w;
            Vector3 a = p + s1, b = p - s1 * .5f + s2 * .87f, c = p - s1 * .5f - s2 * .87f;
            Vector3 tip = p + n * len + Vector3.Down * (len * .25f);
            Vector3 nn = (n + Vector3.Up * .4f).Normalized();
            BushSt(st, a, b, tip, nn, cb, ct);
            BushSt(st, b, c, tip, nn, cb, ct);
            BushSt(st, c, a, tip, nn, cb, ct);
        }

        // style 0 = medium, 1 = low and bright, 2 = tall and dark, 3 = mixed with dry olive lumps
        // 7.6 m long along local z, about 1.4 m wide, 1.1 to 2.4 m high
        static ArrayMesh BushMakePiece2(int style, int seed)
        {
            var rng = new RandomNumberGenerator { Seed = (ulong)seed };
            var st = new SurfaceTool(); st.Begin(Mesh.PrimitiveType.Triangles);
            float hs = style == 1 ? .78f : (style == 2 ? 1.3f : 1f);
            float topY = 1.9f * hs;
            int layers = style == 1 ? 2 : 3;
            for (int ib = 0; ib < 8; ib++)
            {
                float z = -3.15f + ib * .9f;
                for (int ly = 0; ly < layers; ly++)
                {
                    Color baseC = BushPick(rng, style);
                    float lat = rng.RandfRange(-.28f, .28f) * (ly == 0 ? 1.4f : 1f);
                    float rx = rng.RandfRange(.46f, .66f) * (ly == 0 ? 1.15f : (ly == 1 ? 1f : .8f));
                    float ry = rng.RandfRange(.42f, .62f) * hs * (ly == 2 ? .85f : 1f);
                    float rz = rng.RandfRange(.55f, .78f);
                    float cy = ly == 0 ? ry * .72f : (ly == 1 ? ry * 1.35f + .25f * hs : ry * 1.9f + .35f * hs);
                    Vector3 cc = new Vector3(lat, cy, z + rng.RandfRange(-.25f, .25f));
                    Color lo = BushScale(baseC, .50f), hi = BushScale(baseC, 1.35f);
                    BushBlob2(st, cc, rx, ry, rz, lo, hi, topY, seed * 13 + ib * 5 + ly);
                    for (int sp = 0; sp < 4; sp++)
                    {
                        Vector3 dir = new Vector3(rng.RandfRange(-1f, 1f), rng.RandfRange(-.1f, 1f), rng.RandfRange(-1f, 1f));
                        if (dir.LengthSquared() < .05f) continue;
                        dir = dir.Normalized();
                        Vector3 sp0 = cc + new Vector3(dir.X * rx, dir.Y * ry, dir.Z * rz) * .96f;
                        if (sp0.Y < .25f * hs) continue;
                        BushSpike(st, sp0, dir, rng.RandfRange(.20f, .38f), .09f, BushScale(baseC, 1.15f), BushScale(baseC.Lerp(BshYellow, .5f), 1.7f));
                    }
                }
            }
            return st.Commit();
        }

        static void BushQuadN(SurfaceTool st, Vector3 a, Vector3 b, Vector3 c, Vector3 d, Color ca, Color cb, Color cc, Color cd)
        {
            Vector3 n = (b - a).Cross(c - a);
            if (n.LengthSquared() < 1e-8f) n = (c - a).Cross(d - a);
            n = n.Normalized(); if (n.Y < 0f) n = -n;
            st.SetColor(ca); st.SetNormal(n); st.AddVertex(a);
            st.SetColor(cb); st.SetNormal(n); st.AddVertex(b);
            st.SetColor(cc); st.SetNormal(n); st.AddVertex(c);
            st.SetColor(ca); st.SetNormal(n); st.AddVertex(a);
            st.SetColor(cc); st.SetNormal(n); st.AddVertex(c);
            st.SetColor(cd); st.SetNormal(n); st.AddVertex(d);
        }

        // a banana plant: a short green stem and 8 big arching leaves (solid, drawn from both sides, no transparency), about 2.5 m high and 5 m across
        static ArrayMesh BushMakeBanana(int seed)
        {
            var rng = new RandomNumberGenerator { Seed = (ulong)seed };
            var st = new SurfaceTool(); st.Begin(Mesh.PrimitiveType.Triangles);
            float h = 2.3f;
            Color stemLo = new Color(.10f, .22f, .04f), stemHi = new Color(.18f, .32f, .07f);
            for (int i = 0; i < 6; i++)
            {
                float a0 = i * Mathf.Tau / 6f, a1 = (i + 1) * Mathf.Tau / 6f;
                Vector3 b0 = new Vector3(Mathf.Cos(a0) * .16f, 0f, Mathf.Sin(a0) * .16f), b1 = new Vector3(Mathf.Cos(a1) * .16f, 0f, Mathf.Sin(a1) * .16f);
                Vector3 t0 = new Vector3(Mathf.Cos(a0) * .10f, h, Mathf.Sin(a0) * .10f), t1 = new Vector3(Mathf.Cos(a1) * .10f, h, Mathf.Sin(a1) * .10f);
                BushQuadN(st, b0, b1, t1, t0, stemLo, stemLo, stemHi, stemHi);
            }
            int leaves = 8, segs = 7;
            for (int l = 0; l < leaves; l++)
            {
                float ang = (l + rng.Randf() * .6f) * Mathf.Tau / leaves;
                Vector3 outd = new Vector3(Mathf.Cos(ang), 0f, Mathf.Sin(ang)), side = new Vector3(-outd.Z, 0f, outd.X);
                float len = rng.RandfRange(2.1f, 2.9f), rise = rng.RandfRange(.5f, 1.2f), droop = rng.RandfRange(1.4f, 2.2f), wmax = rng.RandfRange(.40f, .52f);
                float tone = rng.RandfRange(.88f, 1.12f);
                Vector3 pm = Vector3.Zero, pl = Vector3.Zero, pr = Vector3.Zero; float pt = 0f;
                for (int sg = 0; sg <= segs; sg++)
                {
                    float t = sg / (float)segs;
                    Vector3 mid = new Vector3(0f, h + rise * t - droop * t * t, 0f) + outd * (len * t * (1f - .1f * t));
                    float w = wmax * Mathf.Pow(Mathf.Sin(Mathf.Pi * Mathf.Clamp(.06f + .94f * t, 0f, 1f)), .55f);
                    Vector3 L = mid - side * w + Vector3.Down * (w * .25f), R = mid + side * w + Vector3.Down * (w * .25f);
                    if (sg > 0)
                    {
                        Color ribA = BushScale(new Color(.05f, .20f, .02f).Lerp(new Color(.08f, .30f, .03f), pt), tone), ribB = BushScale(new Color(.05f, .20f, .02f).Lerp(new Color(.08f, .30f, .03f), t), tone);
                        Color edgeA = BushScale(new Color(.10f, .36f, .04f).Lerp(new Color(.16f, .46f, .06f), pt), tone), edgeB = BushScale(new Color(.10f, .36f, .04f).Lerp(new Color(.16f, .46f, .06f), t), tone);
                        BushQuadN(st, pl, pm, mid, L, edgeA, ribA, ribB, edgeB);
                        BushQuadN(st, pm, pr, R, mid, ribA, edgeA, edgeB, ribB);
                    }
                    pm = mid; pl = L; pr = R; pt = t;
                }
            }
            return st.Commit();
        }

        // a tuft of tall wild grass: 24 blades, each 3 solid triangles
        static ArrayMesh BushMakeTuft(int seed)
        {
            var rng = new RandomNumberGenerator { Seed = (ulong)seed };
            var st = new SurfaceTool(); st.Begin(Mesh.PrimitiveType.Triangles);
            for (int b = 0; b < 24; b++)
            {
                float a = rng.Randf() * Mathf.Tau, r0 = rng.RandfRange(0f, .22f);
                Vector3 root = new Vector3(Mathf.Cos(a) * r0, 0f, Mathf.Sin(a) * r0);
                float h = rng.RandfRange(.5f, 1.25f), lean = rng.RandfRange(.15f, .55f) * h, la = rng.Randf() * Mathf.Tau, k = rng.RandfRange(.85f, 1.15f);
                Vector3 dirL = new Vector3(Mathf.Cos(la), 0f, Mathf.Sin(la));
                Vector3 sd = new Vector3(-dirL.Z, 0f, dirL.X) * .045f;
                Vector3 mid = root + dirL * (lean * .35f) + Vector3.Up * (h * .55f);
                Vector3 tip = root + dirL * lean + Vector3.Up * h;
                Color cb = BushScale(new Color(.03f, .13f, .015f), k), cm = BushScale(new Color(.07f, .22f, .025f), k), ct = BushScale(new Color(.17f, .33f, .05f), k);
                Vector3 up = Vector3.Up;
                st.SetColor(cb); st.SetNormal(up); st.AddVertex(root - sd);
                st.SetColor(cb); st.SetNormal(up); st.AddVertex(root + sd);
                st.SetColor(cm); st.SetNormal(up); st.AddVertex(mid - sd * .6f);
                st.SetColor(cb); st.SetNormal(up); st.AddVertex(root + sd);
                st.SetColor(cm); st.SetNormal(up); st.AddVertex(mid + sd * .6f);
                st.SetColor(cm); st.SetNormal(up); st.AddVertex(mid - sd * .6f);
                st.SetColor(cm); st.SetNormal(up); st.AddVertex(mid - sd * .6f);
                st.SetColor(cm); st.SetNormal(up); st.AddVertex(mid + sd * .6f);
                st.SetColor(ct); st.SetNormal(up); st.AddVertex(tip);
            }
            return st.Commit();
        }

        // ------------------------------------------------------------------ keep-out points
        // Level crossings from Data/triggers.json (edge id + offset), as world points.
        List<Vector3> BushCrossings()
        {
            var res = new List<Vector3>();
            try
            {
                using (var f = Godot.FileAccess.Open("res://Data/triggers.json", Godot.FileAccess.ModeFlags.Read))
                {
                    if (f == null) return res;
                    var root = Json.ParseString(f.GetAsText()).AsGodotDictionary();
                    if (!root.ContainsKey("crossings")) return res;
                    foreach (var item in root["crossings"].AsGodotArray())
                    {
                        var cd = item.AsGodotDictionary();
                        if (!cd.ContainsKey("edge") || !cd.ContainsKey("offsetM")) continue;
                        string id = cd["edge"].AsString(); float off = (float)cd["offsetM"].AsDouble();
                        foreach (var ed in sc.Graph.Edges.Values)
                            if (ed != null && ed.Id == id) { Vector3 q = ed.PosAt(Mathf.Clamp(off, 0f, ed.Length)); q.Y = 0f; res.Add(q); break; }
                    }
                }
            }
            catch (System.Exception ex) { GD.PrintErr("Bush crossings: " + ex.Message); }
            return res;
        }

        // Rusted-rail and sleeper stacks of MainYardClutter.cs.
        // Searching the whole scene took about 70 ms per call, and several builders call this. The stacks are all placed in one go and do not move,
        // so the first result that finds any is kept for this route.
        List<Vector3> BushStacks()
        {
            if (bshStackCache != null && sc != null && ReferenceEquals(bshStackGraph, sc.Graph)) return new List<Vector3>(bshStackCache);
            var res = new List<Vector3>();
            try
            {
                if (bwlClutterMesh == null) return res;
                foreach (var n in FindChildren("*", "MultiMeshInstance3D", true, false))
                {
                    var mmi = n as MultiMeshInstance3D;
                    if (mmi == null || mmi.Multimesh == null || mmi.Multimesh.Mesh == null) continue;
                    bool isC = false;
                    foreach (var cm in bwlClutterMesh) if (cm == mmi.Multimesh.Mesh) { isC = true; break; }
                    if (!isC) continue;
                    int cnt = mmi.Multimesh.InstanceCount;
                    for (int i = 0; i < cnt; i++) { Vector3 o = (mmi.GlobalTransform * mmi.Multimesh.GetInstanceTransform(i)).Origin; o.Y = 0f; res.Add(o); }
                }
                if (res.Count > 0 && sc != null) { bshStackCache = new List<Vector3>(res); bshStackGraph = sc.Graph; }
            }
            catch (System.Exception ex) { GD.PrintErr("Bush stacks: " + ex.Message); }
            return res;
        }

        static bool BushNear(List<Vector3> pts, Vector3 p, float r)
        {
            float r2 = r * r;
            foreach (var q in pts) { float ex = q.X - p.X, ez = q.Z - p.Z; if (ex * ex + ez * ez < r2) return true; }
            return false;
        }

        bool BushSpotOk(Vector3 p, Vector3 d, bool nearGroup, bool hasPc, Vector3 pc, Dictionary<long, List<Vector3>> grid, List<Vector3> stn,
            List<Vector3> avoid, List<Vector3> xings, List<Vector3> placed)
        {
            float dx = p.X - pc.X, dz = p.Z - pc.Z, dpc = Mathf.Sqrt(dx * dx + dz * dz);
            if (nearGroup) { if (!hasPc || dpc > 1500f) return false; }
            else
            {
                if (hasPc && dpc < 1500f) return false;
                if (BushNear(stn, p, 300f)) return false;
            }
            if (!BwlGridClear(grid, p, 3.8f) || !BwlGridClear(grid, p + d * 3.8f, 3.8f) || !BwlGridClear(grid, p - d * 3.8f, 3.8f)) return false;
            foreach (var f in fxPlat) { float ex = f.X - p.X, ez = f.Z - p.Z; if (ex * ex + ez * ez < 64f) return false; }       // platforms
            if (BushNear(bwlWallPts, p, 7f) || BushNear(avoid, p, 8f) || BushNear(xings, p, 35f) || BushNear(placed, p, 5.5f)) return false;
            if (PfFobZone(p)) return false;
            return true;
        }

        void BushRuns(bool nearGroup, List<TEdge> pool, int runsWanted, bool hasPc, Vector3 pc, Dictionary<long, List<Vector3>> grid, List<Vector3> stn,
            List<Vector3> avoid, List<Vector3> xings, RandomNumberGenerator rng, List<BushItem> items, List<Vector3> placed)
        {
            if (pool.Count == 0) return;
            int made = 0;
            for (int tries = 0; tries < 6000 && made < runsWanted; tries++)
            {
                var e = pool[rng.RandiRange(0, pool.Count - 1)]; if (e.Length < 40f) continue;
                float s0 = rng.RandfRange(8f, e.Length - 8f);
                float side = rng.Randf() < .5f ? -1f : 1f, off = rng.RandfRange(4.4f, 9.5f);
                int len = rng.RandiRange(2, 6);
                var tmp = new List<BushItem>(); var tmpP = new List<Vector3>();
                for (int k = 0; k < len; k++)
                {
                    float s = s0 + k * 7.4f; if (s > e.Length - 5f) break;
                    Vector3 d = e.DirAt(s); d.Y = 0f; if (d.LengthSquared() < 1e-6f) break; d = d.Normalized();
                    Vector3 p = e.PosAt(s) + Right(d) * side * off; p.Y = 0f;
                    if (!BushSpotOk(p, d, nearGroup, hasPc, pc, grid, stn, avoid, xings, placed)) break;
                    Vector3 pg = p; pg.Y = -EmbDepthAt(p);                        // on the lowered ground at km 3.0 to 3.5, else 0
                    Basis bs = new Basis(Vector3.Up, rng.RandfRange(-.03f, .03f)) * Basis.LookingAt(d, Vector3.Up);
                    bs = bs * Basis.FromScale(new Vector3(rng.RandfRange(.9f, 1.1f), rng.RandfRange(.85f, 1.2f), 1f));
                    float g = rng.RandfRange(.86f, 1.12f);
                    tmp.Add(new BushItem { T = new Transform3D(bs, pg), Kind = rng.RandiRange(0, 3), C = new Color(g, g * 1.02f, g * .96f, 1f) });
                    tmpP.Add(p);
                }
                if (tmp.Count < 2) continue;
                items.AddRange(tmp); placed.AddRange(tmpP); made++;
            }
        }

        // small groups of banana plants behind the hedges, away from the stations
        void BushBananas(List<TEdge> pool, int groups, bool hasPc, Vector3 pc, Dictionary<long, List<Vector3>> grid, List<Vector3> stn,
            List<Vector3> avoid, List<Vector3> xings, RandomNumberGenerator rng, List<BushItem> items, List<Vector3> placed)
        {
            if (pool.Count == 0) return;
            var none = new List<Vector3>(); int made = 0;
            for (int tries = 0; tries < 4000 && made < groups; tries++)
            {
                var e = pool[rng.RandiRange(0, pool.Count - 1)]; if (e.Length < 40f) continue;
                float s = rng.RandfRange(8f, e.Length - 8f);
                Vector3 d = e.DirAt(s); d.Y = 0f; if (d.LengthSquared() < 1e-6f) continue; d = d.Normalized();
                float side = rng.Randf() < .5f ? -1f : 1f, off = rng.RandfRange(9f, 16f);
                Vector3 c = e.PosAt(s) + Right(d) * side * off; c.Y = 0f;
                int cnt = rng.RandiRange(2, 4), got = 0;
                for (int q = 0; q < cnt; q++)
                {
                    Vector3 p = c + new Vector3(rng.RandfRange(-2.4f, 2.4f), 0f, rng.RandfRange(-2.4f, 2.4f));
                    if (!BushSpotOk(p, d, false, hasPc, pc, grid, stn, avoid, xings, none) || BushNear(placed, p, 1.8f)) continue;
                    Vector3 pg = p; pg.Y = -EmbDepthAt(p);
                    float sz = rng.RandfRange(.85f, 1.25f), g = rng.RandfRange(.9f, 1.1f);
                    Basis bs = new Basis(Vector3.Up, rng.RandfRange(0f, Mathf.Tau)) * Basis.FromScale(new Vector3(sz, sz * rng.RandfRange(.9f, 1.2f), sz));
                    items.Add(new BushItem { T = new Transform3D(bs, pg), Kind = 4, C = new Color(g, g, g, 1f) });
                    placed.Add(p); got++;
                }
                if (got > 0) made++;
            }
        }

        // the km 3.0 to 3.5 embankment: a dense hedge belt on the slope, another at the foot, wild grass and banana groups
        void BushEmbankment(RandomNumberGenerator rng, Dictionary<long, List<Vector3>> grid, List<Vector3> avoid, List<Vector3> xings, List<BushItem> items, List<Vector3> placed)
        {
            if (!embReady || embN < 4) return;
            float sFrom = embSa - 40f, sTo = embSb + 40f;
            for (int side = 0; side < 2; side++)
            {
                for (int belt = 0; belt < 2; belt++)
                {
                    float s = sFrom + rng.RandfRange(0f, 7f); bool on = rng.Randf() < .7f; int left = rng.RandiRange(2, 8);
                    while (s < sTo)
                    {
                        if (left <= 0) { on = !on; left = on ? rng.RandiRange(3, 10) : rng.RandiRange(1, 3); }
                        left--;
                        float cur = s; s += 7.4f;
                        if (!on) continue;
                        int k = Mathf.Clamp(Mathf.RoundToInt((cur - embS0) / EmbStep), 0, embN - 1);
                        Vector3 d = embDir[k], r = embRgt[k];
                        float uo = belt == 0 ? rng.RandfRange(.8f, 2.0f) : rng.RandfRange(3.6f, 6.5f);
                        float lat = side == 0 ? embHi[k] + uo : embLo[k] - uo;
                        Vector3 p = embPos[k] + r * lat; p.Y = 0f;
                        if (!BwlGridClear(grid, p, 3.8f) || BushNear(avoid, p, 8f) || BushNear(xings, p, 35f) || BushNear(placed, p, 5.5f)) continue;
                        Vector3 pg = p; pg.Y = -EmbDepthAt(p);
                        Basis bs = new Basis(Vector3.Up, rng.RandfRange(-.05f, .05f)) * Basis.LookingAt(d, Vector3.Up);
                        bs = bs * Basis.FromScale(new Vector3(rng.RandfRange(.95f, 1.2f), rng.RandfRange(.9f, 1.3f), 1f));
                        float g = rng.RandfRange(.86f, 1.12f);
                        items.Add(new BushItem { T = new Transform3D(bs, pg), Kind = rng.RandiRange(0, 3), C = new Color(g, g * 1.02f, g * .96f, 1f) });
                        placed.Add(p);
                    }
                }
                // wild grass on the shoulder, the slope and the foot of the slope
                for (float s = sFrom; s < sTo; s += 2.4f)
                {
                    if (rng.Randf() < .25f) continue;
                    int k = Mathf.Clamp(Mathf.RoundToInt((s - embS0) / EmbStep), 0, embN - 1);
                    float uo = rng.RandfRange(-.8f, 3.4f);
                    float lat = side == 0 ? embHi[k] + uo : embLo[k] - uo;
                    Vector3 p = embPos[k] + embRgt[k] * lat; p.Y = 0f;
                    if (!BwlGridClear(grid, p, 3.0f) || BushNear(avoid, p, 5f)) continue;
                    Vector3 pg = p; pg.Y = -EmbDepthAt(p);
                    float sz = rng.RandfRange(.8f, 1.5f), g = rng.RandfRange(.85f, 1.15f);
                    Basis bs = new Basis(Vector3.Up, rng.RandfRange(0f, Mathf.Tau)) * Basis.FromScale(new Vector3(sz, sz * rng.RandfRange(.8f, 1.4f), sz));
                    items.Add(new BushItem { T = new Transform3D(bs, pg), Kind = 5, C = new Color(g, g, g, 1f) });
                }
                // banana groups out in the lowered field
                for (int gi = 0; gi < 7; gi++)
                {
                    float s = rng.RandfRange(embSa - 20f, embSb + 20f);
                    int k = Mathf.Clamp(Mathf.RoundToInt((s - embS0) / EmbStep), 0, embN - 1);
                    float uo = rng.RandfRange(6f, 24f);
                    float lat = side == 0 ? embHi[k] + uo : embLo[k] - uo;
                    Vector3 c = embPos[k] + embRgt[k] * lat; c.Y = 0f;
                    int cnt = rng.RandiRange(2, 4);
                    for (int q = 0; q < cnt; q++)
                    {
                        Vector3 p = c + new Vector3(rng.RandfRange(-2.2f, 2.2f), 0f, rng.RandfRange(-2.2f, 2.2f));
                        if (!BwlGridClear(grid, p, 6f) || BushNear(placed, p, 1.6f)) continue;
                        Vector3 pg = p; pg.Y = -EmbDepthAt(p);
                        float sz = rng.RandfRange(.85f, 1.25f), g = rng.RandfRange(.9f, 1.1f);
                        Basis bs = new Basis(Vector3.Up, rng.RandfRange(0f, Mathf.Tau)) * Basis.FromScale(new Vector3(sz, sz * rng.RandfRange(.9f, 1.2f), sz));
                        items.Add(new BushItem { T = new Transform3D(bs, pg), Kind = 4, C = new Color(g, g, g, 1f) });
                        placed.Add(p);
                    }
                }
            }
        }

        // ------------------------------------------------------------------ build
        void BushBuild()
        {
            if (bshMesh == null)
                bshMesh = new ArrayMesh[] { BushMakePiece2(0, 31), BushMakePiece2(1, 32), BushMakePiece2(2, 33), BushMakePiece2(3, 34), BushMakeBanana(35), BushMakeTuft(36) };
            if (bshMat == null)
                bshMat = new StandardMaterial3D { AlbedoColor = Colors.White, VertexColorUseAsAlbedo = true, Roughness = 1f, Metallic = 0f, CullMode = BaseMaterial3D.CullModeEnum.Disabled };

            var grid = BwlTrackGrid();
            var allPool = new List<TEdge>();
            foreach (var ed in sc.Graph.Edges.Values)
                if (ed != null && ed.Length > 40f && !(ed.Id != null && ed.Id.StartsWith("r~", System.StringComparison.Ordinal))) allPool.Add(ed);
            var stn = new List<Vector3>(); bool hasPc = false; Vector3 pc = Vector3.Zero;
            foreach (var st in sc.Graph.Stations)
            {
                if (st == null || st.Edge == null || st.Edge.Virtual) continue;
                Vector3 q = st.Edge.PosAt(Mathf.Clamp(st.Offset, 0f, st.Edge.Length)); q.Y = 0f; stn.Add(q);
                if (!hasPc && RTIsSec(st)) { hasPc = true; pc = q; }
            }
            var nearPool = hasPc ? BwlNearEdges(pc, 1500f) : new List<TEdge>();
            var avoid = BushStacks(); var xings = BushCrossings();

            var rng = new RandomNumberGenerator { Seed = 6119 };
            var items = new List<BushItem>(); var placed = new List<Vector3>();
            BushRuns(true, nearPool, 70, hasPc, pc, grid, stn, avoid, xings, rng, items, placed);
            BushRuns(false, allPool, 80, hasPc, pc, grid, stn, avoid, xings, rng, items, placed);
            try { BushEmbankment(rng, grid, avoid, xings, items, placed); } catch (System.Exception ex) { GD.PrintErr("Embankment bushes: " + ex.Message); }
            try { BushBananas(allPool, 26, hasPc, pc, grid, stn, avoid, xings, rng, items, placed); } catch (System.Exception ex) { GD.PrintErr("Banana groups: " + ex.Message); }

            var cells = new Dictionary<long, List<BushItem>[]>();
            foreach (var it in items)
            {
                long ck = ScKey(it.T.Origin.X, it.T.Origin.Z, 450f);
                List<BushItem>[] cl;
                if (!cells.TryGetValue(ck, out cl)) { cl = new List<BushItem>[6]; for (int k = 0; k < 6; k++) cl[k] = new List<BushItem>(); cells[ck] = cl; }
                cl[it.Kind].Add(it);
            }
            int before = GetChildCount();
            foreach (var kv in cells)
                for (int k = 0; k < 6; k++)
                {
                    var l = kv.Value[k]; if (l.Count == 0) continue;
                    var mm = MM(bshMesh[k], bshMat, l.Count, k == 5 ? 220f : 450f, true);
                    for (int i = 0; i < l.Count; i++) { mm.SetInstanceTransform(i, l[i].T); mm.SetInstanceColor(i, l[i].C); }
                }
            for (int i = before; i < GetChildCount(); i++)
            {
                var ch = GetChild(i); bshNodes.Add(ch);
                if (ch is MultiMeshInstance3D) embSunk.Add(ch.GetInstanceId());       // already placed at the ground height: the embankment must not lower them again
            }
            try { RefreshVisibilityAnchors(); } catch (System.Exception ex) { GD.PrintErr("Bush anchors: " + ex.Message); }
            GD.Print("Bushes: " + items.Count + " pieces (hedges, banana plants, wild grass)");
        }
    }
}
