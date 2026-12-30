using Godot;
using System.Collections.Generic;

namespace TNBCY
{
    // v5.129 lighter world, the way MSTS-style sims do it:
    //  * No separate 3D ballast stones: the ballast photo texture on the track bed is what you see (same colour).
    //  * Sleepers keep their shape, concrete texture, colours and clips but use far fewer triangles.
    //  * Small fixed objects that share a material are joined into 80 m blocks, so they are drawn in far fewer calls.
    public partial class Main
    {
        ArrayMesh ltNear, ltFar; ulong ltStart; bool ltMergeStarted;
        readonly HashSet<ulong> ltSeen = new HashSet<ulong>();

        // MultiMesh pieces are noted as they are added to the scene, so no tick has to fetch the whole child list (about 40,000 objects).
        bool ltHooked;
        readonly Queue<MultiMeshInstance3D> ltNew = new Queue<MultiMeshInstance3D>();          // waiting for LtSwapParts
        readonly HashSet<MultiMeshInstance3D> ltMms = new HashSet<MultiMeshInstance3D>();      // all of them, for the hoarding clearance

        void LtHook()
        {
            if (ltHooked) return;
            ltHooked = true;
            ChildEnteredTree += LtNote;
            foreach (var ch in GetChildren()) LtNote(ch);      // once, for what is already there
        }

        void LtNote(Node n)
        {
            if (!(n is MultiMeshInstance3D mmi)) return;
            ltNew.Enqueue(mmi); ltMms.Add(mmi);
        }

        int ltQuietKids = -1; ulong ltQuietSince;

        // After planting is finished, two background checks (forest and hoardings) kept scanning all ~48,000 objects every 0.2 to 1.5 s forever.
        // Once nothing has changed for 15 s they are switched off.
        void LtQuiet()
        {
            ulong now = Time.GetTicksMsec();
            int kids = GetChildCount();
            if (kids != ltQuietKids || fstQueue.Count > 0 || !fstReady) { ltQuietKids = kids; ltQuietSince = now; return; }
            if (now - ltStart < 60000UL || now - ltQuietSince < 15000UL) return;
            if (!fstGrassBuilt && fstTries < 130) return;    // the forest swap has not reached its last step yet
            if (fstDone) return;
            fstDone = true;                                  // forest check: no more rounds
            GD.Print("Lite: background scans switched off, grass=" + fstGrassBuilt + " tries=" + fstTries);
        }

        // The hoarding clearance (plants taken off the track and boards) does the same work as before, but from a short list in small steps.
        // The old version fetched all ~48,000 objects again for every single plant group (70 ms each) and so never finished.
        readonly Queue<MultiMeshInstance3D> ltHrdQ = new Queue<MultiMeshInstance3D>(); int ltHrdKids = -1; ulong ltHrdNext;

        void LtHrdSweep()
        {
            if (!hrdPlaced) return;
            hrdTries = 600;                                  // the old slow check is not needed any more
            if (hrdSegs == null) HrdBuildSegs();
            ulong now = Time.GetTicksMsec();
            if (ltHrdQ.Count == 0 && now >= ltHrdNext && GetChildCount() != ltHrdKids)
            {
                ltHrdNext = now + 3000; ltHrdKids = GetChildCount();
                HrdRefreshClasses();
                ltMms.RemoveWhere(m => !GodotObject.IsInstanceValid(m));
                foreach (var mi in ltMms)
                    if (mi.GetParent() == this && !hrdSeen.Contains(mi.GetInstanceId())) ltHrdQ.Enqueue(mi);
            }
            var sw = System.Diagnostics.Stopwatch.StartNew();
            while (ltHrdQ.Count > 0 && sw.Elapsed.TotalMilliseconds < 4)
            {
                var mi = ltHrdQ.Dequeue();
                if (!GodotObject.IsInstanceValid(mi) || mi.Multimesh == null || mi.Multimesh.Mesh == null) continue;
                ulong id = mi.GetInstanceId(); if (hrdSeen.Contains(id)) continue;
                int cls; if (!hrdCls.TryGetValue(mi.Multimesh.Mesh.GetInstanceId(), out cls)) continue;
                try { HrdSweepOne(mi, cls); } catch (System.Exception ex) { GD.PrintErr("Hoardings clearance: " + ex.Message); }
                hrdSeen.Add(id);
            }
        }

        public void LiteTick()
        {
            if (sc == null || cam == null) return;
            if (ltStart == 0) ltStart = Time.GetTicksMsec();
            hrbDone = true;                                  // the two building blocks are removed for good
            LtHook();
            LtQuiet(); LtHrdSweep();
            try { LzJoinTick(); } catch (System.Exception ex) { GD.PrintErr("Track join failed: " + ex.Message); }   // v5.135 (MainTrackJoin.cs)
            // streamed 3D chips: never built
            if (rtChipRoot != null && rtChipRoot.Visible) { rtChipRoot.Visible = false; }
            if (rtChipBlocks.Count > 0)
            {
                foreach (var b in rtChipBlocks) if (b.Node != null && GodotObject.IsInstanceValid(b.Node)) b.Node.QueueFree();
                rtChipBlocks.Clear(); rtChipLive = 0;
            }
            LtSwapParts();
            // join objects only after the scenery steps have finished moving and replacing things
            if (!ltMergeStarted && Time.GetTicksMsec() - ltStart > 90000UL) { ltMergeStarted = true; LtMerge(); }
        }

        // The same curved sleeper as RTMakeSleeperMesh (MainTrackV29.cs), cut into far fewer slices.
        static ArrayMesh LtSleeper(int segments, int zSegments, bool clips)
        {
            const float sag = .22f, z0 = -.5f, z1 = .5f, bottom = -.5f;
            return BuildMesh(st =>
            {
                for (int i = 0; i < segments; i++)
                {
                    float x0 = -.5f + (float)i / segments, x1 = -.5f + (float)(i + 1) / segments;
                    float y0 = .5f - sag * (1f - 4f * x0 * x0), y1 = .5f - sag * (1f - 4f * x1 * x1);
                    for (int j = 0; j < zSegments; j++)
                    {
                        float za = Mathf.Lerp(z0, z1, j / (float)zSegments), zb = Mathf.Lerp(z0, z1, (j + 1) / (float)zSegments);
                        RTSleeperTopQuad(st, new Vector3(x0, y0, za), new Vector3(x1, y1, za), new Vector3(x1, y1, zb), new Vector3(x0, y0, zb), Vector3.Up);
                    }
                    RTSleeperQuad(st, new Vector3(x0, y0, z0), new Vector3(x1, y1, z0), new Vector3(x1, bottom, z0), new Vector3(x0, bottom, z0), Vector3.Forward);
                    RTSleeperQuad(st, new Vector3(x1, y1, z1), new Vector3(x0, y0, z1), new Vector3(x0, bottom, z1), new Vector3(x1, bottom, z1), Vector3.Back);
                    if (i == 0) RTSleeperQuad(st, new Vector3(x0, y0, z1), new Vector3(x0, y0, z0), new Vector3(x0, bottom, z0), new Vector3(x0, bottom, z1), Vector3.Left);
                    if (i == segments - 1) RTSleeperQuad(st, new Vector3(x1, y1, z0), new Vector3(x1, y1, z1), new Vector3(x1, bottom, z1), new Vector3(x1, bottom, z0), Vector3.Right);
                }
                RTSleeperQuad(st, new Vector3(-.5f, bottom, z0), new Vector3(.5f, bottom, z0), new Vector3(.5f, bottom, z1), new Vector3(-.5f, bottom, z1), Vector3.Down);
                if (clips)
                    for (int side = -1; side <= 1; side += 2)
                        for (int k = -1; k <= 1; k += 2)
                            LtClip(st, new Vector3(side * .3175f + k * .0382f, .5f, 0f), new Vector3(.00655f, .14f, .38f) * .5f);
            });
        }

        // A small steel rail clip: a box without its bottom face (colour only, like the rest of the sleeper).
        static void LtClip(SurfaceTool st, Vector3 c, Vector3 h)
        {
            Color steel = new Color(.24f, .24f, .26f);
            Vector3 P(int x, int y, int z) => c + new Vector3(x * h.X, y * h.Y, z * h.Z);
            void Face(Vector3 n, Vector3 a, Vector3 b, Vector3 d, Vector3 e)
            {
                foreach (var p in new[] { a, b, d, a, d, e }) { st.SetColor(steel); st.SetNormal(n); st.AddVertex(p); }
            }
            Face(Vector3.Up, P(-1, 1, -1), P(1, 1, -1), P(1, 1, 1), P(-1, 1, 1));
            Face(Vector3.Forward, P(-1, 1, -1), P(1, 1, -1), P(1, -1, -1), P(-1, -1, -1)); Face(Vector3.Back, P(1, 1, 1), P(-1, 1, 1), P(-1, -1, 1), P(1, -1, 1));
            Face(Vector3.Left, P(-1, 1, 1), P(-1, 1, -1), P(-1, -1, -1), P(-1, -1, 1)); Face(Vector3.Right, P(1, 1, -1), P(1, 1, 1), P(1, -1, 1), P(1, -1, -1));
        }

        // Replaces heavy sleeper meshes with light ones and removes the small ballast chips beside the track.
        void LtSwapParts()
        {
            if (rtSleeperN26 == null) return;
            if (ltNear == null) { ltNear = LtSleeper(7, 4, true); ltFar = LtSleeper(5, 1, false); }
            while (ltNew.Count > 0)
            {
                var mmi = ltNew.Dequeue();
                if (!GodotObject.IsInstanceValid(mmi) || mmi.Multimesh == null || !ltSeen.Add(mmi.GetInstanceId())) continue;
                var mesh = mmi.Multimesh.Mesh;
                if (mesh is SphereMesh sm && sm.RadialSegments == 6 && sm.Rings == 3) mmi.Visible = false;
                else if (mesh == rtSleeperN26) mmi.Multimesh.Mesh = ltNear;
                else if (mesh == rtSleeperLod || mesh == rtSleeperMid) mmi.Multimesh.Mesh = ltFar;
            }
        }

        sealed class LtGroup { public Material Mat; public int Cluster; public float End, Pad; public readonly List<MeshInstance3D> Items = new List<MeshInstance3D>(); }

        static bool LtMaterialOk(Material m)
        {
            var s = m as StandardMaterial3D;
            return s != null && s.Transparency == BaseMaterial3D.TransparencyEnum.Disabled
                && s.BillboardMode == BaseMaterial3D.BillboardModeEnum.Disabled && !(s.Uv1Triplanar && !s.Uv1WorldTriplanar);
        }

        async void LtMerge()
        {
            try
            {
                var train = new HashSet<Node>();
                if (playerVis != null) foreach (var c in playerVis.Cars) train.Add(c);
                if (aiVis != null) foreach (var c in aiVis.Cars) train.Add(c);
                foreach (var v in extraVis) foreach (var c in v.Cars) train.Add(c);
                var cluster = new Dictionary<Node, int>();
                for (int i = 0; i < strmClusters.Count; i++) foreach (var n in strmClusters[i].Nodes) if (GodotObject.IsInstanceValid(n)) cluster[n] = i;
                var scaled = new Dictionary<GeometryInstance3D, float>();
                for (int i = 0; i < farNodes.Count; i++) if (GodotObject.IsInstanceValid(farNodes[i])) scaled[farNodes[i]] = farBase[i];

                // the child list and the lazy set are taken in the same frame: pieces added later are not in the list
                var kids = (Godot.Collections.Array)GetChildren();
                var lazy = TjOwnedNodes();      // v5.135: a lazy track piece joined here could never be freed again
                var groups = new Dictionary<string, LtGroup>();
                var sort = System.Diagnostics.Stopwatch.StartNew();
                for (int k = 0; k < kids.Count; k++)
                {
                    // sorting is spread over frames
                    if ((k & 31) == 0 && sort.Elapsed.TotalMilliseconds > 6)
                    {
                        await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
                        if (!GodotObject.IsInstanceValid(this) || !IsInsideTree()) return;
                        sort.Restart();
                    }
                    var mi = kids[k].AsGodotObject() as MeshInstance3D;
                    if (mi == null || !GodotObject.IsInstanceValid(mi) || mi.GetParent() != this) continue;
                    if (lazy.Contains(mi) || train.Contains(mi) || mi.Mesh == null || mi.GetChildCount() > 0 || mi.GetScript().VariantType != Variant.Type.Nil) continue;
                    int cl; if (!cluster.TryGetValue(mi, out cl)) cl = -1;
                    if ((cl < 0 && !mi.Visible) || mi.VisibilityRangeBegin > 0f || mi.Mesh.GetSurfaceCount() != 1 || mi.Transparency > 0f) continue;
                    var mat = mi.MaterialOverride ?? mi.GetSurfaceOverrideMaterial(0) ?? mi.Mesh.SurfaceGetMaterial(0);
                    if (!LtMaterialOk(mat) || mi.Transform.Basis.Determinant() <= 0f) continue;
                    var box = mi.Transform * mi.GetAabb();
                    float size = box.GetLongestAxisSize(); if (size > 200f) continue;
                    Vector3 mid = box.GetCenter();
                    float end; if (!scaled.TryGetValue(mi, out end)) end = -mi.VisibilityRangeEnd;      // negative = fixed distance, positive = follows graphics level
                    // long pieces are joined only when their hide distance is far away, so nearby detail levels still meet exactly
                    bool big = size > 40f; if (big && end != 0f && Mathf.Abs(end) < 600f) continue;
                    float cell = big ? 300f : 80f;
                    string fmt = mi.Mesh is ArrayMesh am ? ((long)am.SurfaceGetFormat(0)).ToString() : "p";
                    string key = mat.GetInstanceId() + ":" + fmt + ":" + cl + ":" + end + ":" + (int)mi.CastShadow + ":" + big + ":" + Mathf.FloorToInt(mid.X / cell) + ":" + Mathf.FloorToInt(mid.Z / cell);
                    LtGroup g; if (!groups.TryGetValue(key, out g)) { g = new LtGroup { Mat = mat, Cluster = cl, End = end, Pad = big ? 220f : 60f }; groups[key] = g; }
                    g.Items.Add(mi);
                }

                var gone = new HashSet<GeometryInstance3D>();
                var sw = System.Diagnostics.Stopwatch.StartNew();
                foreach (var g in groups.Values)
                {
                    if (g.Items.Count < 3) continue;
                    Vector3 mid = Vector3.Zero; int used = 0;
                    foreach (var mi in g.Items) if (GodotObject.IsInstanceValid(mi) && mi.GetParent() == this) { mid += (mi.Transform * mi.GetAabb()).GetCenter(); used++; }
                    if (used < 3) continue;
                    mid /= used;
                    var st = new SurfaceTool(); var shift = new Transform3D(Basis.Identity, -mid);
                    var joined = new List<MeshInstance3D>();
                    foreach (var mi in g.Items)
                        if (GodotObject.IsInstanceValid(mi) && mi.GetParent() == this) { st.AppendFrom(mi.Mesh, 0, shift * mi.Transform); joined.Add(mi); }
                    var node = new MeshInstance3D { Mesh = st.Commit(), MaterialOverride = g.Mat, Position = mid, CastShadow = joined[0].CastShadow, Visible = joined[0].Visible };
                    AddChild(node);
                    if (g.End > 0f) { node.VisibilityRangeEnd = (g.End + g.Pad) * visScale; farNodes.Add(node); farBase.Add(g.End + g.Pad); }
                    else if (g.End < 0f) node.VisibilityRangeEnd = -g.End + g.Pad;
                    if (g.Cluster >= 0) strmClusters[g.Cluster].Nodes.Add(node);
                    foreach (var mi in joined)
                    {
                        Node3D anchor; if (visibilityAnchors.TryGetValue(mi, out anchor)) { visibilityAnchors.Remove(mi); if (GodotObject.IsInstanceValid(anchor)) anchor.QueueFree(); }
                        mi.VisibilityParent = new NodePath(); RemoveChild(mi); gone.Add(mi);      // kept in memory, no longer processed
                    }
                    if (sw.Elapsed.TotalMilliseconds > 10)
                    {
                        await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
                        if (!GodotObject.IsInstanceValid(this) || !IsInsideTree()) return;
                        sw.Restart();
                    }
                }
                for (int i = farNodes.Count - 1; i >= 0; i--) if (gone.Contains(farNodes[i])) { farNodes.RemoveAt(i); farBase.RemoveAt(i); }
                GD.Print("Lite: joined " + gone.Count + " objects");
            }
            catch (System.Exception ex) { GD.PrintErr("Lite join failed: " + ex.Message); }
        }
    }
}
