using Godot;
using System.Collections.Generic;

namespace TNBCY
{
    // v5.116: long hedge-style bushes beside the tracks and in the empty gaps between tracks.
    //  - About 55 hedge rows (2 to 6 pieces of 7.6 m each, so up to roughly 45 m long) within 1.5 km of Secunderabad, mostly in the yard gaps and beside the yard tracks,
    //    and about 30 more rows at random places elsewhere on the route (not within 300 m of a station).
    //  - A hedge is about 1.3 m wide, so it needs a gap: a piece is used only where no track is closer than about 3.8 m (the train is about 3.4 m wide), it is not on a platform,
    //    a boundary wall, the foot-over-bridge stairs, a level crossing (read from Data/triggers.json) or one of the rusted-rail / concrete-sleeper stacks of MainYardClutter.cs.
    //    A row stops where a piece would not fit.
    //  - NO FLICKER: every bush is solid closed geometry (lumpy blobs with smooth normals and vertex colours). There is no alpha-cut or transparency, no texture and no
    //    crossed cards, so nothing can shimmer, z-fight or pop. (Alpha-cut leaf cards are what flickers in the distance.)
    //  - Four hedge shapes (medium, low, tall and mixed), each with its own greens; every piece gets a small size and brightness variation.
    // Started by the tiny autoload BushAuto (Scripts/BushAuto.cs, registered in project.godot) once Secunderabad and its yard clutter exist.
    // Every step is wrapped in try / catch: if anything fails, the earlier scene simply stays.
    public partial class Main
    {
        struct BushItem { public Transform3D T; public int Kind; public Color C; }

        bool bshDone; int bshWait; object bshGraph;
        ArrayMesh[] bshMesh; StandardMaterial3D bshMat;
        readonly List<Node> bshNodes = new List<Node>();

        static readonly Vector3[] BshOct = { new Vector3(1, 0, 0), new Vector3(-1, 0, 0), new Vector3(0, 1, 0), new Vector3(0, -1, 0), new Vector3(0, 0, 1), new Vector3(0, 0, -1) };
        static readonly int[,] BshFaces = { { 0, 2, 4 }, { 4, 2, 1 }, { 1, 2, 5 }, { 5, 2, 0 }, { 4, 3, 0 }, { 1, 3, 4 }, { 5, 3, 1 }, { 0, 3, 5 } };

        // ------------------------------------------------------------------ start
        internal void BushTick()
        {
            try
            {
                if (sc == null || sc.Graph == null || !secDone) return;
                if (bshGraph != null && !ReferenceEquals(bshGraph, sc.Graph)) { BushClear(); bshDone = false; bshWait = 0; }
                if (bshDone) return;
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

        // ------------------------------------------------------------------ hedge piece (7.6 m long along local z, about 1.3 m wide, 1.2 to 1.9 m high)
        static float BushNoise(Vector3 u, int seed)
        {
            float x = Mathf.Sin(u.X * 127.1f + u.Y * 311.7f + u.Z * 74.7f + seed * 1.37f) * 43758.5453f;
            return x - Mathf.Floor(x);
        }

        static void BushVert(SurfaceTool st, Vector3 c, float rx, float ry, float rz, Color lo, Color hi, float topY, int seed, Vector3 u)
        {
            float k = 1f + .17f * (BushNoise(u, seed) - .5f) * 2f;
            Vector3 pos = c + new Vector3(u.X * rx * k, u.Y * ry * k, u.Z * rz * k);
            if (pos.Y < -.02f) pos.Y = -.02f;
            Vector3 nrm = new Vector3(u.X / rx, u.Y / ry, u.Z / rz).Normalized();
            float t = Mathf.Clamp(pos.Y / topY, 0f, 1f);
            float v = .90f + .20f * BushNoise(u * 2.3f, seed + 91);
            Color col = lo.Lerp(hi, t);
            st.SetColor(new Color(col.R * v, col.G * v, col.B * v, 1f));
            st.SetNormal(nrm);
            st.AddVertex(pos);
        }

        static void BushTri(SurfaceTool st, Vector3 c, float rx, float ry, float rz, Color lo, Color hi, float topY, int seed, Vector3 a, Vector3 b, Vector3 d)
        {
            BushVert(st, c, rx, ry, rz, lo, hi, topY, seed, a);
            BushVert(st, c, rx, ry, rz, lo, hi, topY, seed, b);
            BushVert(st, c, rx, ry, rz, lo, hi, topY, seed, d);
        }

        static void BushBlob(SurfaceTool st, Vector3 c, float rx, float ry, float rz, Color lo, Color hi, float topY, int seed)
        {
            for (int f = 0; f < 8; f++)
            {
                Vector3 a = BshOct[BshFaces[f, 0]], b = BshOct[BshFaces[f, 1]], d = BshOct[BshFaces[f, 2]];
                Vector3 ab = (a + b).Normalized(), bc = (b + d).Normalized(), ca = (d + a).Normalized();
                BushTri(st, c, rx, ry, rz, lo, hi, topY, seed, a, ab, ca);
                BushTri(st, c, rx, ry, rz, lo, hi, topY, seed, ab, b, bc);
                BushTri(st, c, rx, ry, rz, lo, hi, topY, seed, ca, bc, d);
                BushTri(st, c, rx, ry, rz, lo, hi, topY, seed, ab, bc, ca);
            }
        }

        // style 0 = medium, 1 = low, 2 = tall and mixed
        static ArrayMesh BushMakePiece(int style, int seed)
        {
            var rng = new RandomNumberGenerator { Seed = (ulong)seed };
            var st = new SurfaceTool(); st.Begin(Mesh.PrimitiveType.Triangles);
            Color[] lo = { new Color(.07f, .17f, .06f), new Color(.09f, .21f, .07f), new Color(.12f, .19f, .07f) };
            Color[] hi = { new Color(.17f, .33f, .10f), new Color(.24f, .42f, .12f), new Color(.30f, .38f, .12f) };
            float hs = style == 1 ? .8f : (style == 2 ? 1.15f : 1f);
            int cs = Mathf.Clamp(style, 0, 2);
            float topY = 2.25f * .7f * hs;
            int ib = 0;
            for (float z = -3.4f; z <= 3.41f; z += .95f, ib++)
            {
                float lat = ((ib & 1) == 0 ? -1f : 1f) * rng.RandfRange(.08f, .22f);
                float rx = rng.RandfRange(.52f, .70f), ry = rng.RandfRange(.58f, .78f) * hs, rz = rng.RandfRange(.62f, .85f);
                BushBlob(st, new Vector3(lat, ry * .82f, z), rx, ry, rz, lo[cs], hi[cs], topY, seed * 7 + ib);
                if ((ib & 1) == 1 || style == 2)
                    BushBlob(st, new Vector3(-lat * .6f, ry * 1.45f, z + rng.RandfRange(-.3f, .3f)), rx * .7f, ry * .78f, rz * .7f, lo[cs], hi[cs], topY, seed * 11 + ib);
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
        List<Vector3> BushStacks()
        {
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
                    Basis bs = new Basis(Vector3.Up, rng.RandfRange(-.03f, .03f)) * Basis.LookingAt(d, Vector3.Up);
                    bs = bs * Basis.FromScale(new Vector3(rng.RandfRange(.9f, 1.1f), rng.RandfRange(.85f, 1.2f), 1f));
                    float g = rng.RandfRange(.86f, 1.12f);
                    tmp.Add(new BushItem { T = new Transform3D(bs, p), Kind = rng.RandiRange(0, 3), C = new Color(g, g * 1.02f, g * .96f, 1f) });
                    tmpP.Add(p);
                }
                if (tmp.Count < 2) continue;
                items.AddRange(tmp); placed.AddRange(tmpP); made++;
            }
        }

        // ------------------------------------------------------------------ build
        void BushBuild()
        {
            if (bshMesh == null) bshMesh = new ArrayMesh[] { BushMakePiece(0, 21), BushMakePiece(1, 22), BushMakePiece(2, 23), BushMakePiece(0, 24) };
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

            var rng = new RandomNumberGenerator { Seed = 6116 };
            var items = new List<BushItem>(); var placed = new List<Vector3>();
            BushRuns(true, nearPool, 55, hasPc, pc, grid, stn, avoid, xings, rng, items, placed);
            BushRuns(false, allPool, 30, hasPc, pc, grid, stn, avoid, xings, rng, items, placed);

            var cells = new Dictionary<long, List<BushItem>[]>();
            foreach (var it in items)
            {
                long ck = ScKey(it.T.Origin.X, it.T.Origin.Z, 450f);
                List<BushItem>[] cl;
                if (!cells.TryGetValue(ck, out cl)) { cl = new List<BushItem>[4]; for (int k = 0; k < 4; k++) cl[k] = new List<BushItem>(); cells[ck] = cl; }
                cl[it.Kind].Add(it);
            }
            int before = GetChildCount();
            foreach (var kv in cells)
                for (int k = 0; k < 4; k++)
                {
                    var l = kv.Value[k]; if (l.Count == 0) continue;
                    var mm = MM(bshMesh[k], bshMat, l.Count, 450f, true);
                    for (int i = 0; i < l.Count; i++) { mm.SetInstanceTransform(i, l[i].T); mm.SetInstanceColor(i, l[i].C); }
                }
            for (int i = before; i < GetChildCount(); i++) bshNodes.Add(GetChild(i));
            try { RefreshVisibilityAnchors(); } catch (System.Exception ex) { GD.PrintErr("Bush anchors: " + ex.Message); }
            GD.Print("Hedge bushes: " + items.Count + " pieces");
        }
    }
}
