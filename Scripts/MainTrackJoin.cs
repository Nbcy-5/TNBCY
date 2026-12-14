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
    // Fix: every joined mesh gets its own visibility anchor. TjClear frees the anchor together with the mesh.
    //
    // Each piece mesh is read back from the graphics engine only the first time it is joined; its numbers are kept (tjArrays) for later rebuilds.
    //
    // Split joining: one square is joined a few meshes at a time, about TjSliceMs per tick, so it does not make one long frame.
    // The old joined copy stays on screen until the new one is complete; then they are swapped.
    // Switch off: set TjSplit to false (a square is then joined all in one go).
    public partial class Main
    {
        static readonly bool TjSplit = true;
        const double TjSliceMs = 3.0;
        const float TjCell = 300f;
        const int TjFirstStep = 2;              // first distance rail step that is joined (FarRailEdges[2] = 430 m)
        const ulong TjScanMs = 500UL;

        sealed class TjSquare
        {
            public List<List<Node>> Built = new List<List<Node>>();                  // the piece builds the joined nodes were made from
            public List<Node> Joined = new List<Node>();
            public List<MeshInstance3D> Hidden = new List<MeshInstance3D>();
        }
        // one layer of one square that is being joined
        sealed class TjPart
        {
            public int Layer, Next, Count, WithN, WithT, WithC, WithU;
            public bool Simple = true;
            public List<MeshInstance3D> Items = new List<MeshInstance3D>();
            public List<Vector3> V = new List<Vector3>(), N = new List<Vector3>();
            public List<float> T = new List<float>();
            public List<Color> C = new List<Color>();
            public List<Vector2> U = new List<Vector2>();
            public ArrayMesh Mesh;
        }
        sealed class TjJob
        {
            public TjSquare Square;
            public List<List<Node>> Builds;
            public List<TjPart> Parts = new List<TjPart>();
            public int Part;
        }
        TjJob tjJob;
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
            ulong now = Time.GetTicksMsec(); if (now < tjNext) return;
            if (tjJob != null) { TjStep(); tjNext = now; return; }                    // carry on with the square in hand
            tjNext = now + TjScanMs;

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
                TjStart(q, kv.Value);
                TjStep();
                if (tjJob != null || sw.Elapsed.TotalMilliseconds > 4) { tjNext = now; break; }   // the rest on a later tick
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

        static bool TjAlive(MeshInstance3D mi) { return GodotObject.IsInstanceValid(mi) && !mi.IsQueuedForDeletion(); }

        // Adds the numbers of one mesh to a part. Simple turns false if it does not fit this way (indexed, rotated or second UV).
        void TjAdd(TjPart part, MeshInstance3D mi)
        {
            var xf = mi.Transform;
            if (mi.Mesh.GetSurfaceCount() == 0) return;
            if (xf.Basis != Basis.Identity) { part.Simple = false; return; }
            var a = TjArrays(mi.Mesh);
            if (a[(int)Mesh.ArrayType.Index].VariantType != Variant.Type.Nil || a[(int)Mesh.ArrayType.TexUV2].VariantType != Variant.Type.Nil) { part.Simple = false; return; }
            foreach (var p in a[(int)Mesh.ArrayType.Vertex].AsVector3Array()) part.V.Add(p + xf.Origin);
            part.Count++;
            if (a[(int)Mesh.ArrayType.Normal].VariantType != Variant.Type.Nil) { part.N.AddRange(a[(int)Mesh.ArrayType.Normal].AsVector3Array()); part.WithN++; }
            if (a[(int)Mesh.ArrayType.Tangent].VariantType != Variant.Type.Nil) { part.T.AddRange(a[(int)Mesh.ArrayType.Tangent].AsFloat32Array()); part.WithT++; }
            if (a[(int)Mesh.ArrayType.Color].VariantType != Variant.Type.Nil) { part.C.AddRange(a[(int)Mesh.ArrayType.Color].AsColorArray()); part.WithC++; }
            if (a[(int)Mesh.ArrayType.TexUV].VariantType != Variant.Type.Nil) { part.U.AddRange(a[(int)Mesh.ArrayType.TexUV].AsVector2Array()); part.WithU++; }
        }

        // Makes the joined mesh of a part; falls back to AppendFrom if the simple way does not fit.
        static ArrayMesh TjFinish(TjPart part)
        {
            int n = part.Count;
            bool mixed = (part.WithN != 0 && part.WithN != n) || (part.WithT != 0 && part.WithT != n) || (part.WithC != 0 && part.WithC != n) || (part.WithU != 0 && part.WithU != n);
            if (!part.Simple || mixed || n == 0 || part.V.Count == 0)
            {
                var st = new SurfaceTool();
                foreach (var mi in part.Items) st.AppendFrom(mi.Mesh, 0, mi.Transform);
                return st.Commit();
            }
            var o = new Godot.Collections.Array(); o.Resize((int)Mesh.ArrayType.Max);
            o[(int)Mesh.ArrayType.Vertex] = part.V.ToArray();
            if (part.WithN > 0) o[(int)Mesh.ArrayType.Normal] = part.N.ToArray();
            if (part.WithT > 0) o[(int)Mesh.ArrayType.Tangent] = part.T.ToArray();
            if (part.WithC > 0) o[(int)Mesh.ArrayType.Color] = part.C.ToArray();
            if (part.WithU > 0) o[(int)Mesh.ArrayType.TexUV] = part.U.ToArray();
            var mesh = new ArrayMesh();
            mesh.AddSurfaceFromArrays(Mesh.PrimitiveType.Triangles, o);
            return mesh;
        }

        void TjStart(TjSquare q, List<List<Node>> builds)
        {
            var layers = new Dictionary<int, TjPart>();
            foreach (var nodes in builds)
            {
                int step = 0;
                foreach (var n in nodes)
                {
                    if (!(n is MeshInstance3D mi) || !GodotObject.IsInstanceValid(mi)) continue;
                    int layer = TjLayer(mi, ref step); if (layer < 0) continue;
                    TjPart part; if (!layers.TryGetValue(layer, out part)) { part = new TjPart { Layer = layer }; layers[layer] = part; }
                    part.Items.Add(mi);
                }
            }
            var job = new TjJob { Square = q, Builds = builds };
            foreach (var part in layers.Values) if (part.Items.Count >= 2) job.Parts.Add(part);   // nothing to join: the piece stays as it is
            tjJob = job;
        }

        // Works on the square in hand until the time slice is used up. A piece that was freed meanwhile cancels the job; the next scan starts again.
        void TjStep()
        {
            var job = tjJob;
            var sw = System.Diagnostics.Stopwatch.StartNew();
            double limit = TjSplit ? TjSliceMs : double.MaxValue;
            try
            {
                while (job.Part < job.Parts.Count)
                {
                    var part = job.Parts[job.Part];
                    while (part.Next < part.Items.Count)
                    {
                        var mi = part.Items[part.Next];
                        if (!TjAlive(mi)) { tjJob = null; return; }
                        if (part.Simple) TjAdd(part, mi);
                        part.Next++;
                        if (sw.Elapsed.TotalMilliseconds > limit) return;
                    }
                    foreach (var mi in part.Items) if (!TjAlive(mi)) { tjJob = null; return; }
                    part.Mesh = TjFinish(part);
                    job.Part++;
                    if (job.Part < job.Parts.Count && sw.Elapsed.TotalMilliseconds > limit) return;
                }
                foreach (var part in job.Parts) foreach (var mi in part.Items) if (!TjAlive(mi)) { tjJob = null; return; }
                TjSwap(job);
            }
            catch (System.Exception ex) { GD.PrintErr("Track join: " + ex.Message); TjClear(job.Square); job.Square.Built = job.Builds; }
            tjJob = null;
        }

        // Takes the old joined copy away and puts the finished one in.
        void TjSwap(TjJob job)
        {
            var q = job.Square;
            TjClear(q);
            q.Built = job.Builds;
            foreach (var part in job.Parts)
            {
                var items = part.Items;
                var node = new MeshInstance3D { Mesh = part.Mesh, MaterialOverride = items[0].MaterialOverride, CastShadow = items[0].CastShadow };
                AddChild(node); q.Joined.Add(node);
                // view distances are measured from the middle of a node: r is how far a piece's middle is from the middle of the joined mesh
                var mid = (node.Transform * node.GetAabb()).GetCenter(); float r = 0f;
                foreach (var mi in items)
                {
                    var c = (mi.Transform * mi.GetAabb()).GetCenter();
                    r = Mathf.Max(r, new Vector2(c.X - mid.X, c.Z - mid.Z).Length());
                }
                if (part.Layer == 0) Far(node, 2600f + r);
                else if (part.Layer == 1) Far(node, 1200f + r);
                else
                {
                    int s = part.Layer - 2;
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
