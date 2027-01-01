using Godot;
using System.Collections.Generic;
using System.Threading.Tasks;

namespace TNBCY
{
    // v5.125: advertising hoardings ("boardings") beside the tracks, and a clearance sweep that keeps plants off the track (Moula Ali fix).
    //  - Models: Assets/Boardings/IR_Airtel.glb, IR_V.glb, ir_zomato.glb (flat 6.5 x 4 m board with a frame behind it). If a file is missing that board is simply not used.
    //  - Secunderabad: boards stand against the boundary walls of MainBoundaryWall.cs (platform-side extensions and the far yard wall), one every 50 m.
    //  - Moula Ali, Charlapalli, Ghatkesar: on both sides of the line, beyond the platform back / beyond the outermost track, one every 52 m along the platform.
    //    Each board stands in front of a short new boundary wall (3 pieces of 10 m, the same wall as at Secunderabad). Never at level crossings or yard stacks.
    //  - Random places: about 34 boards 9 - 24 m from the line elsewhere on the route (a third of them in front of a wall).
    //  - Track clearance: every 3 s (until the scenery is complete) the plants of the Forest HD pack and of the older scenery are checked against the true track
    //    centre lines. A tree, shrub or tall grass whose centre is too close to a track is removed (small weeds are kept, but not on the rail heads),
    //    and so is every plant inside the footprint of a board. This fixes the shrub / grass lying on the track at Moula Ali (the weeds of one track
    //    used to land on a track that branches off close beside it, and late planted shrubs were not tested against the loop lines).
    //  - v5.202: the board places are worked out at once (as before), but the board models are made a few per frame. The model files are read in the background.
    // Every step has its own try / catch; nothing happens if a file or a helper is missing.
    public partial class Main
    {
        sealed class HrdDef { public string F; public PackedScene Ps; public float Cx, Cz, Back; }
        struct HrdZone { public Vector3 C, Along, Away; public float HA, A0, A1; }
        struct HrdSpawn { public HrdDef D; public Vector3 P, Away; public float Scale; }

        const string HrdDir = "res://Assets/Boardings/";
        static readonly string[] HrdFiles = { "IR_Airtel", "IR_V", "ir_zomato" };
        const int HrdPerFrame = 2;                  // boards made in one frame

        bool hrdScheduled, hrdPlaced, hrdPending; int hrdTries, hrdPick, hrdGen; object hrdGraph;
        HrdDef[] hrdDefs;
        ArrayMesh hrdWallMesh; StandardMaterial3D hrdWallMat;
        Dictionary<long, List<Vector4>> hrdSegs;
        readonly Dictionary<ulong, int> hrdCls = new Dictionary<ulong, int>();
        readonly HashSet<ulong> hrdSeen = new HashSet<ulong>();
        readonly List<Node> hrdNodes = new List<Node>();
        readonly List<HrdZone> hrdZones = new List<HrdZone>();
        readonly Queue<HrdSpawn> hrdQueue = new Queue<HrdSpawn>();
        readonly HashSet<string> hrdAsked = new HashSet<string>();
        string hrdNote = "";                        // shown on the scenery status line (MainScnStatus.cs)

        // ------------------------------------------------------------------ scheduling
        void HrdSchedule()
        {
            if (hrdScheduled) return; hrdScheduled = true;
            try
            {
                foreach (var f in HrdFiles)
                {
                    string path = HrdDir + f + ".glb";
                    if (ResourceLoader.Exists(path) && ResourceLoader.LoadThreadedRequest(path) == Error.Ok) hrdAsked.Add(path);
                }
            }
            catch (System.Exception ex) { GD.PrintErr("Hoarding preload: " + ex.Message); }
            HrdWait(2.0);
        }

        void HrdWait(double sec)
        {
            var tree = GetTree(); if (tree == null) return;
            tree.CreateTimer(sec).Timeout += HrdPoll;
        }

        void HrdPoll()
        {
            if (!GodotObject.IsInstanceValid(this) || !IsInsideTree()) return;
            hrdTries++;
            try
            {
                bool ready = sc != null && sc.Graph != null && secDone && hrdTries >= 12 && (embReady || embGiveUp || hrdTries > 60) && (bwlPlanted || hrdTries > 90);
                if (ready)
                {
                    if (hrdGraph != null && !ReferenceEquals(hrdGraph, sc.Graph)) { HrdClear(); hrdPlaced = false; }
                    if (!hrdPlaced) { hrdPlaced = true; hrdGraph = sc.Graph; try { HrdBuildAll(); } catch (System.Exception ex) { GD.PrintErr("Hoardings: " + ex.Message); } }
                    HrdSweep();
                }
            }
            catch (System.Exception ex) { GD.PrintErr("Hoardings sweep: " + ex.Message); }
            if (hrdTries < 600) HrdWait(hrdPending ? 0.2 : 3.0);
        }

        void HrdClear()
        {
            hrdGen++; hrdQueue.Clear();
            foreach (var n in hrdNodes)
            {
                if (n == null || !GodotObject.IsInstanceValid(n)) continue;
                var g = n as GeometryInstance3D; if (g != null) ScDrop(g); else n.QueueFree();
            }
            hrdNodes.Clear(); hrdZones.Clear(); hrdSeen.Clear(); hrdSegs = null;
        }

        // ------------------------------------------------------------------ model loading
        void HrdLoad()
        {
            if (hrdDefs != null) return;
            var l = new List<HrdDef>();
            foreach (var f in HrdFiles)
            {
                try
                {
                    string path = HrdDir + f + ".glb";
                    if (!ResourceLoader.Exists(path)) continue;
                    PackedScene ps = null;
                    if (hrdAsked.Remove(path)) ps = ResourceLoader.LoadThreadedGet(path) as PackedScene;
                    if (ps == null) ps = GD.Load<PackedScene>(path);
                    if (ps == null) continue;
                    Node root = ps.Instantiate(); if (root == null) continue;
                    try
                    {
                        var d = new HrdDef { F = f, Ps = ps, Back = 1f };
                        bool got = false; HrdFace(root, root, d, ref got);
                        if (got) l.Add(d);
                    }
                    finally { try { root.Free(); } catch (System.Exception) { } }
                }
                catch (System.Exception ex) { GD.PrintErr("Hoarding model " + f + ": " + ex.Message); }
            }
            hrdDefs = l.ToArray();
        }

        // finds the textured board face (its centre in x and its plane in z) and on which side of it the frame stands
        static void HrdFace(Node root, Node n, HrdDef d, ref bool got)
        {
            var mi = n as MeshInstance3D;
            if (mi != null && mi.Mesh != null && mi.Mesh.GetSurfaceCount() > 0)
            {
                Transform3D xf = Transform3D.Identity; Node cur = mi;
                while (cur != null) { var n3 = cur as Node3D; if (n3 != null) xf = n3.Transform * xf; if (ReferenceEquals(cur, root)) break; cur = cur.GetParent(); }
                float fz = 0f; int fc = 0;
                for (int s = 0; s < mi.Mesh.GetSurfaceCount(); s++)
                {
                    var bm = mi.Mesh.SurfaceGetMaterial(s) as BaseMaterial3D; if (bm == null) bm = mi.GetActiveMaterial(s) as BaseMaterial3D;
                    var arr = mi.Mesh.SurfaceGetArrays(s);
                    Vector3[] v = arr[(int)Mesh.ArrayType.Vertex].AsVector3Array();
                    if (v == null || v.Length < 3) continue;
                    bool textured = bm != null && bm.AlbedoTexture != null;
                    float x0 = 1e9f, x1 = -1e9f, zs = 0f;
                    foreach (var q in v) { Vector3 w = xf * q; if (w.X < x0) x0 = w.X; if (w.X > x1) x1 = w.X; zs += w.Z; }
                    if (textured && !got) { d.Cx = (x0 + x1) * .5f; d.Cz = zs / v.Length; got = true; }
                    else if (!textured) { fz += zs / v.Length; fc++; }
                }
                if (got && fc > 0) d.Back = (fz / fc - d.Cz) >= 0f ? 1f : -1f;
                if (got) return;
            }
            foreach (Node ch in n.GetChildren()) { HrdFace(root, ch, d, ref got); if (got) return; }
        }

        static void HrdRange(Node n, float end)
        {
            var g = n as GeometryInstance3D;
            if (g != null) { g.VisibilityRangeEnd = end; g.CastShadow = GeometryInstance3D.ShadowCastingSetting.Off; }
            foreach (Node ch in n.GetChildren()) HrdRange(ch, end);
        }

        // faceP = point on the ground where the middle of the board face stands, away = horizontal unit vector pointing away from the track (the frame is behind the face)
        Node3D HrdMake(HrdDef d, Vector3 faceP, Vector3 away, float scale)
        {
            Vector3 zA = away * d.Back; Vector3 xA = Vector3.Up.Cross(zA).Normalized();
            var bs = new Basis(xA * scale, Vector3.Up * scale, zA * scale);
            Vector3 org = faceP - bs * new Vector3(d.Cx, 0f, d.Cz);
            var node = d.Ps.Instantiate() as Node3D; if (node == null) return null;
            node.Transform = new Transform3D(bs, org);
            AddChild(node); HrdRange(node, 520f);
            return node;
        }

        // ------------------------------------------------------------------ placement
        // c = point on the track line, d = unit vector along the track, away = unit vector away from the track, t = distance from the track to the front of the wall
        bool HrdPlace(Vector3 c, Vector3 d, Vector3 away, float t, bool wall, float scale, List<Vector3> placed, List<Transform3D> walls, float minSep)
        {
            Vector3 front = c + away * t; front.Y = 0f;
            foreach (var q in placed) { float ex = q.X - front.X, ez = q.Z - front.Z; if (ex * ex + ez * ez < minSep * minSep) return false; }
            front.Y = -EmbDepthAt(front);
            var def = hrdDefs[hrdPick++ % hrdDefs.Length];
            hrdQueue.Enqueue(new HrdSpawn { D = def, P = front - away * .2f, Away = away, Scale = scale });    // made by HrdSpawnBoards
            placed.Add(front);
            if (wall)
            {
                var wb = new Basis(away, Vector3.Up, away.Cross(Vector3.Up));
                for (int k = -1; k <= 1; k++) { Vector3 wp = front + d * (k * 10f); wp.Y = -EmbDepthAt(wp); walls.Add(new Transform3D(wb, wp)); }
            }
            hrdZones.Add(new HrdZone { C = front, Along = d, Away = away, HA = 3.6f * scale, A0 = -1.0f, A1 = wall ? 2.8f : 2.4f });
            return true;
        }

        // the point p and four more along the wall line are at least minD from every track
        bool HrdLineClear(Dictionary<long, List<Vector3>> grid, Vector3 p, Vector3 d, float minD, float half)
        {
            for (int k = -2; k <= 2; k++) { Vector3 q = p + d * (k * half * .5f); q.Y = 0f; if (!BwlGridClear(grid, q, minD)) return false; }
            return true;
        }

        bool HrdBlockedLine(Dictionary<long, List<FstOb>> obs, Vector3 p, Vector3 d, float half)
        {
            for (int k = -2; k <= 2; k++) { Vector3 q = p + d * (k * half * .5f); if (FstBlocked(obs, q.X, q.Z)) return true; }
            return false;
        }

        static float HrdNearest(Dictionary<long, List<Vector3>> g, Vector3 p, out Vector3 best)
        {
            best = p; float bd = 1e12f; int cx = Mathf.FloorToInt(p.X / 12f), cz = Mathf.FloorToInt(p.Z / 12f);
            for (int dx = -1; dx <= 1; dx++)
                for (int dz = -1; dz <= 1; dz++)
                {
                    List<Vector3> l; if (!g.TryGetValue(ScKeyI(cx + dx, cz + dz), out l)) continue;
                    foreach (var q in l) { float ex = q.X - p.X, ez = q.Z - p.Z, d2 = ex * ex + ez * ez; if (d2 < bd) { bd = d2; best = q; } }
                }
            return bd > 1e11f ? 99f : Mathf.Sqrt(bd);
        }

        void HrdBuildAll()
        {
            ulong start = Godot.Time.GetTicksMsec();
            hrdZones.Clear(); hrdQueue.Clear(); hrdGen++;
            HrdLoad();
            if (hrdDefs == null || hrdDefs.Length == 0) { GD.Print("Hoardings: no models in " + HrdDir + " (copy the .glb files there), no boards placed"); return; }
            var grid = BwlTrackGrid();
            var obs = new Dictionary<long, List<FstOb>>();
            try
            {
                foreach (var x in BushCrossings()) FstObAdd(obs, x.X, x.Z, 34f);
                foreach (var a in BushStacks()) FstObAdd(obs, a.X, a.Z, 12f);
            }
            catch (System.Exception ex) { GD.PrintErr("Hoardings obstacles: " + ex.Message); }
            var placed = new List<Vector3>(); var walls = new List<Transform3D>();
            int nSec = 0, nStn = 0, nRnd = 0;
            try { nSec = HrdSecWalls(grid, placed, walls); } catch (System.Exception ex) { GD.PrintErr("Hoardings Secunderabad: " + ex.Message); }
            try { nStn = HrdStations(grid, obs, placed, walls); } catch (System.Exception ex) { GD.PrintErr("Hoardings stations: " + ex.Message); }
            try { nRnd = HrdRandom(grid, obs, placed, walls); } catch (System.Exception ex) { GD.PrintErr("Hoardings random: " + ex.Message); }
            hrdSeen.Clear();          // the plants are checked again against the new boards
            GD.Print("Hoardings: " + nSec + " on the Secunderabad walls, " + nStn + " at stations, " + nRnd + " at random places, " + walls.Count + " new wall pieces");
            HrdSpawnBoards(walls, Godot.Time.GetTicksMsec() - start);
        }

        // waits one frame; false when the drive has ended or the boards were cleared meanwhile
        async Task<bool> HrdFrame(int gen)
        {
            var tree = GetTree(); if (tree == null) return false;
            await ToSignal(tree, SceneTree.SignalName.ProcessFrame);
            return GodotObject.IsInstanceValid(this) && IsInsideTree() && gen == hrdGen;
        }

        static int HrdCount(Node n)
        {
            int c = 1; foreach (Node ch in n.GetChildren()) c += HrdCount(ch);
            return c;
        }

        // makes the board models a few per frame, then the new wall pieces
        async void HrdSpawnBoards(List<Transform3D> walls, ulong listMs)
        {
            int gen = hrdGen;
            try
            {
                int boards = hrdQueue.Count, nodes = 0; ulong worst = 0;
                hrdNote = "Boards: list " + listMs + " ms, making " + boards;
                while (hrdQueue.Count > 0)
                {
                    if (!await HrdFrame(gen)) return;
                    ulong t0 = Godot.Time.GetTicksMsec();
                    for (int k = 0; k < HrdPerFrame && hrdQueue.Count > 0; k++)
                    {
                        var b = hrdQueue.Dequeue();
                        var node = HrdMake(b.D, b.P, b.Away, b.Scale);
                        if (node == null) continue;
                        hrdNodes.Add(node); nodes += HrdCount(node);
                    }
                    ulong used = Godot.Time.GetTicksMsec() - t0;
                    if (used > worst) worst = used;
                }
                if (!await HrdFrame(gen)) return;
                try { HrdSpawnWalls(walls); } catch (System.Exception ex) { GD.PrintErr("Hoardings walls: " + ex.Message); }
                if (!await HrdFrame(gen)) return;
                ulong a0 = Godot.Time.GetTicksMsec();
                try { RefreshVisibilityAnchors(); } catch (System.Exception ex) { GD.PrintErr("Hoardings anchors: " + ex.Message); }
                hrdNote = "Boards: list " + listMs + " ms, made " + boards + " (" + nodes + " nodes), worst " + worst + " ms, anchors " + (Godot.Time.GetTicksMsec() - a0) + " ms";
            }
            catch (System.Exception ex) { GD.PrintErr("Hoarding boards: " + ex.Message); }
        }

        // Secunderabad: boards against the wall pieces of MainBoundaryWall.cs (every 5th piece = 50 m)
        int HrdSecWalls(Dictionary<long, List<Vector3>> grid, List<Vector3> placed, List<Transform3D> walls)
        {
            int n = 0, cnt = bwlWallPts.Count;
            for (int i = 1; i + 1 < cnt; i += 5)
            {
                Vector3 a = bwlWallPts[i - 1], b = bwlWallPts[i], c2 = bwlWallPts[i + 1];
                float l1 = (b - a).Length(), l2 = (c2 - b).Length();
                if (l1 < 8f || l1 > 12.5f || l2 < 8f || l2 > 12.5f) continue;
                Vector3 along = c2 - a; along.Y = 0f; if (along.LengthSquared() < 1f) continue; along = along.Normalized();
                Vector3 away = along.Cross(Vector3.Up).Normalized();
                Vector3 q; float dq = HrdNearest(grid, b, out q); if (dq > 20f) continue;
                Vector3 toW = b - q; toW.Y = 0f;
                if (toW.Dot(away) < 0f) away = -away;
                if (PfFobZone(b)) continue;
                if (HrdPlace(b, along, away, 0f, false, .9f, placed, walls, 40f)) n++;
            }
            return n;
        }

        // other stations: both sides of the line, beyond the platform back (station side) or beyond the outermost track, in front of a new short wall
        int HrdStations(Dictionary<long, List<Vector3>> grid, Dictionary<long, List<FstOb>> obs, List<Vector3> placed, List<Transform3D> walls)
        {
            int n = 0;
            foreach (var st in sc.Graph.Stations)
            {
                if (st == null || st.Edge == null || st.Edge.Virtual || RTIsSec(st)) continue;
                var e = st.Edge; if (e.Id != null && e.Id.StartsWith("r~", System.StringComparison.Ordinal)) continue;
                float stnSide = st.Side == "L" ? -1f : 1f;
                for (int side = -1; side <= 1; side += 2)
                {
                    bool onStn = (float)side == stnSide;
                    for (float s = st.Offset - 580f; s <= st.Offset + 30f; s += 52f)
                    {
                        if (s < 20f || s > e.Length - 20f) continue;
                        Vector3 c = e.PosAt(s); c.Y = 0f; Vector3 d = e.DirAt(s); d.Y = 0f;
                        if (d.LengthSquared() < 1e-6f) continue; d = d.Normalized();
                        Vector3 away = Right(d) * side;
                        float t0 = onStn ? SecEdge + SecW + 1.2f : 6.0f, t = -1f;
                        for (float tt = t0; tt <= 42f; tt += .5f)
                        {
                            Vector3 p = c + away * tt;
                            if (HrdLineClear(grid, p, d, 6.0f, 30f) && !HrdBlockedLine(obs, p, d, 30f) && !PfFobZone(p)) { t = tt; break; }
                        }
                        if (t < 0f) continue;
                        if (HrdPlace(c, d, away, t, true, .92f, placed, walls, 30f)) n++;
                    }
                }
            }
            return n;
        }

        // random places along the whole route (not on the yard tracks, not within 200 m of a station)
        int HrdRandom(Dictionary<long, List<Vector3>> grid, Dictionary<long, List<FstOb>> obs, List<Vector3> placed, List<Transform3D> walls)
        {
            var pool = new List<TEdge>(); var stn = new List<Vector3>();
            foreach (var ed in sc.Graph.Edges.Values)
                if (ed != null && !ed.Virtual && ed.Length > 300f && PfNo(ed.Id) == 0 && !(ed.Id != null && ed.Id.StartsWith("r~", System.StringComparison.Ordinal))) pool.Add(ed);
            foreach (var st in sc.Graph.Stations)
                if (st != null && st.Edge != null && !st.Edge.Virtual) { Vector3 q = st.Edge.PosAt(Mathf.Clamp(st.Offset, 0f, st.Edge.Length)); q.Y = 0f; stn.Add(q); }
            if (pool.Count == 0) return 0;
            var rng = new RandomNumberGenerator { Seed = 5125 };
            int made = 0;
            for (int tries = 0; tries < 6000 && made < 34; tries++)
            {
                var e = pool[rng.RandiRange(0, pool.Count - 1)];
                float s = rng.RandfRange(40f, e.Length - 40f);
                Vector3 c = e.PosAt(s); c.Y = 0f; Vector3 d = e.DirAt(s); d.Y = 0f;
                if (d.LengthSquared() < 1e-6f) continue; d = d.Normalized();
                float side = rng.Randf() < .5f ? -1f : 1f; Vector3 away = Right(d) * side;
                float t = rng.RandfRange(9f, 24f); Vector3 p = c + away * t;
                bool nearStn = false;
                foreach (var q in stn) { float ex = q.X - p.X, ez = q.Z - p.Z; if (ex * ex + ez * ez < 200f * 200f) { nearStn = true; break; } }
                if (nearStn) continue;
                if (!HrdLineClear(grid, p, d, 7.5f, 16f) || HrdBlockedLine(obs, p, d, 30f)) continue;
                bool wall = rng.Randf() < .34f && HrdLineClear(grid, p, d, 7.5f, 30f);
                if (HrdPlace(c, d, away, t, wall, rng.RandfRange(.9f, 1.15f), placed, walls, 110f)) made++;
            }
            return made;
        }

        void HrdSpawnWalls(List<Transform3D> walls)
        {
            if (walls.Count == 0) return;
            if (hrdWallMesh == null) hrdWallMesh = BwlMakeWall();
            if (hrdWallMat == null) hrdWallMat = new StandardMaterial3D { AlbedoColor = Colors.White, VertexColorUseAsAlbedo = true, Roughness = .95f, Metallic = 0f, CullMode = BaseMaterial3D.CullModeEnum.Disabled };
            var cells = new Dictionary<long, List<Transform3D>>();
            foreach (var w in walls)
            {
                long ck = ScKey(w.Origin.X, w.Origin.Z, 450f); List<Transform3D> l;
                if (!cells.TryGetValue(ck, out l)) { l = new List<Transform3D>(); cells[ck] = l; }
                l.Add(w);
            }
            int before = GetChildCount();
            foreach (var kv in cells)
                for (int c0 = 0; c0 < kv.Value.Count; c0 += 60)
                {
                    int cn = Mathf.Min(60, kv.Value.Count - c0);
                    var mm = MM(hrdWallMesh, hrdWallMat, cn, 700f, true);
                    for (int i = 0; i < cn; i++) { mm.SetInstanceTransform(i, kv.Value[c0 + i]); mm.SetInstanceColor(i, Colors.White); }
                }
            FstMark(before, hrdNodes);          // already at ground height: the embankment must not lower them again
        }

        // ------------------------------------------------------------------ true distance to the track centre lines (segments of 4 m, cells of 8 m)
        void HrdBuildSegs()
        {
            hrdSegs = new Dictionary<long, List<Vector4>>();
            foreach (var ed in sc.Graph.Edges.Values)
            {
                if (ed == null || ed.Length < 1f) continue;
                if (ed.Id != null && ed.Id.StartsWith("r~", System.StringComparison.Ordinal)) continue;
                Vector3 prev = ed.PosAt(0f);
                for (float s = 4f; ; s += 4f)
                {
                    float ss = Mathf.Min(s, ed.Length); Vector3 q = ed.PosAt(ss);
                    HrdAddSeg(prev, q); prev = q;
                    if (ss >= ed.Length) break;
                }
            }
        }

        void HrdAddSeg(Vector3 a, Vector3 b)
        {
            var sg = new Vector4(a.X, a.Z, b.X, b.Z);
            HrdPutSeg(a.X, a.Z, sg); HrdPutSeg(b.X, b.Z, sg); HrdPutSeg((a.X + b.X) * .5f, (a.Z + b.Z) * .5f, sg);
        }

        void HrdPutSeg(float x, float z, Vector4 sg)
        {
            long k = ScKeyI(Mathf.FloorToInt(x / 8f), Mathf.FloorToInt(z / 8f)); List<Vector4> l;
            if (!hrdSegs.TryGetValue(k, out l)) { l = new List<Vector4>(); hrdSegs[k] = l; }
            if (l.Count > 0 && l[l.Count - 1] == sg) return;
            l.Add(sg);
        }

        float HrdDist(Vector3 p)
        {
            if (hrdSegs == null) return 99f;
            int cx = Mathf.FloorToInt(p.X / 8f), cz = Mathf.FloorToInt(p.Z / 8f); float best = 1e12f;
            for (int dx = -1; dx <= 1; dx++)
                for (int dz = -1; dz <= 1; dz++)
                {
                    List<Vector4> l; if (!hrdSegs.TryGetValue(ScKeyI(cx + dx, cz + dz), out l)) continue;
                    foreach (var sg in l)
                    {
                        float vx = sg.Z - sg.X, vz = sg.W - sg.Y, l2 = vx * vx + vz * vz;
                        float u = l2 > 1e-6f ? Mathf.Clamp(((p.X - sg.X) * vx + (p.Z - sg.Y) * vz) / l2, 0f, 1f) : 0f;
                        float ex = sg.X + vx * u - p.X, ez = sg.Y + vz * u - p.Z, d2 = ex * ex + ez * ez;
                        if (d2 < best) best = d2;
                    }
                }
            return best > 1e11f ? 99f : Mathf.Sqrt(best);
        }

        // ------------------------------------------------------------------ clearance sweep
        void HrdAddCls(Mesh m, int c) { if (m != null && GodotObject.IsInstanceValid(m)) hrdCls[m.GetInstanceId()] = c; }

        void HrdRefreshClasses()
        {
            hrdCls.Clear();
            foreach (var m in fstTree) HrdAddCls(m.Mesh, 0);
            foreach (var m in fstBush) HrdAddCls(m.Mesh, 1);
            foreach (var m in fstTall) HrdAddCls(m.Mesh, 2);
            foreach (var m in fstSmall) HrdAddCls(m.Mesh, 3);
            if (scTree != null) foreach (var m in scTree) HrdAddCls(m, 0);
            if (scBush != null) foreach (var m in scBush) HrdAddCls(m, 1);
            if (natMesh != null) foreach (var m in natMesh) HrdAddCls(m, 0);
        }

        bool HrdInZone(Vector3 p, float r)
        {
            for (int i = 0; i < hrdZones.Count; i++)
            {
                var z = hrdZones[i]; Vector3 v = p - z.C; v.Y = 0f;
                float al = v.Dot(z.Along), aw = v.Dot(z.Away), m = r * .3f;
                if (Mathf.Abs(al) < z.HA + m && aw > z.A0 - m && aw < z.A1 + m) return true;
            }
            return false;
        }

        void HrdSweep()
        {
            if (hrdSegs == null) HrdBuildSegs();
            HrdRefreshClasses();
            ulong t0 = Godot.Time.GetTicksMsec();
            var kids = GetChildren(); hrdPending = false;
            for (int i = 0; i < kids.Count; i++)
            {
                var mi = kids[i] as MultiMeshInstance3D;
                if (mi == null || !GodotObject.IsInstanceValid(mi) || mi.Multimesh == null || mi.Multimesh.Mesh == null) continue;
                ulong id = mi.GetInstanceId(); if (hrdSeen.Contains(id)) continue;
                int cls; if (!hrdCls.TryGetValue(mi.Multimesh.Mesh.GetInstanceId(), out cls)) continue;
                try { HrdSweepOne(mi, cls); } catch (System.Exception ex) { GD.PrintErr("Hoardings clearance: " + ex.Message); }
                hrdSeen.Add(id);
                if (Godot.Time.GetTicksMsec() - t0 > 8UL) { hrdPending = true; return; }
            }
        }

        // cls: 0 tree, 1 shrub, 2 tall grass, 3 low weed
        void HrdSweepOne(MultiMeshInstance3D mi, int cls)
        {
            var mm = mi.Multimesh; if (mm.TransformFormat != MultiMesh.TransformFormatEnum.Transform3D) return;
            var bb = mm.Mesh.GetAabb(); float rad0 = Mathf.Max(bb.Size.X, bb.Size.Z) * .5f;
            int n = mm.InstanceCount, killed = 0;
            for (int i = 0; i < n; i++)
            {
                Transform3D t = mm.GetInstanceTransform(i);
                if (t.Basis.Y.LengthSquared() < .0001f) continue;
                Vector3 p = t.Origin; float r = rad0 * Mathf.Max(t.Basis.X.Length(), t.Basis.Z.Length());
                float dist = HrdDist(p); bool kill;
                if (cls == 3) kill = dist > .55f && dist < .92f;                       // weeds may grow between the rails and beside them, not on the rail heads
                else kill = dist < 1.45f + .3f * Mathf.Min(r, 6f) || HrdInZone(p, r);
                if (!kill) continue;
                mm.SetInstanceTransform(i, new Transform3D(Basis.FromScale(Vector3.One * .001f), p)); killed++;
            }
            if (killed > 0) GD.Print("Hoardings: " + killed + " plants taken off the track / boards");
        }
    }
}
