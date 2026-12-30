using Godot;
using System.Collections.Generic;

namespace TNBCY
{
    // Draw call batching for coach models: surfaces of one coach that look exactly the same (both bogies, repeated body
    // parts) are joined into one. Same vertices, same textures. Made once per model, then shared by all its coaches.
    // The turning wheels are not touched. See-through materials stay as they are.
    public partial class Main
    {
        readonly Dictionary<string, ArrayMesh> coachBatch = new Dictionary<string, ArrayMesh>();

        sealed class BcGroup { public Material Mat; public SurfaceTool St = new SurfaceTool(); }

        void BatchCoach(Node3D root, string id)
        {
            if (!bcWatching) BcWatchParked();
            var parts = new List<MeshInstance3D>(); var places = new List<Transform3D>();
            BcCollect(root, Transform3D.Identity, parts, places);
            if (parts.Count == 0) return;
            if (!coachBatch.TryGetValue(id, out var mesh)) { mesh = BcJoin(parts, places); coachBatch[id] = mesh; }
            if (mesh == null) return;                       // nothing to gain for this model
            root.AddChild(new MeshInstance3D { Mesh = mesh });
            foreach (var mi in parts) mi.Mesh = null;       // the node stays, so its children stay where they are
        }

        static void BcCollect(Node n, Transform3D at, List<MeshInstance3D> parts, List<Transform3D> places)
        {
            foreach (Node ch in n.GetChildren())
            {
                var n3 = ch as Node3D; if (n3 != null && !n3.Visible) continue;
                var t = n3 != null ? at * n3.Transform : at;
                if (ch is MeshInstance3D mi && BcFits(mi, t)) { parts.Add(mi); places.Add(t); }
                BcCollect(ch, t, parts, places);
            }
        }

        static bool BcFits(MeshInstance3D mi, Transform3D t)
        {
            if (!(mi.Mesh is ArrayMesh am) || am.GetBlendShapeCount() > 0 || mi.Skin != null || mi.MaterialOverlay != null
                || mi.Transparency > 0f || t.Basis.Determinant() <= 0f) return false;
            for (int s = 0; s < am.GetSurfaceCount(); s++)
            {
                if (am.SurfaceGetPrimitiveType(s) != Mesh.PrimitiveType.Triangles) return false;
                if (!(mi.GetActiveMaterial(s) is BaseMaterial3D m) || m.Transparency != BaseMaterial3D.TransparencyEnum.Disabled) return false;
            }
            return true;
        }

        // ------------------------------------------------------------------ parked trains
        // Parked rakes never move. Once one is complete, parts that use the same mesh (bodies of the same coach type, bogies,
        // wheels) are drawn by one MultiMesh each. Same meshes, same places. One group per rake, so it is still hidden and
        // culled by area. The coach nodes themselves stay.
        bool bcWatching;
        readonly HashSet<TrainVis> bcParked = new HashSet<TrainVis>();

        async void BcWatchParked()
        {
            bcWatching = true;
            while (true)
            {
                var tree = GetTree(); if (tree == null) break;
                await ToSignal(tree.CreateTimer(1.0), SceneTreeTimer.SignalName.Timeout);
                if (!GodotObject.IsInstanceValid(this) || !IsInsideTree()) return;
                try
                {
                    var next = BcNextRake();                    // one rake per second, so no long frame
                    if (next != null) { bcParked.Add(next); BcGroupRake(next); }
                    if (rzReady && bcBoardsFor != sc) { bcBoardsFor = sc; BcBoards(); }
                }
                catch (System.Exception ex) { GD.PrintErr("parked batch: " + ex.Message); }
            }
            bcWatching = false;
        }

        // ------------------------------------------------------------------ neutral section boards and their posts
        // RzBoard (MainRealism.cs) gives every post and plate its own material, so LtMerge cannot join them.
        // Boxes of the same size and colour in one 300 m square become one MultiMesh.
        Scenario bcBoardsFor;

        void BcBoards()
        {
            var groups = new Dictionary<(Vector3, uint, int, int), List<MeshInstance3D>>();
            foreach (var ch in GetChildren())
            {
                if (!(ch is MeshInstance3D mi) || !(mi.Mesh is BoxMesh box) || !(mi.MaterialOverride is StandardMaterial3D m) || mi.GetChildCount() > 0) continue;
                Vector3 z = box.Size; Color c = m.AlbedoColor;
                bool post = z.IsEqualApprox(new Vector3(.10f, 2.6f, .10f)) && c.IsEqualApprox(new Color(.25f, .25f, .27f));
                bool plate = Mathf.IsEqualApprox(z.Z, .05f) && c.IsEqualApprox(new Color(.95f, .80f, .10f));
                if (!post && !plate) continue;
                Vector3 at = mi.GlobalPosition;
                var key = (z, c.ToRgba32(), Mathf.FloorToInt(at.X / 300f), Mathf.FloorToInt(at.Z / 300f));
                if (!groups.TryGetValue(key, out var list)) groups[key] = list = new List<MeshInstance3D>();
                list.Add(mi);
            }
            int joined = 0;
            foreach (var items in groups.Values)
            {
                if (items.Count < 2) continue;
                BcMulti(items, 1500f);
                foreach (var mi in items) mi.Mesh = null;      // not Visible: distance hiding could switch that on again
                joined += items.Count;
            }
            GD.Print("Board batch: " + joined + " boxes joined");
        }

        // one MultiMesh in place of boxes or parts that share mesh and material; farEnd is used when they had no distance limit
        void BcMulti(List<MeshInstance3D> items, float farEnd)
        {
            var first = items[0];
            Vector3 mid = Vector3.Zero;
            foreach (var mi in items) mid += mi.GlobalTransform.Origin;
            mid /= items.Count;
            float reach = 0f;
            foreach (var mi in items) reach = Mathf.Max(reach, mi.GlobalTransform.Origin.DistanceTo(mid));
            var mm = new MultiMesh { TransformFormat = MultiMesh.TransformFormatEnum.Transform3D, Mesh = first.Mesh };
            mm.InstanceCount = items.Count;
            var at = new Transform3D(Basis.Identity, mid);
            for (int i = 0; i < items.Count; i++) mm.SetInstanceTransform(i, at.AffineInverse() * items[i].GlobalTransform);
            var node = new MultiMeshInstance3D { Multimesh = mm, MaterialOverride = first.MaterialOverride, CastShadow = first.CastShadow };
            // distance limits are kept; widened by the size of the group so nothing disappears earlier than before
            float end = first.VisibilityRangeEnd > 0f ? first.VisibilityRangeEnd : farEnd;
            if (end > 0f) node.VisibilityRangeEnd = end + reach;
            AddChild(node);
            node.GlobalTransform = at;
        }

        TrainVis BcNextRake()
        {
            foreach (var list in new[] { mlyRakes, ntRakes, otRakes, utRakes })
                foreach (var v in list)
                    if (!bcParked.Contains(v) && v.Cars.Count == v.T.Cars.Count && v.Cars.Count > 1) return v;
            return null;
        }

        void BcGroupRake(TrainVis vis)
        {
            var groups = new Dictionary<(ulong, ulong, float, float, int), List<MeshInstance3D>>();
            foreach (var car in vis.Cars) if (GodotObject.IsInstanceValid(car) && car.Visible) BcLeaves(car, groups);
            int joined = 0;
            foreach (var items in groups.Values)
            {
                if (items.Count < 2) continue;
                BcMulti(items, 0f);
                foreach (var mi in items) mi.Visible = false;
                joined += items.Count;
            }
            GD.Print("Parked batch: " + joined + " parts joined");
        }

        static void BcLeaves(Node n, Dictionary<(ulong, ulong, float, float, int), List<MeshInstance3D>> groups)
        {
            foreach (Node ch in n.GetChildren())
            {
                if (ch is Node3D n3 && !n3.Visible) continue;
                if (ch is MeshInstance3D mi && mi.Mesh != null && mi.GetChildCount() == 0 && mi.Skin == null && mi.MaterialOverlay == null
                    && mi.Transparency <= 0f && mi.VisibilityRangeBegin <= 0f && mi.GlobalTransform.Basis.Determinant() > 0f && !BcOwnPaint(mi))
                {
                    var key = (mi.Mesh.GetInstanceId(), mi.MaterialOverride?.GetInstanceId() ?? 0UL, mi.VisibilityRangeBegin, mi.VisibilityRangeEnd, (int)mi.CastShadow);
                    if (!groups.TryGetValue(key, out var list)) groups[key] = list = new List<MeshInstance3D>();
                    list.Add(mi);
                }
                BcLeaves(ch, groups);
            }
        }

        // a material set on this one node (not on the mesh) cannot be shared by a MultiMesh
        static bool BcOwnPaint(MeshInstance3D mi)
        {
            for (int s = 0; s < mi.GetSurfaceOverrideMaterialCount(); s++) if (mi.GetSurfaceOverrideMaterial(s) != null) return true;
            return false;
        }

        // Two materials with the same text here draw exactly the same.
        static string BcLook(Material m)
        {
            var sb = new System.Text.StringBuilder();
            foreach (var p in m.GetPropertyList())
            {
                if (((long)p["usage"] & (long)PropertyUsageFlags.Storage) == 0) continue;
                string name = (string)p["name"]; if (name.StartsWith("resource_")) continue;
                var v = m.Get(name);
                sb.Append(name).Append('=').Append(v.VariantType == Variant.Type.Object ? (v.AsGodotObject()?.GetInstanceId() ?? 0).ToString() : v.ToString()).Append(';');
            }
            return sb.ToString();
        }

        static ArrayMesh BcJoin(List<MeshInstance3D> parts, List<Transform3D> places)
        {
            var groups = new Dictionary<string, BcGroup>(); int surfaces = 0;
            for (int i = 0; i < parts.Count; i++)
            {
                var am = (ArrayMesh)parts[i].Mesh;
                for (int s = 0; s < am.GetSurfaceCount(); s++)
                {
                    var mat = parts[i].GetActiveMaterial(s);
                    string key = (long)am.SurfaceGetFormat(s) + "|" + BcLook(mat);
                    if (!groups.TryGetValue(key, out var g)) groups[key] = g = new BcGroup { Mat = mat };
                    g.St.AppendFrom(am, s, places[i]); surfaces++;
                }
            }
            if (groups.Count >= surfaces) return null;
            var im = new ImporterMesh();
            foreach (var g in groups.Values) im.AddSurface(Mesh.PrimitiveType.Triangles, g.St.CommitToArrays(), null, null, g.Mat);
            im.GenerateLods(60f, 25f, new Godot.Collections.Array());      // lighter versions for far away, as the model import makes them
            GD.Print("Coach batch: " + surfaces + " surfaces -> " + groups.Count);
            return im.GetMesh();
        }
    }
}
