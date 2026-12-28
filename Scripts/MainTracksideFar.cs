using Godot;
using System.Collections.Generic;

namespace TNBCY
{
    // Simpler distant trackside buildings. A second copy of each building mesh leaves out parts thinner than TsbThin on two sides
    // (balcony bars, rails, window dividers). Walls, windows, slabs, roofs, colours and material are the same, and the near copy is untouched.
    // The far copy is used only for batches whose nearest building is at least TsbFarSwitch metres away. Draw calls stay the same; triangles go down.
    public partial class Main
    {
        const float TsbThin = .1f, TsbFarSwitch = 250f;

        // null when the far copy would save less than a tenth of the triangles
        static ArrayMesh TsbLightMesh(ArrayMesh am)
        {
            try
            {
                if (am.GetSurfaceCount() != 1) return null;
                var a = am.SurfaceGetArrays(0);
                var v = a[(int)Mesh.ArrayType.Vertex].AsVector3Array();
                var idx = a[(int)Mesh.ArrayType.Index].AsInt32Array();
                var n = a[(int)Mesh.ArrayType.Normal].AsVector3Array();
                var col = a[(int)Mesh.ArrayType.Color].AsColorArray();
                var uv = a[(int)Mesh.ArrayType.TexUV].AsVector2Array();
                var uv2 = a[(int)Mesh.ArrayType.TexUV2].AsVector2Array();
                if (idx.Length < 3 || n.Length != v.Length || col.Length != v.Length || uv.Length != v.Length || uv2.Length != v.Length) return null;

                // corners at the same place (to 1 mm) belong to the same part
                var ids = new Dictionary<Vector3I, int>(); var id = new int[v.Length];
                for (int i = 0; i < v.Length; i++)
                {
                    var key = new Vector3I(Mathf.RoundToInt(v[i].X * 1000f), Mathf.RoundToInt(v[i].Y * 1000f), Mathf.RoundToInt(v[i].Z * 1000f));
                    int k; if (!ids.TryGetValue(key, out k)) ids[key] = k = ids.Count;
                    id[i] = k;
                }
                var root = new int[ids.Count]; for (int i = 0; i < root.Length; i++) root[i] = i;
                int Find(int x) { while (root[x] != x) { root[x] = root[root[x]]; x = root[x]; } return x; }
                for (int t = 0; t + 2 < idx.Length; t += 3)
                {
                    int p = Find(id[idx[t]]);
                    root[Find(id[idx[t + 1]])] = p;
                    root[Find(id[idx[t + 2]])] = p;
                }
                var box = new Dictionary<int, Aabb>();
                for (int i = 0; i < v.Length; i++)
                {
                    int part = Find(id[i]); Aabb b;
                    box[part] = box.TryGetValue(part, out b) ? b.Expand(v[i]) : new Aabb(v[i], Vector3.Zero);
                }

                var map = new int[v.Length]; System.Array.Fill(map, -1);
                var nv = new List<Vector3>(); var nn = new List<Vector3>(); var nc = new List<Color>();
                var nu = new List<Vector2>(); var nu2 = new List<Vector2>(); var ni = new List<int>();
                for (int t = 0; t + 2 < idx.Length; t += 3)
                {
                    Vector3 s = box[Find(id[idx[t]])].Size;
                    float middle = s.X + s.Y + s.Z - Mathf.Max(s.X, Mathf.Max(s.Y, s.Z)) - Mathf.Min(s.X, Mathf.Min(s.Y, s.Z));
                    if (middle < TsbThin) continue;
                    for (int c = 0; c < 3; c++)
                    {
                        int o = idx[t + c];
                        if (map[o] < 0) { map[o] = nv.Count; nv.Add(v[o]); nn.Add(n[o]); nc.Add(col[o]); nu.Add(uv[o]); nu2.Add(uv2[o]); }
                        ni.Add(map[o]);
                    }
                }
                if (ni.Count == 0 || ni.Count > idx.Length * .9f) return null;

                var na = new Godot.Collections.Array(); na.Resize((int)Mesh.ArrayType.Max);
                na[(int)Mesh.ArrayType.Vertex] = nv.ToArray();
                na[(int)Mesh.ArrayType.Normal] = nn.ToArray();
                na[(int)Mesh.ArrayType.Color] = nc.ToArray();
                na[(int)Mesh.ArrayType.TexUV] = nu.ToArray();
                na[(int)Mesh.ArrayType.TexUV2] = nu2.ToArray();
                na[(int)Mesh.ArrayType.Index] = ni.ToArray();
                var light = new ArrayMesh();
                light.AddSurfaceFromArrays(Mesh.PrimitiveType.Triangles, na);
                light.SurfaceSetMaterial(0, am.SurfaceGetMaterial(0));
                GD.Print("Trackside buildings: far copy " + ni.Count / 3 + " of " + idx.Length / 3 + " triangles");
                return light;
            }
            catch (System.Exception ex) { GD.PrintErr("Far building copy: " + ex.Message); return null; }
        }

        // hands a building batch over to its far copy beyond the switch distance
        void TsbDistant(MultiMeshInstance3D near, Mesh mesh)
        {
            ArrayMesh light = null;
            foreach (var m in tsbModels) if (m.Mesh == mesh) light = m.Light;
            if (light == null) return;
            var src = near.Multimesh;
            float radius = 0f;
            for (int i = 0; i < src.InstanceCount; i++) radius = Mathf.Max(radius, src.GetInstanceTransform(i).Origin.Length());
            float swap = radius + TsbFarSwitch, end = near.VisibilityRangeEnd;
            if (swap >= end - 40f) return;
            var mm = new MultiMesh { TransformFormat = MultiMesh.TransformFormatEnum.Transform3D, UseCustomData = true, Mesh = light };
            mm.InstanceCount = src.InstanceCount;
            for (int i = 0; i < src.InstanceCount; i++) { mm.SetInstanceTransform(i, src.GetInstanceTransform(i)); mm.SetInstanceCustomData(i, src.GetInstanceCustomData(i)); }
            var far = new MultiMeshInstance3D { Multimesh = mm, Position = near.Position, VisibilityRangeBegin = swap, VisibilityRangeEnd = end, CastShadow = near.CastShadow };
            near.VisibilityRangeEnd = swap;
            AddChild(far); tsbNodes.Add(far);
        }
    }
}
