using Godot;
using System.Collections.Generic;

namespace TNBCY
{
    // v5.136: joins the thousands of tiny plant groups. Neighbours (100 m square) with the same mesh, material, shadow and
    // hide distance become one MultiMesh. Every plant keeps its place, colour, model and texture. Runs once, a little per
    // frame, after the forest swap and the hoarding clearance have finished.
    // Left alone, because they are built and freed near the train: the lazy track pieces (MainTrackLazy.cs), their joined copies
    // (MainTrackJoin.cs) and the lazy Forest HD patches (MainLazyForest.cs).
    public partial class Main
    {
        const float PjCell = 100f;
        const int PjMaxTiny = 300;                  // bigger groups are not "tiny" and stay as they are
        bool pjStarted; ulong pjStart;

        class PjGroup { public readonly List<MultiMeshInstance3D> Items = new List<MultiMeshInstance3D>(); public float Base; public bool Far, Sunk, Seen, Grass; public int Cluster; public TlsTile Tile; }

        public void PjTick()
        {
            if (pjStarted || sc == null || cam == null) return;
            if (pjStart == 0) pjStart = Time.GetTicksMsec();
            ulong age = Time.GetTicksMsec() - pjStart;
            bool done = fdPassOver && hrdPlaced && ltHrdQ.Count == 0 && fdHrd.Count == 0;
            if (!(done || age > 360000UL) || age < 100000UL || fstQueue.Count > 0) return;
            pjStarted = true;
            PjJoin();
        }

        async void PjJoin()
        {
            try
            {
                var plantMesh = new HashSet<ulong>();
                HrdRefreshClasses(); foreach (var k in hrdCls.Keys) plantMesh.Add(k);
                if (scGrass != null) plantMesh.Add(scGrass.GetInstanceId());
                if (bshMesh != null) foreach (var m in bshMesh) if (m != null) plantMesh.Add(m.GetInstanceId());

                var lazy = TjOwnedNodes();      // lazy track pieces and their joined copies
                foreach (var p in lfPieces) if (p.Nodes != null) foreach (var n in p.Nodes) lazy.Add(n);      // lazy forest patches
                var cluster = new Dictionary<Node, int>();
                for (int i = 0; i < strmClusters.Count; i++) foreach (var n in strmClusters[i].Nodes) if (GodotObject.IsInstanceValid(n)) cluster[n] = i;
                var tile = new Dictionary<Node, TlsTile>();
                foreach (var t in tlsTiles) foreach (var n in t.Nodes) if (GodotObject.IsInstanceValid(n)) tile[n] = t;
                var range = new Dictionary<GeometryInstance3D, float>();
                for (int i = 0; i < farNodes.Count; i++) if (GodotObject.IsInstanceValid(farNodes[i])) range[farNodes[i]] = farBase[i];
                var grass = new HashSet<Node>(fstGrassNodes);

                var all = new List<Node>(GetChildren());
                foreach (var n in tile.Keys) if (n.GetParent() == null) all.Add(n);      // pieces a route tile has taken out

                var groups = new Dictionary<string, PjGroup>();
                var tileNo = new Dictionary<TlsTile, int>();
                foreach (var ch in all)
                {
                    var mi = ch as MultiMeshInstance3D;
                    if (mi == null || lazy.Contains(mi) || mi.IsQueuedForDeletion() || mi.GetChildCount() > 0) continue;
                    var mm = mi.Multimesh;
                    if (mm == null || mm.Mesh == null || mm.TransformFormat != MultiMesh.TransformFormatEnum.Transform3D) continue;
                    if (mm.InstanceCount < 1 || mm.InstanceCount > PjMaxTiny) continue;
                    var mat = mi.MaterialOverride;
                    bool plant = plantMesh.Contains(mm.Mesh.GetInstanceId()) || (mat != null && (mat == scLeafMat || mat == sg4GrassMat));
                    if (!plant || mi.VisibilityRangeBegin > 0f) continue;      // near/far detail pairs stay as they are
                    float end; bool far = range.TryGetValue(mi, out end);
                    if (!far) { if (mi.VisibilityRangeEnd > 0f) continue; end = 0f; }
                    int cl; if (!cluster.TryGetValue(mi, out cl)) cl = -1;
                    TlsTile t; int tn = -1;
                    if (tile.TryGetValue(mi, out t)) { if (!tileNo.TryGetValue(t, out tn)) { tn = tileNo.Count; tileNo[t] = tn; } }
                    if (cl < 0 && !mi.Visible) continue;
                    var box = mi.Transform * mi.GetAabb(); var c = box.GetCenter();
                    bool sunk = embSunk.Contains(mi.GetInstanceId()), seen = hrdSeen.Contains(mi.GetInstanceId()), isGrass = grass.Contains(mi);
                    string key = mm.Mesh.GetInstanceId() + ":" + (mat == null ? 0UL : mat.GetInstanceId()) + ":" + (int)mi.CastShadow + ":" + end + ":" + cl + ":" + tn
                        + ":" + mm.UseColors + mm.UseCustomData + sunk + seen + isGrass + ":" + Mathf.FloorToInt(c.X / PjCell) + ":" + Mathf.FloorToInt(c.Z / PjCell);
                    PjGroup g;
                    if (!groups.TryGetValue(key, out g)) { g = new PjGroup { Base = end, Far = far, Cluster = cl, Tile = t, Sunk = sunk, Seen = seen, Grass = isGrass }; groups[key] = g; }
                    g.Items.Add(mi);
                }

                var gone = new HashSet<Node>(); int joined = 0, made = 0;
                var sw = System.Diagnostics.Stopwatch.StartNew();
                foreach (var g in groups.Values)
                {
                    if (g.Items.Count < 2) continue;
                    var items = new List<MultiMeshInstance3D>();
                    foreach (var mi in g.Items)
                        if (GodotObject.IsInstanceValid(mi) && !mi.IsQueuedForDeletion() && (mi.GetParent() == this || (g.Tile != null && mi.GetParent() == null))) items.Add(mi);
                    if (items.Count < 2) continue;

                    var src = items[0].Multimesh; bool col = src.UseColors, cus = src.UseCustomData;
                    var tf = new List<Transform3D>(); var cols = new List<Color>(); var data = new List<Color>();
                    var mids = new List<Vector3>();
                    foreach (var mi in items)
                    {
                        var mm = mi.Multimesh; var at = mi.Transform; mids.Add((at * mi.GetAabb()).GetCenter());
                        for (int i = 0; i < mm.InstanceCount; i++)
                        {
                            var t = mm.GetInstanceTransform(i);
                            if (t.Basis.Y.LengthSquared() < .0001f) continue;      // plants already taken off the track
                            tf.Add(at * t);
                            if (col) cols.Add(mm.GetInstanceColor(i));
                            if (cus) data.Add(mm.GetInstanceCustomData(i));
                        }
                    }
                    if (tf.Count == 0) continue;
                    var nm = new MultiMesh { TransformFormat = MultiMesh.TransformFormatEnum.Transform3D, UseColors = col, UseCustomData = cus, Mesh = src.Mesh };
                    nm.InstanceCount = tf.Count;
                    for (int i = 0; i < tf.Count; i++)
                    {
                        nm.SetInstanceTransform(i, tf[i]);
                        if (col) nm.SetInstanceColor(i, cols[i]);
                        if (cus) nm.SetInstanceCustomData(i, data[i]);
                    }
                    var node = new MultiMeshInstance3D { Multimesh = nm, MaterialOverride = items[0].MaterialOverride, Layers = items[0].Layers,
                        Visible = g.Cluster >= 0 ? strmClusters[g.Cluster].On : true };
                    var shadow = items[0].CastShadow;
                    if (g.Sunk) embSunk.Add(node.GetInstanceId());      // marked before it enters: never lowered twice
                    if (g.Seen) hrdSeen.Add(node.GetInstanceId());
                    if (g.Tile != null || g.Cluster >= 0) tlsKnown.Add(node.GetInstanceId());      // the tile rescan must not take it a second time
                    AddChild(node);
                    if (g.Far)
                    {
                        // the hide distance is measured from the middle of the joined group: pad it so no plant goes earlier than before
                        var mid = (node.Transform * node.GetAabb()).GetCenter(); float pad = 0f;
                        foreach (var p in mids) pad = Mathf.Max(pad, new Vector2(p.X - mid.X, p.Z - mid.Z).Length());
                        Far(node, g.Base + pad);
                    }
                    node.CastShadow = shadow;
                    if (g.Cluster >= 0) strmClusters[g.Cluster].Nodes.Add(node);
                    if (g.Tile != null)
                    {
                        g.Tile.Nodes.Add(node); g.Tile.Pending = true;
                        var b = node.GetAabb();
                        g.Tile.MinX = Mathf.Min(g.Tile.MinX, b.Position.X); g.Tile.MaxX = Mathf.Max(g.Tile.MaxX, b.End.X);
                        g.Tile.MinZ = Mathf.Min(g.Tile.MinZ, b.Position.Z); g.Tile.MaxZ = Mathf.Max(g.Tile.MaxZ, b.End.Z);
                    }
                    if (g.Grass) fstGrassNodes.Add(node);

                    foreach (var mi in items)
                    {
                        Node3D anchor;
                        if (visibilityAnchors.TryGetValue(mi, out anchor)) { visibilityAnchors.Remove(mi); if (GodotObject.IsInstanceValid(anchor)) anchor.QueueFree(); }
                        // a piece that a tile has taken out keeps its anchor in the tile
                        if (g.Tile != null && g.Tile.Anch.TryGetValue(mi, out anchor)) { g.Tile.Anch.Remove(mi); if (GodotObject.IsInstanceValid(anchor)) anchor.QueueFree(); }
                        gone.Add(mi); mi.QueueFree(); joined++;
                    }
                    made++;
                    if (sw.Elapsed.TotalMilliseconds > 6)
                    {
                        PjForget(gone);      // the lists must be clean before the next frame runs
                        await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
                        if (!GodotObject.IsInstanceValid(this) || !IsInsideTree()) return;
                        sw.Restart();
                    }
                }
                PjForget(gone);
                GD.Print("Plants: " + joined + " small groups joined into " + made);
            }
            catch (System.Exception ex) { GD.PrintErr("Plant join failed: " + ex.Message); }
        }

        // Takes the replaced groups out of every list that still holds them.
        void PjForget(HashSet<Node> gone)
        {
            if (gone.Count == 0) return;
            int w = 0;
            for (int i = 0; i < farNodes.Count; i++)
                if (!gone.Contains(farNodes[i])) { farNodes[w] = farNodes[i]; farBase[w] = farBase[i]; w++; }
            farNodes.RemoveRange(w, farNodes.Count - w); farBase.RemoveRange(w, farBase.Count - w);
            foreach (var c in strmClusters) c.Nodes.RemoveAll(n => gone.Contains(n));
            foreach (var t in tlsTiles) t.Nodes.RemoveAll(n => gone.Contains(n));
            smPatches.RemoveAll(p => gone.Contains(p.Node));
            fstGrassNodes.RemoveAll(n => gone.Contains(n));
            gone.Clear();
        }
    }
}
