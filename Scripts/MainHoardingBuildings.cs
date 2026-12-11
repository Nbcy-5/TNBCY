using Godot;
using System.Collections.Generic;

namespace TNBCY
{
    // v5.126: two building blocks (Assets/Boardings/3BldgSet2.glb, three buildings on a grass plot, about 46 x 29 m, up to 19 m high).
    //  - One stands behind a boundary wall of Secunderabad (MainBoundaryWall.cs), 11 m behind the wall.
    //  - One stands at a random place of the route, 38 m from the line, away from stations, crossings and yard stacks.
    //  Trees, shrubs and grass under them are removed by the clearance sweep of MainHoardings.cs. If the file is missing nothing is placed.
    public partial class Main
    {
        const string HrbFile = "3BldgSet2";
        bool hrbScheduled, hrbDone; int hrbTries; object hrbGraph;
        readonly List<Node> hrbNodes = new List<Node>();

        void HrbSchedule() { if (hrbScheduled) return; hrbScheduled = true; HrbWait(); }

        void HrbWait() { var tree = GetTree(); if (tree == null) return; tree.CreateTimer(3.0).Timeout += HrbPoll; }

        void HrbPoll()
        {
            if (!GodotObject.IsInstanceValid(this) || !IsInsideTree()) return;
            hrbTries++;
            try
            {
                if (sc != null && sc.Graph != null && hrdPlaced && ReferenceEquals(hrdGraph, sc.Graph))
                {
                    if (hrbGraph != null && !ReferenceEquals(hrbGraph, sc.Graph)) { HrbClear(); hrbDone = false; }
                    if (!hrbDone) { hrbDone = true; hrbGraph = sc.Graph; HrbBuild(); }
                }
            }
            catch (System.Exception ex) { GD.PrintErr("Hoarding buildings: " + ex.Message); }
            if (hrbTries < 400) HrbWait();
        }

        void HrbClear()
        {
            foreach (var n in hrbNodes) if (n != null && GodotObject.IsInstanceValid(n)) n.QueueFree();
            hrbNodes.Clear();
        }

        void HrbBuild()
        {
            string path = HrdDir + HrbFile + ".glb";
            if (!ResourceLoader.Exists(path)) { GD.Print("Buildings: " + path + " not found, none placed"); return; }
            var ps = GD.Load<PackedScene>(path); if (ps == null) return;
            float cx = 0f, cz = 0f; bool got = false;
            Node root = ps.Instantiate(); if (root == null) return;
            try
            {
                var mi = FstFindMesh(root);
                if (mi != null)
                {
                    Transform3D xf = Transform3D.Identity; Node cur = mi;
                    while (cur != null) { var n3 = cur as Node3D; if (n3 != null) xf = n3.Transform * xf; if (ReferenceEquals(cur, root)) break; cur = cur.GetParent(); }
                    var wb = xf * mi.Mesh.GetAabb();
                    cx = wb.Position.X + wb.Size.X * .5f; cz = wb.Position.Z + wb.Size.Z * .5f; got = true;
                }
            }
            finally { try { root.Free(); } catch (System.Exception) { } }
            if (!got) return;

            var grid = BwlTrackGrid();
            var obs = new Dictionary<long, List<FstOb>>();
            try
            {
                foreach (var x in BushCrossings()) FstObAdd(obs, x.X, x.Z, 60f);
                foreach (var a in BushStacks()) FstObAdd(obs, a.X, a.Z, 40f);
            }
            catch (System.Exception ex) { GD.PrintErr("Buildings obstacles: " + ex.Message); }
            var done = new List<Vector3>();
            int n = 0;
            try { if (HrbBehindWall(ps, cx, cz, grid, done)) n++; } catch (System.Exception ex) { GD.PrintErr("Building behind the wall: " + ex.Message); }
            try { if (HrbRandom(ps, cx, cz, grid, obs, done)) n++; } catch (System.Exception ex) { GD.PrintErr("Random building: " + ex.Message); }
            hrdSeen.Clear();                    // the plants are checked again against the new buildings
            GD.Print("Buildings: " + n + " building blocks placed");
        }

        // all 9 sample points of the block (3 along x 3 across) are at least minD from every track and outside the obstacle zones
        bool HrbFree(Dictionary<long, List<Vector3>> grid, Dictionary<long, List<FstOb>> obs, Vector3 c, Vector3 along, Vector3 away, float minD)
        {
            for (int i = -1; i <= 1; i++)
                for (int k = -1; k <= 1; k++)
                {
                    Vector3 q = c + along * (i * 22f) + away * (k * 13f); q.Y = 0f;
                    if (!BwlGridClear(grid, q, minD)) return false;
                    if (obs != null && FstBlocked(obs, q.X, q.Z)) return false;
                    if (PfFobZone(q)) return false;
                }
            return true;
        }

        void HrbPut(PackedScene ps, float cx, float cz, Vector3 c, Vector3 along, Vector3 away, List<Vector3> done)
        {
            c.Y = -EmbDepthAt(c);
            var bs = new Basis(along, Vector3.Up, along.Cross(Vector3.Up));
            Vector3 org = c - bs * new Vector3(cx, 0f, cz);
            var node = ps.Instantiate() as Node3D; if (node == null) return;
            node.Transform = new Transform3D(bs, org);
            AddChild(node); HrdRange(node, 900f);
            hrbNodes.Add(node); done.Add(c);
            hrdZones.Add(new HrdZone { C = c, Along = along, Away = away, HA = 24f, A0 = -16f, A1 = 16f });
        }

        bool HrbBehindWall(PackedScene ps, float cx, float cz, Dictionary<long, List<Vector3>> grid, List<Vector3> done)
        {
            int cnt = bwlWallPts.Count;
            for (int i = Mathf.Max(1, cnt / 3); i + 1 < cnt; i += 2)
            {
                Vector3 a = bwlWallPts[i - 1], b = bwlWallPts[i], c2 = bwlWallPts[i + 1];
                float l1 = (b - a).Length(), l2 = (c2 - b).Length();
                if (l1 < 8f || l1 > 12.5f || l2 < 8f || l2 > 12.5f) continue;
                Vector3 along = c2 - a; along.Y = 0f; if (along.LengthSquared() < 1f) continue; along = along.Normalized();
                Vector3 away = along.Cross(Vector3.Up).Normalized();
                Vector3 q; if (HrdNearest(grid, b, out q) > 20f) continue;
                Vector3 toW = b - q; toW.Y = 0f;
                if (toW.Dot(away) < 0f) away = -away;
                Vector3 c = b + away * (11f + 14.5f); c.Y = 0f;
                // the wall side is the track side: only the points behind the wall have to be clear of other tracks (the wall itself is already 6 m from them)
                if (!HrbFree(grid, null, c, along, away, 9f)) continue;
                HrbPut(ps, cx, cz, c, along, away, done);
                return true;
            }
            return false;
        }

        bool HrbRandom(PackedScene ps, float cx, float cz, Dictionary<long, List<Vector3>> grid, Dictionary<long, List<FstOb>> obs, List<Vector3> done)
        {
            var pool = new List<TEdge>(); var stn = new List<Vector3>();
            foreach (var ed in sc.Graph.Edges.Values)
                if (ed != null && !ed.Virtual && ed.Length > 400f && PfNo(ed.Id) == 0 && !(ed.Id != null && ed.Id.StartsWith("r~", System.StringComparison.Ordinal))) pool.Add(ed);
            foreach (var st in sc.Graph.Stations)
                if (st != null && st.Edge != null && !st.Edge.Virtual) { Vector3 q = st.Edge.PosAt(Mathf.Clamp(st.Offset, 0f, st.Edge.Length)); q.Y = 0f; stn.Add(q); }
            if (pool.Count == 0) return false;
            var rng = new RandomNumberGenerator { Seed = 6126 };
            for (int tries = 0; tries < 5000; tries++)
            {
                var e = pool[rng.RandiRange(0, pool.Count - 1)];
                float s = rng.RandfRange(60f, e.Length - 60f);
                Vector3 p = e.PosAt(s); p.Y = 0f; Vector3 d = e.DirAt(s); d.Y = 0f;
                if (d.LengthSquared() < 1e-6f) continue; d = d.Normalized();
                float side = rng.Randf() < .5f ? -1f : 1f; Vector3 away = Right(d) * side;
                Vector3 c = p + away * 38f; c.Y = 0f;
                bool bad = false;
                foreach (var q in stn) { float ex = q.X - c.X, ez = q.Z - c.Z; if (ex * ex + ez * ez < 300f * 300f) { bad = true; break; } }
                if (!bad) foreach (var q in done) { float ex = q.X - c.X, ez = q.Z - c.Z; if (ex * ex + ez * ez < 400f * 400f) { bad = true; break; } }
                if (bad) continue;
                // the block faces the track with its long side; "away" points from the track to the block
                if (!HrbFree(grid, obs, c, d, away, 20f)) continue;
                HrbPut(ps, cx, cz, c, d, away, done);
                return true;
            }
            return false;
        }
    }
}
