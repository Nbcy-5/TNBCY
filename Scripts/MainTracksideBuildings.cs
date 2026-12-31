using Godot;
using System.Collections.Generic;

namespace TNBCY
{
    // v5.143: houses, quarters, shops and three/four storey blocks as scenery around Secunderabad, from the start of the line to the km 2.5 post.
    //  - Models: Assets/Buildings (5 .glb files, Z-up, front on -Y). A missing file is left out; with none, nothing happens.
    //  - Every building is at least 22 m behind the nearest track, at least 9 m from the boundary walls, faces the line,
    //    and keeps away from the station building, foot over bridge, level crossings, yard stacks, hoardings and other buildings.
    //  - Art (paint, textures, taller blocks, trees, poles, compound walls) is made in code, see TracksideArt.cs.
    //  - Everything is drawn in batches (MultiMesh per TsbCell metres) and hidden with distance.
    //  - Far batches use a lighter copy of the building mesh, see MainTracksideFar.cs.
    //  - The model files are read in the background and turned into meshes one per call (TsbLoadStep), so that they do not all
    //    load in one frame. The placing (TsbBuild) is spread over frames; TsbBusy is true meanwhile.
    // Called from BushAuto twice a second.
    public partial class Main
    {
        const string TsbDir = "res://Assets/Buildings/";
        const float TsbEndS = 3265f;                       // km 2.5 post (post N stands N * 1000 + 765 m along the Down main)
        // Bigger batches mean fewer draw calls. A batch is hidden by the distance to its middle, so the far limit is
        // raised by TsbFarPad: nothing disappears sooner than it did with the old 200 m batches.
        const float TsbCell = 350f, TsbFarPad = 110f;
        const ulong TsbSliceUs = 6000UL;                   // about this much placing work per frame
        static readonly string[] TsbFiles = { "01_Trackside_Telangana_House", "02_Railway_Staff_Quarters", "03_Dense_Indian_Residential_Building",
            "04_Trackside_Indian_Shops", "05_Old_Indian_Mixed_Use_Building" };
        const int TsbBlocks = 4;                           // taller blocks made in code (TracksideArt.cs)
        sealed class TsbModel { public ArrayMesh Mesh, Light; public float HalfW, HalfD; public bool Shop; }
        // wall paints, sun faded
        static readonly Color[] TsbPaint = { new Color(.84f, .77f, .62f), new Color(.80f, .61f, .50f), new Color(.62f, .72f, .73f), new Color(.80f, .67f, .40f),
            new Color(.68f, .74f, .57f), new Color(.86f, .83f, .75f), new Color(.72f, .48f, .38f), new Color(.78f, .71f, .72f) };

        TsbModel[] tsbModels; object tsbGraph; int tsbWait; bool tsbOff, tsbBusy;
        List<TsbModel> tsbLoading; int tsbStep;
        readonly List<Node> tsbNodes = new List<Node>();
        internal bool TsbBusy => tsbBusy;

        // v5.197: milliseconds of each house building stage that had no timer. Shown on the scenery status line (MainScnStatus.cs).
        string tsbNote = "";
        void TsbLap(string name, ulong t0) { tsbNote += " " + name + " " + (Time.GetTicksUsec() - t0) / 1000UL; }

        internal void TsbTick()
        {
            if (tsbOff || tsbBusy || sc == null || sc.Graph == null || !secDone) return;
            if (ReferenceEquals(tsbGraph, sc.Graph)) return;
            tsbWait++;
            // the models load while the steps below are still waiting, one per call
            if (tsbModels == null)
            {
                try { TsbLoadStep(); }
                catch (System.Exception ex) { tsbOff = true; GD.PrintErr("Trackside buildings: " + ex.Message); }
                return;
            }
            // walls, hoardings and the two older building blocks come first (but never wait for ever)
            if (!(bwlPlanted && hrdPlaced && hrbDone) && tsbWait < 180) return;
            tsbGraph = sc.Graph;
            try
            {
                foreach (var n in tsbNodes) if (n != null && GodotObject.IsInstanceValid(n)) n.QueueFree();
                tsbNodes.Clear();
                tsbBusy = true;
                TsbBuild(sc.Graph);
            }
            catch (System.Exception ex) { tsbOff = true; tsbBusy = false; GD.PrintErr("Trackside buildings: " + ex.Message); }
        }

        // the first call asks for all files in the background; every later call makes at most one mesh
        void TsbLoadStep()
        {
            if (tsbLoading == null)
            {
                tsbLoading = new List<TsbModel>();
                foreach (var f in TsbFiles)
                {
                    string p = TsbDir + f + ".glb";
                    if (ResourceLoader.Exists(p)) ResourceLoader.LoadThreadedRequest(p);
                }
                return;
            }
            if (tsbStep < TsbFiles.Length)
            {
                string f = TsbFiles[tsbStep], path = TsbDir + f + ".glb";
                bool there = ResourceLoader.Exists(path);
                if (there && ResourceLoader.LoadThreadedGetStatus(path) == ResourceLoader.ThreadLoadStatus.InProgress) return;   // still reading: next call
                tsbStep++;
                if (!there) return;
                try
                {
                    var ps = ResourceLoader.LoadThreadedGet(path) as PackedScene;
                    if (ps == null) ps = GD.Load<PackedScene>(path);
                    if (ps == null) return;
                    Node root = ps.Instantiate(); if (root == null) return;
                    try { TsbAdd(tsbLoading, TsbArt.FromModel(root), f.Contains("Shops")); }
                    finally { root.Free(); }
                }
                catch (System.Exception ex) { GD.PrintErr("Building model " + f + ": " + ex.Message); }
                return;
            }
            switch (tsbStep - TsbFiles.Length)
            {
                case 0: TsbAdd(tsbLoading, TsbArt.Block(0, 3, 12f, 8f), false); break;     // flats with balconies
                case 1: TsbAdd(tsbLoading, TsbArt.Block(1, 3, 11f, 8f), true); break;      // shops with homes above
                case 2: TsbAdd(tsbLoading, TsbArt.Block(2, 4, 11f, 8f), false); break;     // old apartments, four storeys
                default: TsbAdd(tsbLoading, TsbArt.Block(2, 3, 9f, 7f), false); break;
            }
            tsbStep++;
            if (tsbStep >= TsbFiles.Length + TsbBlocks) tsbModels = tsbLoading.ToArray();
        }

        static void TsbAdd(List<TsbModel> list, ArrayMesh am, bool shop)
        {
            if (am.GetSurfaceCount() == 0) return;
            var bb = am.GetAabb();
            list.Add(new TsbModel { Mesh = am, Light = TsbLightMesh(am), Shop = shop, HalfW = Mathf.Max(-bb.Position.X, bb.End.X), HalfD = Mathf.Max(-bb.Position.Z, bb.End.Z) });
        }

        // one batch = one mesh in one TsbCell cell
        sealed class TsbBatch { public Mesh Mesh; public float Far; public List<Transform3D> T = new List<Transform3D>(); public List<Color> C = new List<Color>(); }
        readonly Dictionary<string, TsbBatch> tsbBatches = new Dictionary<string, TsbBatch>();
        void TsbPut(Mesh mesh, float far, Transform3D t, Color paint = default)
        {
            string key = mesh.GetInstanceId() + "|" + ScKey(t.Origin.X, t.Origin.Z, TsbCell);
            TsbBatch b; if (!tsbBatches.TryGetValue(key, out b)) tsbBatches[key] = b = new TsbBatch { Mesh = mesh, Far = far };
            b.T.Add(t); b.C.Add(paint);
        }

        // true when no track is within minD of p (minD up to 36 m; grid = BwlTrackGrid, 12 m cells)
        static bool TsbClear(Dictionary<long, List<Vector3>> g, Vector3 p, float minD)
        {
            int cx = Mathf.FloorToInt(p.X / 12f), cz = Mathf.FloorToInt(p.Z / 12f); float m2 = minD * minD;
            for (int dx = -3; dx <= 3; dx++)
                for (int dz = -3; dz <= 3; dz++)
                {
                    List<Vector3> l; if (!g.TryGetValue(ScKeyI(cx + dx, cz + dz), out l)) continue;
                    foreach (var q in l) { float ex = q.X - p.X, ez = q.Z - p.Z; if (ex * ex + ez * ez < m2) return false; }
                }
            return true;
        }

        async void TsbBuild(object graph)
        {
            try
            {
                tsbNote = "Houses ms:";
                ulong lap = Time.GetTicksUsec();
                TStation stn = null;
                foreach (var st in sc.Graph.Stations)
                    if (st != null && st.Edge != null && !st.Edge.Virtual && RTIsSec(st) && st.Edge.Id == "d0") { stn = st; break; }
                if (stn == null) return;

                // the Down main from the start of the line to the km 2.5 post, one point every 5 m
                var line = new List<BwlPt>(); var onD0 = new List<float>();
                TEdge e = stn.Edge; float s = 0f;
                for (float total = 0f; total <= TsbEndS; total += 5f)
                {
                    while (e != null && s > e.Length)
                    {
                        s -= e.Length; TEdge next = null;
                        if (e.To != null)
                            foreach (var o in e.To.Outs) if (o != null && !o.Virtual && !o.Crossover && !o.Turnout && o.Dir == 'D') { next = o; break; }
                        e = next ?? BwlNext(e);
                    }
                    if (e == null)      // the platform line ends in a buffer stop: go straight on until a Down line is beside us again
                    {
                        if (line.Count == 0) break;
                        var last = line[line.Count - 1];
                        Vector3 ahead = last.P + last.D * 5f;
                        foreach (var o in sc.Graph.Edges.Values)
                        {
                            if (o.Virtual || o.Crossover || o.Dir != 'D') continue;
                            for (float u = 0f; u < o.Length - 100f && e == null; u += 10f)
                            {
                                Vector3 q = o.PosAt(u); q.Y = 0f;
                                if (q.DistanceTo(ahead) < 25f) { e = o; s = u; }
                            }
                            if (e != null) break;
                        }
                        if (e == null) { line.Add(new BwlPt { P = ahead, D = last.D }); onD0.Add(-1f); continue; }
                    }
                    Vector3 p = e.PosAt(s), d = e.DirAt(s); p.Y = 0f; d.Y = 0f;
                    line.Add(new BwlPt { P = p, D = d.LengthSquared() < 1e-6f ? Vector3.Forward : d.Normalized() });
                    onD0.Add(e == stn.Edge ? s : -1f);
                    s += 5f;
                }
                TsbLap("line", lap);
                if (!await BushFrame(graph)) return;

                lap = Time.GetTicksUsec();
                float lo, b0, b1; SbmPlan(stn, out lo, out b0, out b1);
                float platSide = stn.Side == "L" ? -1f : 1f;
                var grid = BwlTrackGrid();
                TsbLap("grid", lap);
                if (!await BushFrame(graph)) return;
                lap = Time.GetTicksUsec();
                var xings = BushCrossings(); var stacks = BushStacks();
                var placed = new List<Vector4>();               // x, z, radius
                tsbBatches.Clear();
                TsbLap("lists", lap);
                if (!await BushFrame(graph)) return;
                lap = Time.GetTicksUsec();
                Mesh wallMesh = TsbArt.Compound(), pole = TsbArt.Pole(), wire = TsbArt.Wire(), coconut = TsbArt.Coconut(), neem = TsbArt.Neem();
                TsbLap("meshes", lap);
                if (!await BushFrame(graph)) return;
                var rng = new RandomNumberGenerator { Seed = 5140 };
                // 0-4 the model files, 5 flats, 6 shop house, 7 old apartments, 8 small block
                int[] behindWall = { 0, 1, 2, 5, 7, 2, 5, 8 }, open = { 3, 4, 6, 0, 5, 6, 8 };
                int count = 0;
                ulong slice = Time.GetTicksUsec();

                for (int side = -1; side <= 1; side += 2)
                {
                    float next = 2f; int left = rng.RandiRange(3, 6);
                    for (int i = 0; i < line.Count && count < 220; i++)
                    {
                        if (i < next) continue;
                        if (Time.GetTicksUsec() - slice > TsbSliceUs)
                        {
                            EmbTime("houses, placing", slice);
                            if (!await BushFrame(graph)) return;
                            slice = Time.GetTicksUsec();
                        }
                        Vector3 d = line[i].D, away = Right(d) * side;
                        bool wallNear = false;
                        for (float l = 4f; l <= 60f && !wallNear; l += 6f) wallNear = BushNear(bwlWallPts, line[i].P + away * l, 8f);
                        int[] pick = wallNear ? behindWall : open;
                        int mi = pick[rng.RandiRange(0, pick.Length - 1)] % tsbModels.Length;
                        var m = tsbModels[mi];
                        float scale = rng.RandfRange(1.0f, 1.12f), hw = m.HalfW * scale, hd = m.HalfD * scale;
                        float setback = (wallNear ? 22f : 25f);
                        // behind the station building and its forecourt
                        bool atStation = side == (int)platSide && onD0[i] >= b0 - 20f && onD0[i] >= 0f && onD0[i] <= b1 + 20f;
                        float extra = rng.RandfRange(0f, 12f);
                        for (float lat = (atStation ? 60f : setback) + hd + extra; lat <= 120f; lat += 4f)
                        {
                            Vector3 c = line[i].P + away * lat;
                            if (!TsbFree(grid, c, d, away, hw, hd, setback, xings, stacks, placed)) continue;
                            c.Y = -EmbDepthAt(c);
                            Vector3 z = -away, x = Vector3.Up.Cross(z).Normalized();
                            var bs = new Basis(x * scale, Vector3.Up * scale, z * scale);
                            Color paint = TsbPaint[rng.RandiRange(0, TsbPaint.Length - 1)].SrgbToLinear(); paint.A = 1f;
                            TsbPut(m.Mesh, 700f, new Transform3D(bs, c), paint);
                            placed.Add(new Vector4(c.X, c.Z, Mathf.Max(hw, hd), 0f));
                            hrdZones.Add(new HrdZone { C = c, Along = d, Away = away, HA = hw + 1f, A0 = -hd - 1f, A1 = hd + 1f });
                            count++;
                            // compound wall and gate in front of homes
                            if (!m.Shop && rng.Randf() < .8f)
                            {
                                Vector3 q = c - away * (hd + 1f); float half = hw + .4f;
                                if (TsbSpot(grid, q, 19f, 4f) && TsbSpot(grid, q + d * half, 19f, 4f) && TsbSpot(grid, q - d * half, 19f, 4f))
                                    TsbPut(wallMesh, 350f, new Transform3D(new Basis(x * (half / 5f), Vector3.Up, z), q));
                            }
                            // trees behind and beside
                            for (int t = 0; t < 2; t++)
                            {
                                if (rng.Randf() > .65f) continue;
                                Vector3 q = c + away * (hd + rng.RandfRange(2.5f, 8f)) + d * rng.RandfRange(-hw - 2f, hw + 2f);
                                if (!TsbSpot(grid, q, 19f, 4f) || !TsbOpen(placed, q, 1.5f) || PfFobZone(q) || BushNear(xings, q, 14f)) continue;
                                float ts = rng.RandfRange(.85f, 1.2f);
                                TsbPut(rng.Randf() < .45f ? coconut : neem, 600f, new Transform3D(new Basis(Vector3.Up, rng.Randf() * Mathf.Tau).Scaled(Vector3.One * ts), q));
                                placed.Add(new Vector4(q.X, q.Z, .5f, 0f));
                            }
                            next = i + (hw * 2f + rng.RandfRange(2f, 8f)) / 5f;
                            if (--left <= 0) { next += rng.RandfRange(8f, 16f); left = rng.RandiRange(3, 6); }     // open gap between clusters
                            break;
                        }
                    }
                }
                if (!await BushFrame(graph)) return;
                slice = Time.GetTicksUsec();

                // electric poles with wires between the line and the buildings
                for (int side = -1; side <= 1; side += 2)
                {
                    Vector3? last = null;
                    for (int i = 0; i < line.Count; i += 7)
                    {
                        if (Time.GetTicksUsec() - slice > TsbSliceUs)
                        {
                            EmbTime("houses, poles", slice);
                            if (!await BushFrame(graph)) return;
                            slice = Time.GetTicksUsec();
                        }
                        Vector3 away = Right(line[i].D) * side; Vector3? at = null;
                        for (float lat = 19.5f; lat <= 27f && at == null; lat += 2.5f)
                        {
                            Vector3 q = line[i].P + away * lat;
                            if (TsbSpot(grid, q, 19f, 3f) && TsbOpen(placed, q, 0f) && !PfFobZone(q) && !BushNear(xings, q, 14f)) at = q;
                        }
                        if (at != null)
                        {
                            Vector3 q = at.Value, x = line[i].D;
                            TsbPut(pole, 320f, new Transform3D(new Basis(x, Vector3.Up, x.Cross(Vector3.Up)), q));
                            if (last != null)
                            {
                                Vector3 span = q - last.Value; float len = span.Length();
                                if (len < 50f && len > 1f && TsbClear(grid, last.Value + span * .5f, 17f))
                                {
                                    Vector3 u = span / len;
                                    TsbPut(wire, 320f, new Transform3D(new Basis(span, Vector3.Up, u.Cross(Vector3.Up)), last.Value));
                                }
                            }
                        }
                        last = at;
                    }
                }
                if (!await BushFrame(graph)) return;
                slice = Time.GetTicksUsec();

                foreach (var b in tsbBatches.Values)
                {
                    if (Time.GetTicksUsec() - slice > TsbSliceUs)
                    {
                        EmbTime("houses, batches", slice);
                        if (!await BushFrame(graph)) return;
                        slice = Time.GetTicksUsec();
                    }
                    var mm = new MultiMesh { TransformFormat = MultiMesh.TransformFormatEnum.Transform3D, UseCustomData = true, Mesh = b.Mesh };
                    mm.InstanceCount = b.T.Count;
                    // the node stands in the middle of its items, so that the distance limit is measured from there
                    Vector3 mid = Vector3.Zero; foreach (var t in b.T) mid += t.Origin; mid /= b.T.Count;
                    for (int i = 0; i < b.T.Count; i++) { var t = b.T[i]; t.Origin -= mid; mm.SetInstanceTransform(i, t); mm.SetInstanceCustomData(i, b.C[i]); }
                    var node = new MultiMeshInstance3D { Multimesh = mm, Position = mid, VisibilityRangeEnd = b.Far + TsbFarPad, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off };
                    AddChild(node); tsbNodes.Add(node);
                    TsbDistant(node, b.Mesh);
                }
                if (!await BushFrame(graph)) return;
                lap = Time.GetTicksUsec();
                hrdSeen.Clear();                    // trees and bushes are checked again against the new buildings
                RefreshVisibilityAnchors();
                TsbLap("end", lap);
                GD.Print("Trackside buildings: " + count + " placed");
            }
            catch (System.Exception ex) { tsbOff = true; GD.PrintErr("Trackside buildings: " + ex.Message); }
            finally { tsbBusy = false; }
        }

        // a free spot for small things: clear of the tracks and boundary walls / not inside a building
        bool TsbSpot(Dictionary<long, List<Vector3>> grid, Vector3 p, float track, float wall)
        {
            p.Y = 0f; return TsbClear(grid, p, track) && !BushNear(bwlWallPts, p, wall);
        }
        static bool TsbOpen(List<Vector4> placed, Vector3 p, float more)
        {
            foreach (var q in placed) { float ex = q.X - p.X, ez = q.Y - p.Z, min = q.Z + more; if (ex * ex + ez * ez < min * min) return false; }
            return true;
        }

        // nine points of the footprint are clear of tracks, walls, crossings, stacks, the foot over bridge and other buildings
        bool TsbFree(Dictionary<long, List<Vector3>> grid, Vector3 c, Vector3 along, Vector3 away, float hw, float hd, float setback,
            List<Vector3> xings, List<Vector3> stacks, List<Vector4> placed)
        {
            float r = Mathf.Max(hw, hd);
            foreach (var q in placed) { float ex = q.X - c.X, ez = q.Y - c.Z, min = q.Z + r + 1.5f; if (ex * ex + ez * ez < min * min) return false; }
            if (BushNear(xings, c, 35f) || BushNear(stacks, c, 14f)) return false;
            for (int i = -1; i <= 1; i++)
                for (int k = -1; k <= 1; k++)
                {
                    Vector3 q = c + along * (i * hw) + away * (k * hd); q.Y = 0f;
                    if (!TsbClear(grid, q, setback) || BushNear(bwlWallPts, q, 9f) || PfFobZone(q) || HrdInZone(q, 10f)) return false;
                }
            return true;
        }
    }
}
