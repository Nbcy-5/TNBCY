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
