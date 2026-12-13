using Godot;
using System.Collections.Generic;

namespace TNBCY
{
    // v5.140: houses, quarters and shops as scenery around Secunderabad, from the start of the line to the km 2.5 post.
    //  - Models: Assets/Buildings (5 .glb files, Z-up, front on -Y). A missing file is left out; with none, nothing happens.
    //  - Every building is at least 22 m behind the nearest track, at least 9 m from the boundary walls, faces the line,
    //    and keeps away from the station building, foot over bridge, level crossings, yard stacks, hoardings and other buildings.
    //  - Each model is joined to one mesh (one surface per material) and drawn in batches (MultiMesh per 200 m), hidden beyond 700 m.
    // Called from BushAuto twice a second.
    public partial class Main
    {
        const string TsbDir = "res://Assets/Buildings/";
        const float TsbEndS = 3265f;                       // km 2.5 post (post N stands N * 1000 + 765 m along the Down main)
        static readonly string[] TsbFiles = { "01_Trackside_Telangana_House", "02_Railway_Staff_Quarters", "03_Dense_Indian_Residential_Building",
            "04_Trackside_Indian_Shops", "05_Old_Indian_Mixed_Use_Building" };
        sealed class TsbModel { public ArrayMesh Mesh; public float HalfW, HalfD; }

        TsbModel[] tsbModels; object tsbGraph; int tsbWait; bool tsbOff;
        readonly List<Node> tsbNodes = new List<Node>();

        internal void TsbTick()
        {
            if (tsbOff || sc == null || sc.Graph == null || !secDone) return;
            if (ReferenceEquals(tsbGraph, sc.Graph)) return;
            tsbWait++;
            // walls, hoardings and the two older building blocks come first (but never wait for ever)
            if (!(bwlPlanted && hrdPlaced && hrbDone) && tsbWait < 180) return;
            tsbGraph = sc.Graph;
            try
            {
                foreach (var n in tsbNodes) if (n != null && GodotObject.IsInstanceValid(n)) n.QueueFree();
                tsbNodes.Clear();
                if (tsbModels == null) TsbLoad();
                if (tsbModels.Length == 0) { tsbOff = true; GD.Print("Trackside buildings: no models in " + TsbDir); return; }
                TsbBuild();
            }
            catch (System.Exception ex) { tsbOff = true; GD.PrintErr("Trackside buildings: " + ex.Message); }
        }

        void TsbLoad()
        {
            var list = new List<TsbModel>();
            foreach (var f in TsbFiles)
            {
                try
                {
                    string path = TsbDir + f + ".glb";
                    if (!ResourceLoader.Exists(path)) continue;
                    var ps = GD.Load<PackedScene>(path); if (ps == null) continue;
                    Node root = ps.Instantiate(); if (root == null) continue;
                    try
                    {
                        var parts = new Dictionary<string, SurfaceTool>();
                        var mats = new Dictionary<string, Material>();
                        // Z-up to Y-up: (x, y, z) -> (x, z, -y), so the front of the building looks along +z
                        TsbCollect(root, new Transform3D(new Basis(Vector3.Right, -Mathf.Pi * .5f), Vector3.Zero), parts, mats);
                        var am = new ArrayMesh();
                        foreach (var kv in parts) { kv.Value.SetMaterial(mats[kv.Key]); kv.Value.Commit(am); }
                        if (am.GetSurfaceCount() == 0) continue;
                        var bb = am.GetAabb();
                        list.Add(new TsbModel { Mesh = am, HalfW = Mathf.Max(-bb.Position.X, bb.End.X), HalfD = Mathf.Max(-bb.Position.Z, bb.End.Z) });
                    }
                    finally { root.Free(); }
                }
                catch (System.Exception ex) { GD.PrintErr("Building model " + f + ": " + ex.Message); }
            }
            tsbModels = list.ToArray();
        }

        static void TsbCollect(Node n, Transform3D parent, Dictionary<string, SurfaceTool> parts, Dictionary<string, Material> mats)
        {
            var n3 = n as Node3D;
            Transform3D xf = n3 != null ? parent * n3.Transform : parent;
            var mi = n as MeshInstance3D;
            var mesh = mi != null ? mi.Mesh as ArrayMesh : null;
            if (mesh != null)
                for (int s = 0; s < mesh.GetSurfaceCount(); s++)
                {
                    var mat = mi.GetActiveMaterial(s);
                    string key = (mat != null ? mat.GetInstanceId() : 0UL) + "|" + (long)mesh.SurfaceGetFormat(s);
                    SurfaceTool st;
                    if (!parts.TryGetValue(key, out st)) { st = new SurfaceTool(); parts[key] = st; mats[key] = mat; }
                    st.AppendFrom(mesh, s, xf);
                }
            foreach (Node ch in n.GetChildren()) TsbCollect(ch, xf, parts, mats);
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

        void TsbBuild()
        {
            TStation stn = null;
            foreach (var st in sc.Graph.Stations)
                if (st != null && st.Edge != null && !st.Edge.Virtual && RTIsSec(st) && st.Edge.Id == "d0") { stn = st; break; }
            if (stn == null) return;

            // the Down main from the start of the line to the km 2.5 post, one point every 5 m
            var line = new List<BwlPt>(); var onD0 = new List<float>();
            TEdge e = stn.Edge; float s = 0f;
            for (float total = 0f; total <= TsbEndS && e != null; total += 5f)
            {
                while (e != null && s > e.Length)
                {
                    s -= e.Length; TEdge next = null;
                    if (e.To != null)
                        foreach (var o in e.To.Outs) if (o != null && !o.Virtual && !o.Crossover && !o.Turnout && o.Dir == 'D') { next = o; break; }
                    e = next ?? BwlNext(e);
                }
                if (e == null) break;
                Vector3 p = e.PosAt(s), d = e.DirAt(s); p.Y = 0f; d.Y = 0f;
                line.Add(new BwlPt { P = p, D = d.LengthSquared() < 1e-6f ? Vector3.Forward : d.Normalized() });
                onD0.Add(e == stn.Edge ? s : -1f);
                s += 5f;
            }

            float lo, b0, b1; SbmPlan(stn, out lo, out b0, out b1);
            float platSide = stn.Side == "L" ? -1f : 1f;
            var grid = BwlTrackGrid();
            var xings = BushCrossings(); var stacks = BushStacks();
            var placed = new List<Vector4>();               // x, z, radius
            var cells = new Dictionary<string, List<Transform3D>>();
            var rng = new RandomNumberGenerator { Seed = 5140 };
            int[] behindWall = { 0, 1, 2, 0, 2, 1 }, open = { 3, 4, 0, 3, 4 };
            int count = 0;

            for (int side = -1; side <= 1; side += 2)
            {
                float next = 2f; int left = rng.RandiRange(3, 6);
                for (int i = 0; i < line.Count && count < 150; i++)
                {
                    if (i < next) continue;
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
                        string key = mi + "|" + ScKey(c.X, c.Z, 200f);
                        List<Transform3D> l; if (!cells.TryGetValue(key, out l)) { l = new List<Transform3D>(); cells[key] = l; }
                        l.Add(new Transform3D(bs, c));
                        placed.Add(new Vector4(c.X, c.Z, Mathf.Max(hw, hd), 0f));
                        hrdZones.Add(new HrdZone { C = c, Along = d, Away = away, HA = hw + 1f, A0 = -hd - 1f, A1 = hd + 1f });
                        count++;
                        next = i + (hw * 2f + rng.RandfRange(2f, 8f)) / 5f;
                        if (--left <= 0) { next += rng.RandfRange(8f, 16f); left = rng.RandiRange(3, 6); }     // open gap between clusters
                        break;
                    }
                }
            }

            foreach (var kv in cells)
            {
                int mi = int.Parse(kv.Key.Substring(0, kv.Key.IndexOf('|')));
                var mm = new MultiMesh { TransformFormat = MultiMesh.TransformFormatEnum.Transform3D, Mesh = tsbModels[mi].Mesh };
                mm.InstanceCount = kv.Value.Count;
                // the node stands in the middle of its buildings, so that the 700 m limit is measured from there
                Vector3 mid = Vector3.Zero; foreach (var t in kv.Value) mid += t.Origin; mid /= kv.Value.Count;
                for (int i = 0; i < kv.Value.Count; i++) { var t = kv.Value[i]; t.Origin -= mid; mm.SetInstanceTransform(i, t); }
                var node = new MultiMeshInstance3D { Multimesh = mm, Position = mid, VisibilityRangeEnd = 700f, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off };
                AddChild(node); tsbNodes.Add(node);
            }
            hrdSeen.Clear();                    // trees and bushes are checked again against the new buildings
            RefreshVisibilityAnchors();
            GD.Print("Trackside buildings: " + count + " placed");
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
