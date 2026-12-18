using Godot;
using System.Collections.Generic;

namespace TNBCY
{
    // DRAFT (branch tunnel-crossing): a road tunnel UNDER the railway, as scenery only (nothing here touches the track, signals, trains or timetable).
    //  - Two roads side by side, each with two lanes (traffic keeps left), a median wall between them, a concrete roof slab under the rails with lamps,
    //    and two ramps (1 in 10) that come up to the ground on both sides, then a short stretch of flush road.
    //  - Cars, buses and trucks drive round and round: down the ramp, out of sight under the track, up the other ramp, and back again.
    //  - Where: Data/tunnel_crossing.json (km = km post along the Down main, depthM = road level below the rails, carsPerLane, enabled).
    //    The km must lie inside the embankment stretch (km 2.6 to 5.0), because the cut uses the lowered ground of MainEmbank.cs.
    //  - How the hole is made: the ground plane already has a hole mask (MainEmbank.cs / the ground shader). This file stamps a rectangle into that mask,
    //    cuts the same rectangle out of the lowered-ground meshes, and builds the pit (walls, road, roof, lamps) inside it.
    //    The cut is done LAST, after everything else was built, so a failure never leaves a hole.
    //  - Trees, bushes and rocks standing in the ramp area are taken away (scaled to nothing). Everything is in try / catch: if anything fails the game runs as before.
    // NOTE: written without a compiler or a test run: build it in Godot and check the Output panel for "Tunnel crossing" lines.
    public class TcxCfg
    {
        public bool enabled = true;
        public float km = 3.9f;           // km post along the Down main (post N stands N * 1000 + 765 m along the line)
        public float depthM = 6.2f;       // road level below the rails
        public int carsPerLane = 3;       // vehicles in each of the four lanes (1 to 6)
    }

    partial class TcxTick : Node
    {
        public System.Action<float> Fn;
        public override void _Process(double delta) { if (Fn != null) Fn((float)delta); }
    }

    struct TcxV { public Vector3 P, N; }

    class TcxVeh { public Node3D Node; public int Lane; public float U, Speed; }

    public partial class Main
    {
        const float TcxRoad = 7.8f, TcxMedian = .8f, TcxWallOut = 9.4f, TcxCut = 8.6f, TcxSlope = .1f;
        const float TcxRoofLow = -1.45f, TcxDeckTop = -.03f, TcxMargin = 6f, TcxStub = 30f;

        object tcxGraph; int tcxTries; bool tcxDone;
        Node3D tcxRoot, tcxTraffic;
        Vector3 tcxC, tcxA, tcxD;         // tunnel centre on the ground, axis of the roads (across the track), axis across the roads (along the track)
        int tcxL; float tcxTh, tcxTR;     // L = half length of the road in metres, Th = half length of the covered part, TR = where the ramps meet the ground
        float[] tcxY, tcxG, tcxTop;       // road level, ground level and wall top every metre, from -L to +L
        readonly List<TcxVeh> tcxVehs = new List<TcxVeh>();
        static readonly float[] TcxLaneB = { 6.05f, 2.55f, -2.55f, -6.05f };
        static readonly int[] TcxLaneDir = { 1, -1, 1, -1 };

        Vector3 TcxW(float t, float b, float y) { return new Vector3(tcxC.X + tcxA.X * t + tcxD.X * b, y, tcxC.Z + tcxA.Z * t + tcxD.Z * b); }
        float TcxT(Vector3 p) { return (p.X - tcxC.X) * tcxA.X + (p.Z - tcxC.Z) * tcxA.Z; }
        float TcxB(Vector3 p) { return (p.X - tcxC.X) * tcxD.X + (p.Z - tcxC.Z) * tcxD.Z; }
        float TcxGround(float t) { return -EmbDepthAt(new Vector3(tcxC.X + tcxA.X * t, 0f, tcxC.Z + tcxA.Z * t)); }

        float TcxYAt(float t)
        {
            float k = Mathf.Clamp(t + tcxL, 0f, 2f * tcxL - .001f);
            int i = (int)k; float f = k - i;
            return Mathf.Lerp(tcxY[i], tcxY[i + 1], f);
        }

        // ------------------------------------------------------------------ start (called once per drive from RTXoverMarks)
        void TcxStart()
        {
            try
            {
                if (sc == null || sc.Graph == null) return;
                if (ReferenceEquals(tcxGraph, sc.Graph)) return;
                tcxGraph = sc.Graph; tcxTries = 0; tcxDone = false;
                GetTree().CreateTimer(1.0).Timeout += TcxPoll;
            }
            catch (System.Exception ex) { GD.PrintErr("Tunnel crossing start: " + ex.Message); }
        }

        // waits until the embankment ground is ready (it is made a little after the drive starts), then builds the tunnel once
        void TcxPoll()
        {
            try
            {
                if (!GodotObject.IsInstanceValid(this) || !IsInsideTree() || tcxDone || sc == null || !ReferenceEquals(tcxGraph, sc.Graph)) return;
                if (embGiveUp) { GD.Print("Tunnel crossing: the embankment ground is not available, no tunnel built"); tcxDone = true; return; }
                if (!embReady)
                {
                    if (++tcxTries < 240) GetTree().CreateTimer(.5).Timeout += TcxPoll;
                    else GD.PrintErr("Tunnel crossing: the embankment ground never became ready");
                    return;
                }
                tcxDone = true;
                TcxBuild();
            }
            catch (System.Exception ex) { GD.PrintErr("Tunnel crossing: " + ex); }
        }

        // ------------------------------------------------------------------ build
        void TcxBuild()
        {
            var cfg = new TcxCfg();
            try
            {
                if (Godot.FileAccess.FileExists("res://Data/tunnel_crossing.json"))
                {
                    var c2 = LoadJson<TcxCfg>("res://Data/tunnel_crossing.json");
                    if (c2 != null) cfg = c2;
                }
            }
            catch (System.Exception ex) { GD.PrintErr("tunnel_crossing.json: " + ex.Message); }
            if (!cfg.enabled) { GD.Print("Tunnel crossing: switched off in Data/tunnel_crossing.json"); return; }

            var rc = new RouteCentre(sc.Graph);
            float s = cfg.km * 1000f + EmbDatum;
            if (s < 50f || s > rc.Total - 50f) { GD.Print("Tunnel crossing: km " + cfg.km + " is not on this route"); return; }
            EmbPart part = null;
            foreach (var e in embParts) if (s >= e.sa + 120f && s <= e.sb - 120f) { part = e; break; }
            if (part == null || part.tex == null) { GD.Print("Tunnel crossing: km " + cfg.km + " is outside the embankment stretch, no tunnel built"); return; }

            rc.At(s, out Vector3 p0, out Vector3 d0);
            Vector3 D = new Vector3(d0.X, 0f, d0.Z);
            if (D.LengthSquared() < 1e-6f) return;
            D = D.Normalized(); p0.Y = 0f;
            Vector3 A = Right(D);

            // how far the tracks reach to each side of the Down main here (all tracks within a short stretch along the line)
            float lmin = 0f, lmax = 0f;
            foreach (var ed in sc.Graph.Edges.Values)
            {
                if (ed == null || ed.Virtual) continue;
                foreach (var q in ed.Pts)
                {
                    float vx = q.X - p0.X, vz = q.Z - p0.Z;
                    float al = vx * D.X + vz * D.Z; if (al < -14f || al > 14f) continue;
                    float lat = vx * A.X + vz * A.Z; if (lat < -EmbWin || lat > EmbWin) continue;
                    if (lat < lmin) lmin = lat;
                    if (lat > lmax) lmax = lat;
                }
            }
            tcxTh = Mathf.Ceil((lmax - lmin) * .5f + TcxMargin);
            tcxC = p0 + A * ((lmin + lmax) * .5f); tcxC.Y = 0f; tcxA = A; tcxD = D;
            float yf = -Mathf.Max(5f, cfg.depthM);

            // where each ramp meets the ground (the ground beside the line is the lowered ground of the embankment)
            float trMax = tcxTh;
            for (int sg = -1; sg <= 1; sg += 2)
            {
                int k = (int)tcxTh;
                for (; k < (int)tcxTh + 200; k++)
                {
                    float ramp = yf + TcxSlope * (k - tcxTh);
                    if (ramp >= TcxGround(sg * k) + .02f) break;
                }
                if (k > trMax) trMax = k;
            }
            tcxTR = trMax; tcxL = (int)tcxTR + (int)TcxStub;
            int n = 2 * tcxL + 1;
            tcxY = new float[n]; tcxG = new float[n]; tcxTop = new float[n];
            for (int i = 0; i < n; i++)
            {
                float t = i - tcxL, at = Mathf.Abs(t);
                float g = TcxGround(t);
                float y = Mathf.Min(yf + TcxSlope * Mathf.Max(0f, at - tcxTh), g + .02f);
                float top = at <= tcxTh ? TcxDeckTop : g + .12f;
                tcxG[i] = g; tcxY[i] = y; tcxTop[i] = Mathf.Max(top, y + .1f);
            }

            tcxRoot = new Node3D(); AddChild(tcxRoot);
            TcxBuildMeshes();
            TcxSpawn(cfg);
            TcxClearInstances();
            TcxCutGround(part);        // last: after this the pit is open
            GD.Print("Tunnel crossing built at km " + cfg.km.ToString("0.00") + ": covered " + (2f * tcxTh) + " m, ramps to " + tcxTR + " m each side, " + tcxVehs.Count + " vehicles");
        }

        static SurfaceTool TcxSt() { var st = new SurfaceTool(); st.Begin(Mesh.PrimitiveType.Triangles); return st; }

        // a flat four-cornered face that is seen from the side n points to
        static void TcxQ(SurfaceTool st, Vector3 a, Vector3 b, Vector3 c, Vector3 d, Vector3 n)
        {
            if ((b - a).Cross(c - a).Dot(n) > 0f) { Vector3 x = b; b = d; d = x; }
            st.SetNormal(n); st.AddVertex(a); st.SetNormal(n); st.AddVertex(b); st.SetNormal(n); st.AddVertex(c);
            st.SetNormal(n); st.AddVertex(a); st.SetNormal(n); st.AddVertex(c); st.SetNormal(n); st.AddVertex(d);
        }

        void TcxMesh(SurfaceTool st, Material m, bool shadow)
        {
            var mi = new MeshInstance3D { Mesh = st.Commit(), MaterialOverride = m };
            if (!shadow) mi.CastShadow = GeometryInstance3D.ShadowCastingSetting.Off;
            tcxRoot.AddChild(mi);
        }

        void TcxBuildMeshes()
        {
            var stRoad = TcxSt(); var stMark = TcxSt(); var stConc = TcxSt(); var stDeck = TcxSt(); var stCeil = TcxSt(); var stLamp = TcxSt();
            int n = tcxY.Length;
            int w0 = Mathf.Max(0, tcxL - (int)tcxTR - 2), w1 = Mathf.Min(n - 1, tcxL + (int)tcxTR + 2);
            for (int i = 0; i < n - 1; i++)
            {
                float t0 = i - tcxL, t1 = t0 + 1f, y0 = tcxY[i], y1 = tcxY[i + 1];
                for (int sg = -1; sg <= 1; sg += 2)
                {
                    float b0 = sg * TcxMedian, b1 = sg * TcxRoad;
                    TcxQ(stRoad, TcxW(t0, b0, y0), TcxW(t1, b0, y1), TcxW(t1, b1, y1), TcxW(t0, b1, y0), Vector3.Up);
                }
                if (i < w0 || i >= w1) continue;
                float h0 = tcxTop[i], h1 = tcxTop[i + 1];
                bool covered = Mathf.Abs(t0 + .5f) < tcxTh;
                for (int sg = -1; sg <= 1; sg += 2)
                {
                    float bi = sg * TcxRoad, bo = sg * TcxWallOut, bm = sg * TcxMedian;
                    TcxQ(stConc, TcxW(t0, bi, y0), TcxW(t1, bi, y1), TcxW(t1, bi, h1), TcxW(t0, bi, h0), tcxD * (-sg));          // inner face of the outer wall
                    TcxQ(stConc, TcxW(t0, bm, y0), TcxW(t1, bm, y1), TcxW(t1, bm, h1), TcxW(t0, bm, h0), tcxD * sg);             // median face, towards its road
                    if (!covered) TcxQ(stConc, TcxW(t0, bi, h0), TcxW(t1, bi, h1), TcxW(t1, bo, h1), TcxW(t0, bo, h0), Vector3.Up);   // coping
                }
                if (!covered) TcxQ(stConc, TcxW(t0, -TcxMedian, h0), TcxW(t1, -TcxMedian, h1), TcxW(t1, TcxMedian, h1), TcxW(t0, TcxMedian, h0), Vector3.Up);   // median top
            }
            // dashed white centre line of each road
            for (float t = -tcxL + 2f; t < tcxL - 5f; t += 6f)
                for (int sg = -1; sg <= 1; sg += 2)
                {
                    float bc = sg * (TcxMedian + 3.5f), ya = TcxYAt(t) + .015f, yb = TcxYAt(t + 3f) + .015f;
                    TcxQ(stMark, TcxW(t, bc - .08f, ya), TcxW(t + 3f, bc - .08f, yb), TcxW(t + 3f, bc + .08f, yb), TcxW(t, bc + .08f, ya), Vector3.Up);
                }
            // the roof slab under the rails
            float th = tcxTh, bw = TcxWallOut;
            TcxQ(stDeck, TcxW(-th, -bw, TcxDeckTop), TcxW(th, -bw, TcxDeckTop), TcxW(th, bw, TcxDeckTop), TcxW(-th, bw, TcxDeckTop), Vector3.Up);
            TcxQ(stCeil, TcxW(-th, -bw, TcxRoofLow), TcxW(th, -bw, TcxRoofLow), TcxW(th, bw, TcxRoofLow), TcxW(-th, bw, TcxRoofLow), Vector3.Down);
            TcxQ(stConc, TcxW(th, -bw, TcxRoofLow), TcxW(th, bw, TcxRoofLow), TcxW(th, bw, TcxDeckTop), TcxW(th, -bw, TcxDeckTop), tcxA);
            TcxQ(stConc, TcxW(-th, -bw, TcxRoofLow), TcxW(-th, bw, TcxRoofLow), TcxW(-th, bw, TcxDeckTop), TcxW(-th, -bw, TcxDeckTop), -tcxA);
            // lamps under the slab, above each lane
            for (float t = -th + 3f; t < th - 4f; t += 6f)
                for (int li = 0; li < 4; li++)
                {
                    float bl = TcxLaneB[li], yl = TcxRoofLow - .02f;
                    TcxQ(stLamp, TcxW(t, bl - .15f, yl), TcxW(t + 3f, bl - .15f, yl), TcxW(t + 3f, bl + .15f, yl), TcxW(t, bl + .15f, yl), Vector3.Down);
                }

            TcxMesh(stRoad, Mat(new Color(.16f, .16f, .17f)), false);
            TcxMesh(stMark, Mat(new Color(.92f, .92f, .86f)), false);
            TcxMesh(stConc, Mat(new Color(.60f, .60f, .58f)), false);
            TcxMesh(stDeck, Mat(new Color(.43f, .41f, .37f)), true);
            TcxMesh(stCeil, Mat(new Color(.36f, .36f, .35f)), false);
            TcxMesh(stLamp, new StandardMaterial3D { AlbedoColor = new Color(1f, .95f, .72f), ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded }, false);
        }

        // ------------------------------------------------------------------ traffic
        void TcxSpawn(TcxCfg cfg)
        {
            tcxTraffic = new Node3D(); tcxRoot.AddChild(tcxTraffic);
            float lp = 2f * tcxL;
            int per = Mathf.Clamp(cfg.carsPerLane, 1, 6);
            var black = Mat(new Color(.05f, .05f, .05f)); var glass = Mat(new Color(.12f, .17f, .22f));
            var tail = new StandardMaterial3D { AlbedoColor = new Color(.8f, .05f, .05f), EmissionEnabled = true, Emission = new Color(.9f, .05f, .05f) };
            var head = new StandardMaterial3D { AlbedoColor = new Color(1f, .95f, .7f), EmissionEnabled = true, Emission = new Color(1f, .95f, .7f) };
            Color[] cols = { new Color(.80f, .12f, .10f), new Color(.92f, .92f, .90f), new Color(.15f, .30f, .62f), new Color(.85f, .72f, .15f), new Color(.30f, .32f, .34f), new Color(.15f, .50f, .30f), new Color(.88f, .88f, .86f) };
            for (int lane = 0; lane < 4; lane++)
            {
                float spd = 8f + GD.Randf() * 5f;
                for (int k = 0; k < per; k++)
                {
                    float r = GD.Randf();
                    int kind = r < .14f ? 1 : (r < .30f ? 2 : 0);
                    var v = new TcxVeh { Lane = lane, Speed = spd, U = (k + GD.Randf() * .5f) * lp / per };
                    v.Node = TcxMakeVehicle(kind, cols[(int)(GD.Randf() * cols.Length) % cols.Length], black, glass, tail, head);
                    tcxTraffic.AddChild(v.Node); tcxVehs.Add(v);
                }
            }
            tcxRoot.AddChild(new TcxTick { Fn = TcxUpdate });
            TcxUpdate(0f);
        }

        // 0 car, 1 bus, 2 truck; the front points to -Z
        Node3D TcxMakeVehicle(int kind, Color col, Material black, Material glass, Material tail, Material head)
        {
            var nd = new Node3D();
            float len, wid;
            if (kind == 1)
            {
                len = 10f; wid = 2.5f;
                Box(nd, new Vector3(0f, 1.75f, 0f), Basis.Identity, new Vector3(2.5f, 2.7f, 10f), Mat(col));
                Box(nd, new Vector3(0f, 2.3f, 0f), Basis.Identity, new Vector3(2.52f, .9f, 8.8f), glass);
            }
            else if (kind == 2)
            {
                len = 9f; wid = 2.5f;
                Box(nd, new Vector3(0f, 1.35f, -3.4f), Basis.Identity, new Vector3(2.4f, 2.3f, 2.2f), Mat(col));
                Box(nd, new Vector3(0f, 1.9f, .7f), Basis.Identity, new Vector3(2.5f, 2.7f, 6.2f), Mat(new Color(.62f, .62f, .60f)));
            }
            else
            {
                len = 4.2f; wid = 1.8f;
                Box(nd, new Vector3(0f, .62f, 0f), Basis.Identity, new Vector3(1.8f, .7f, 4.2f), Mat(col));
                Box(nd, new Vector3(0f, 1.2f, .25f), Basis.Identity, new Vector3(1.6f, .55f, 2.2f), glass);
            }
            float half = len * .5f;
            for (int sx = -1; sx <= 1; sx += 2)
            {
                Box(nd, new Vector3(sx * (wid * .5f - .05f), .3f, -half + 1.2f), Basis.Identity, new Vector3(.25f, .6f, .6f), black);
                Box(nd, new Vector3(sx * (wid * .5f - .05f), .3f, half - 1.2f), Basis.Identity, new Vector3(.25f, .6f, .6f), black);
                Box(nd, new Vector3(sx * (wid * .5f - .3f), .75f, half + .02f), Basis.Identity, new Vector3(.35f, .18f, .05f), tail);
                Box(nd, new Vector3(sx * (wid * .5f - .3f), .75f, -half - .02f), Basis.Identity, new Vector3(.35f, .18f, .05f), head);
            }
            return nd;
        }

        void TcxUpdate(float dt)
        {
            if (tcxTraffic == null || !GodotObject.IsInstanceValid(tcxTraffic) || cam == null || paused) return;
            Vector3 cp = cam.GlobalPosition; float dx = cp.X - tcxC.X, dz = cp.Z - tcxC.Z;
            bool near = dx * dx + dz * dz < 700f * 700f;
            if (tcxTraffic.Visible != near) tcxTraffic.Visible = near;
            if (!near) return;
            float lp = 2f * tcxL;
            foreach (var v in tcxVehs)
            {
                v.U += v.Speed * dt; if (v.U >= lp) v.U -= lp;
                int dir = TcxLaneDir[v.Lane];
                float t = dir > 0 ? -tcxL + v.U : tcxL - v.U;
                float y = TcxYAt(t), slope = TcxYAt(t + .5f) - TcxYAt(t - .5f);
                Vector3 look = (tcxA * dir + Vector3.Up * (slope * dir)).Normalized();
                v.Node.Transform = new Transform3D(Basis.LookingAt(look, Vector3.Up), TcxW(t, TcxLaneB[v.Lane], y));
            }
        }

        // ------------------------------------------------------------------ trees, bushes and rocks standing where the ramps are go away
        void TcxClearInstances()
        {
            float ext = tcxTR + 3f, wide = TcxWallOut + 1.5f;
            float minX = 1e9f, maxX = -1e9f, minZ = 1e9f, maxZ = -1e9f;
            for (int i = 0; i < 4; i++)
            {
                Vector3 q = tcxC + tcxA * ((i & 1) == 0 ? -ext : ext) + tcxD * ((i & 2) == 0 ? -wide : wide);
                minX = Mathf.Min(minX, q.X); maxX = Mathf.Max(maxX, q.X); minZ = Mathf.Min(minZ, q.Z); maxZ = Mathf.Max(maxZ, q.Z);
            }
            var zone = new Aabb(new Vector3(minX, -60f, minZ), new Vector3(maxX - minX, 120f, maxZ - minZ));
            var list = new List<MultiMeshInstance3D>();
            foreach (Node ch in GetChildren()) { var m0 = ch as MultiMeshInstance3D; if (m0 != null) list.Add(m0); }
            foreach (var tl in tlsTiles)
                foreach (var gi in tl.Nodes) { var m1 = gi as MultiMeshInstance3D; if (m1 != null && GodotObject.IsInstanceValid(m1) && m1.GetParent() == null) list.Add(m1); }
            int removed = 0;
            foreach (var mmi in list)
            {
                if (mmi == null || mmi.Multimesh == null) continue;
                var mm = mmi.Multimesh;
                if (mm.TransformFormat != MultiMesh.TransformFormatEnum.Transform3D || mm.InstanceCount < 1) continue;
                Vector3 off = mmi.Position;
                var ab = mmi.GetAabb();
                if (ab.Size.LengthSquared() > .0001f)
                {
                    var g = new Aabb(ab.Position + off, ab.Size);
                    if (!g.Intersects(zone)) continue;
                }
                int cnt = mm.InstanceCount;
                for (int i = 0; i < cnt; i++)
                {
                    Transform3D tr = mm.GetInstanceTransform(i);
                    Vector3 wp = tr.Origin + off;
                    float t = TcxT(wp), b = TcxB(wp);
                    if (Mathf.Abs(b) > wide || Mathf.Abs(t) > ext || Mathf.Abs(t) < tcxTh - .5f) continue;      // the track area itself (rails, sleepers, ballast, masts) stays
                    tr.Basis = Basis.Identity.Scaled(Vector3.Zero);
                    mm.SetInstanceTransform(i, tr); removed++;
                }
            }
            if (removed > 0) GD.Print("Tunnel crossing: " + removed + " trees, bushes and stones removed from the ramp area");
        }

        // ------------------------------------------------------------------ the hole in the ground
        void TcxCutGround(EmbPart part)
        {
            float ext = tcxTR + 2f, wide = TcxCut + 1f;
            float minX = 1e9f, maxX = -1e9f, minZ = 1e9f, maxZ = -1e9f;
            for (int i = 0; i < 4; i++)
            {
                Vector3 q = tcxC + tcxA * ((i & 1) == 0 ? -ext : ext) + tcxD * ((i & 2) == 0 ? -wide : wide);
                minX = Mathf.Min(minX, q.X); maxX = Mathf.Max(maxX, q.X); minZ = Mathf.Min(minZ, q.Z); maxZ = Mathf.Max(maxZ, q.Z);
            }
            // 1. the ground plane: stamp the rectangle into the hole mask
            var img = part.tex.GetImage();
            if (img == null) { GD.PrintErr("Tunnel crossing: the ground mask cannot be read, the pit stays closed"); return; }
            int w = img.GetWidth(), h = img.GetHeight();
            int ix0 = Mathf.Max(0, (int)Mathf.Floor((minX - part.box.X) / part.cellX)), ix1 = Mathf.Min(w - 1, (int)Mathf.Ceil((maxX - part.box.X) / part.cellX));
            int iz0 = Mathf.Max(0, (int)Mathf.Floor((minZ - part.box.Y) / part.cellZ)), iz1 = Mathf.Min(h - 1, (int)Mathf.Ceil((maxZ - part.box.Y) / part.cellZ));
            for (int iz = iz0; iz <= iz1; iz++)
                for (int ix = ix0; ix <= ix1; ix++)
                {
                    float vx = part.box.X + (ix + .5f) * part.cellX - tcxC.X, vz = part.box.Y + (iz + .5f) * part.cellZ - tcxC.Z;
                    float t = vx * tcxA.X + vz * tcxA.Z, b = vx * tcxD.X + vz * tcxD.Z;
                    if (Mathf.Abs(t) <= tcxTR && Mathf.Abs(b) <= TcxCut) img.SetPixel(ix, iz, new Color(1f, 0f, 0f, 1f));
                }
            part.tex.Update(img);
            // 2. the lowered ground beside the line: cut the same rectangle out of its meshes
            foreach (var m in part.meshes)
            {
                if (m == null || !GodotObject.IsInstanceValid(m) || m.Mesh == null) continue;
                var ab = m.Mesh.GetAabb();
                if (ab.End.X < minX || ab.Position.X > maxX || ab.End.Z < minZ || ab.Position.Z > maxZ) continue;
                TcxClipMesh(m);
            }
        }

        static List<TcxV> TcxClip(List<TcxV> poly, System.Func<Vector3, float> f)
        {
            var res = new List<TcxV>();
            int n = poly.Count;
            for (int i = 0; i < n; i++)
            {
                TcxV a = poly[i], b = poly[(i + 1) % n];
                float fa = f(a.P), fb = f(b.P);
                if (fa >= 0f) res.Add(a);
                if ((fa >= 0f) != (fb >= 0f))
                {
                    float k = fa / (fa - fb);
                    res.Add(new TcxV { P = a.P.Lerp(b.P, k), N = a.N.Lerp(b.N, k).Normalized() });
                }
            }
            return res;
        }

        static void TcxEmit(SurfaceTool st, List<TcxV> poly)
        {
            if (poly.Count < 3) return;
            for (int k = 1; k + 1 < poly.Count; k++) EmbTri(st, poly[0].P, poly[k].P, poly[k + 1].P, poly[0].N, poly[k].N, poly[k + 1].N);
        }

        // keeps everything of a lowered-ground mesh that lies OUTSIDE the pit rectangle (triangles that cross its edge are cut along the edge)
        void TcxClipMesh(MeshInstance3D m)
        {
            var arr = m.Mesh.SurfaceGetArrays(0);
            Vector3[] vs = arr[(int)Mesh.ArrayType.Vertex].AsVector3Array();
            Vector3[] ns = arr[(int)Mesh.ArrayType.Normal].AsVector3Array();
            int[] ix = null;
            var iv = arr[(int)Mesh.ArrayType.Index];
            if (iv.VariantType != Variant.Type.Nil) { ix = iv.AsInt32Array(); if (ix.Length == 0) ix = null; }
            int tris = (ix != null ? ix.Length : vs.Length) / 3;
            float tr = tcxTR, bc = TcxCut;
            var st = TcxSt();
            for (int k = 0; k < tris; k++)
            {
                int i0 = ix != null ? ix[k * 3] : k * 3, i1 = ix != null ? ix[k * 3 + 1] : k * 3 + 1, i2 = ix != null ? ix[k * 3 + 2] : k * 3 + 2;
                var a = new TcxV { P = vs[i0], N = ns[i0] }; var b = new TcxV { P = vs[i1], N = ns[i1] }; var c = new TcxV { P = vs[i2], N = ns[i2] };
                float ta = TcxT(a.P), tb = TcxT(b.P), tc = TcxT(c.P), ba = TcxB(a.P), bb = TcxB(b.P), bcc = TcxB(c.P);
                bool outside = (ta > tr && tb > tr && tc > tr) || (ta < -tr && tb < -tr && tc < -tr) || (ba > bc && bb > bc && bcc > bc) || (ba < -bc && bb < -bc && bcc < -bc);
                if (outside) { EmbTri(st, a.P, b.P, c.P, a.N, b.N, c.N); continue; }
                bool inside = Mathf.Abs(ta) <= tr && Mathf.Abs(tb) <= tr && Mathf.Abs(tc) <= tr && Mathf.Abs(ba) <= bc && Mathf.Abs(bb) <= bc && Mathf.Abs(bcc) <= bc;
                if (inside) continue;
                var poly = new List<TcxV> { a, b, c };
                TcxEmit(st, TcxClip(poly, p => TcxT(p) - tr));
                TcxEmit(st, TcxClip(poly, p => -TcxT(p) - tr));
                var mid = TcxClip(TcxClip(poly, p => tr - TcxT(p)), p => tr + TcxT(p));
                TcxEmit(st, TcxClip(mid, p => TcxB(p) - bc));
                TcxEmit(st, TcxClip(mid, p => -TcxB(p) - bc));
            }
            m.Mesh = st.Commit();
        }
    }
}
