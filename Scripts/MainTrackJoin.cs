using Godot;
using System.Collections.Generic;

namespace TNBCY
{
    // v5.135: joins the long track pieces and the distance rails of the lazy track (MainTrackLazy.cs), per 300 m square:
    //   ballast bed + ballast fill between tracks (one mesh), muddy cement formation (one mesh), distance rail steps from 430 m (one mesh per step).
    // The close rails, rail-head tops and the two first distance steps (below 430 m) stay as they are, so nothing near the camera changes.
    //
    // It does not touch the 2 km route tiles (MainTiles.cs): lazy pieces are never put into tiles. The lazy track still builds and frees its own
    // pieces; their own meshes are only hidden while a joined copy stands in for them, and the joined copy is rebuilt when a piece comes or goes.
    //
    // Fix: every joined mesh gets its own visibility anchor (Far / Lod in TjBuild). TjClear freed the mesh but not its anchor, so one anchor node was
    // left in the scene at every rebuild (the "N3D" count in the read-out grew by about 1,500 in 3 km of driving). TjClear now frees the anchor too.
    //
    // Each piece mesh is read back from the graphics engine only the first time it is joined; its numbers are kept (tjArrays) for later rebuilds.
    public partial class Main
    {
        const float TjCell = 300f;
        const int TjFirstStep = 2;              // first distance rail step that is joined (FarRailEdges[2] = 430 m)
        const ulong TjScanMs = 500UL;

        sealed class TjSquare
        {
            public List<List<Node>> Built = new List<List<Node>>();                  // the piece builds the joined nodes were made from
            public List<Node> Joined = new List<Node>();
            public List<MeshInstance3D> Hidden = new List<MeshInstance3D>();
        }
        readonly Dictionary<long, TjSquare> tjSquares = new Dictionary<long, TjSquare>();
        ulong tjNext;
        readonly Dictionary<ulong, Godot.Collections.Array> tjArrays = new Dictionary<ulong, Godot.Collections.Array>();
        int tjPruneAt = 500;

        // which joined layer a node of a lazy piece belongs to: 0 = ballast, 1 = formation, 2.. = distance rail step, -1 = not joined
        int TjLayer(MeshInstance3D mi, ref int step)
        {
            var m = mi.MaterialOverride; if (m == null || mi.Mesh == null) return -1;
            if (rtFarRail != null && m == rtFarRail) { int s = step++; return s >= TjFirstStep && s < FarRailHalf.Length ? 2 + s : -1; }
            if (m == matGravel) return 0;
            if (rtMudMat != null && m == rtMudMat) return 1;
            return -1;
        }

        public void LzJoinTick()
        {
            if (!lzReady || sc == null || cam == null) return;
            ulong now = Time.GetTicksMsec(); if (now < tjNext) return; tjNext = now + TjScanMs;

            var want = new Dictionary<long, List<List<Node>>>();
            foreach (var p in lzPieces)
            {
                if (p.Nodes == null || p.Make == null) continue;                     // not built, or sleepers
                bool any = false; int step = 0;
                foreach (var n in p.Nodes) if (n is MeshInstance3D mi && GodotObject.IsInstanceValid(mi) && TjLayer(mi, ref step) >= 0) { any = true; break; }
                if (!any) continue;
                long key = ((long)Mathf.FloorToInt(p.Ctr.X / TjCell) << 32) ^ (uint)Mathf.FloorToInt(p.Ctr.Z / TjCell);
                List<List<Node>> l; if (!want.TryGetValue(key, out l)) { l = new List<List<Node>>(); want[key] = l; }
                l.Add(p.Nodes);
            }

            var sw = System.Diagnostics.Stopwatch.StartNew();
            // squares whose pieces have all been freed
            var empty = new List<long>();
            foreach (var kv in tjSquares) if (!want.ContainsKey(kv.Key)) empty.Add(kv.Key);
            foreach (var k in empty) { TjClear(tjSquares[k]); tjSquares.Remove(k); }

            foreach (var kv in want)
            {
                TjSquare q; if (!tjSquares.TryGetValue(kv.Key, out q)) { q = new TjSquare(); tjSquares[kv.Key] = q; }
                if (TjSame(q.Built, kv.Value)) continue;
                try { TjBuild(q, kv.Value); } catch (System.Exception ex) { GD.PrintErr("Track join: " + ex.Message); TjClear(q); q.Built = kv.Value; }
                if (sw.Elapsed.TotalMilliseconds > 4) { tjNext = now; break; }         // the rest on the next frame
            }
        }

        static bool TjSame(List<List<Node>> a, List<List<Node>> b)
        {
            if (a.Count != b.Count) return false;
            for (int i = 0; i < a.Count; i++) if (a[i] != b[i]) return false;
            return true;
        }

        // removes the joined copies (and their visibility anchors) and shows the pieces' own meshes again
        void TjClear(TjSquare q)
        {
            foreach (var mi in q.Hidden) if (GodotObject.IsInstanceValid(mi) && !mi.IsQueuedForDeletion()) mi.Visible = true;
            q.Hidden.Clear();
            if (q.Joined.Count > 0)
            {
                foreach (var n in q.Joined)      // the anchor of a joined mesh is not in q.Joined: free it here, before LzFree forgets which anchor belonged to the mesh
                {
                    var g = n as GeometryInstance3D; Node3D a;
                    if (g != null && visibilityAnchors.TryGetValue(g, out a) && GodotObject.IsInstanceValid(a)) a.QueueFree();
                }
                LzFree(new LzPiece { Nodes = q.Joined });
            }
            q.Joined = new List<Node>();
        }

        // the numbers of one piece mesh, read back once and then kept while the mesh lives
        Godot.Collections.Array TjArrays(Mesh m)
        {
            ulong id = m.GetInstanceId();
            Godot.Collections.Array a;
            if (tjArrays.TryGetValue(id, out a)) return a;
            if (tjArrays.Count >= tjPruneAt)
            {
                var dead = new List<ulong>();
                foreach (var k in tjArrays.Keys) if (!GodotObject.IsInstanceIdValid(k)) dead.Add(k);
                foreach (var k in dead) tjArrays.Remove(k);
                tjPruneAt = tjArrays.Count + 200;
            }
            a = m.SurfaceGetArrays(0); tjArrays[id] = a;
            return a;
        }

        // Puts the kept numbers of several meshes into one mesh. Null if they do not fit this simple way (indexed, rotated or mixed formats).
        ArrayMesh TjMerge(List<MeshInstance3D> items)
        {
            var vs = new List<Vector3>(); var ns = new List<Vector3>(); var ts = new List<float>(); var cs = new List<Color>(); var uvs = new List<Vector2>();
            int count = 0, withN = 0, withT = 0, withC = 0, withU = 0;
            foreach (var mi in items)
            {
                var xf = mi.Transform;
                if (mi.Mesh.GetSurfaceCount() == 0) continue;
                if (xf.Basis != Basis.Identity) return null;
                var a = TjArrays(mi.Mesh);
                if (a[(int)Mesh.ArrayType.Index].VariantType != Variant.Type.Nil || a[(int)Mesh.ArrayType.TexUV2].VariantType != Variant.Type.Nil) return null;
                foreach (var p in a[(int)Mesh.ArrayType.Vertex].AsVector3Array()) vs.Add(p + xf.Origin);
                count++;
                if (a[(int)Mesh.ArrayType.Normal].VariantType != Variant.Type.Nil) { ns.AddRange(a[(int)Mesh.ArrayType.Normal].AsVector3Array()); withN++; }
                if (a[(int)Mesh.ArrayType.Tangent].VariantType != Variant.Type.Nil) { ts.AddRange(a[(int)Mesh.ArrayType.Tangent].AsFloat32Array()); withT++; }
                if (a[(int)Mesh.ArrayType.Color].VariantType != Variant.Type.Nil) { cs.AddRange(a[(int)Mesh.ArrayType.Color].AsColorArray()); withC++; }
                if (a[(int)Mesh.ArrayType.TexUV].VariantType != Variant.Type.Nil) { uvs.AddRange(a[(int)Mesh.ArrayType.TexUV].AsVector2Array()); withU++; }
            }
            if (count == 0 || vs.Count == 0) return null;
            if ((withN != 0 && withN != count) || (withT != 0 && withT != count) || (withC != 0 && withC != count) || (withU != 0 && withU != count)) return null;
            var o = new Godot.Collections.Array(); o.Resize((int)Mesh.ArrayType.Max);
            o[(int)Mesh.ArrayType.Vertex] = vs.ToArray();
            if (withN > 0) o[(int)Mesh.ArrayType.Normal] = ns.ToArray();
            if (withT > 0) o[(int)Mesh.ArrayType.Tangent] = ts.ToArray();
            if (withC > 0) o[(int)Mesh.ArrayType.Color] = cs.ToArray();
            if (withU > 0) o[(int)Mesh.ArrayType.TexUV] = uvs.ToArray();
            var mesh = new ArrayMesh();
            mesh.AddSurfaceFromArrays(Mesh.PrimitiveType.Triangles, o);
            return mesh;
        }

        void TjBuild(TjSquare q, List<List<Node>> builds)
        {
            TjClear(q);
            q.Built = builds;
            var layers = new Dictionary<int, List<MeshInstance3D>>();
            foreach (var nodes in builds)
            {
                int step = 0;
                foreach (var n in nodes)
                {
                    if (!(n is MeshInstance3D mi) || !GodotObject.IsInstanceValid(mi)) continue;
                    int layer = TjLayer(mi, ref step); if (layer < 0) continue;
                    List<MeshInstance3D> l; if (!layers.TryGetValue(layer, out l)) { l = new List<MeshInstance3D>(); layers[layer] = l; }
                    l.Add(mi);
                }
            }
            foreach (var kv in layers)
            {
                var items = kv.Value; if (items.Count < 2) continue;                   // nothing to join: the piece stays as it is
                var joined = TjMerge(items);
                if (joined == null)
                {
                    var st = new SurfaceTool();
                    foreach (var mi in items) st.AppendFrom(mi.Mesh, 0, mi.Transform);
                    joined = st.Commit();
                }
                var node = new MeshInstance3D { Mesh = joined, MaterialOverride = items[0].MaterialOverride, CastShadow = items[0].CastShadow };
                AddChild(node); q.Joined.Add(node);
                // view distances are measured from the middle of a node: r is how far a piece's middle is from the middle of the joined mesh
                var mid = (node.Transform * node.GetAabb()).GetCenter(); float r = 0f;
                foreach (var mi in items)
                {
                    var c = (mi.Transform * mi.GetAabb()).GetCenter();
                    r = Mathf.Max(r, new Vector2(c.X - mid.X, c.Z - mid.Z).Length());
                }
                if (kv.Key == 0) Far(node, 2600f + r);
                else if (kv.Key == 1) Far(node, 1200f + r);
                else
                {
                    int s = kv.Key - 2;
                    // the first joined step starts early by r, so there is never a break between it and the unjoined step before it
                    float begin = FarRailEdges[s] - (s == TjFirstStep ? r : 5f);
                    float end = FarRailEdges[s + 1] + (s == FarRailHalf.Length - 1 ? r : 0f);
                    Lod(node, begin, end);
                }
                LzFixAnchor(node);
                foreach (var mi in items) { mi.Visible = false; q.Hidden.Add(mi); }
            }
        }

        // every node owned by the lazy track, and every joined copy: the one-time joiner of MainLite.cs must leave these alone
        HashSet<Node> TjOwnedNodes()
        {
            var set = new HashSet<Node>();
            foreach (var p in lzPieces) if (p.Nodes != null) foreach (var n in p.Nodes) set.Add(n);
            foreach (var q in tjSquares.Values) foreach (var n in q.Joined) set.Add(n);
            return set;
        }
    }
}
