using Godot;
using System.Collections.Generic;

namespace TNBCY
{
    // v5.91 performance: level of detail for locos and coaches (picked by distance to the camera, switched by the engine, no per-frame cost).
    //   loco  : full model up to 160 m, simple box body 160 - 800 m, one box 800 - 2300 m, hidden beyond
    //   coach : full mesh up to 200 m, simple box body 200 - 800 m, one box 800 - 2300 m, hidden beyond
    // The wheels keep their own 170 m limit and the pantographs are drawn up to 700 m. The loco you drive is never simplified in Cab view (it is hidden there as before).
    // Applied once per train, a moment after the train is built. All code runs inside try/catch: a fault leaves the full model in place.
    public partial class Main
    {
        readonly HashSet<TrainVis> lodDone = new HashSet<TrainVis>();
        const float LodLocoHi = 160f, LodCoachHi = 200f, LodMid = 800f, LodFar = 2300f, LodPant = 700f;

        void LodAll()
        {
            LodVis(playerVis); LodVis(aiVis);
            for (int i = 0; i < extraVis.Count; i++) LodVis(extraVis[i]);
        }

        void LodVis(TrainVis vis)
        {
            if (vis == null || vis.T == null || lodDone.Contains(vis)) return;
            lodDone.Add(vis);
            try
            {
                for (int i = 0; i < vis.Cars.Count && i < vis.T.Cars.Count; i++)
                {
                    var spec = vis.T.Cars[i].Spec; float L = vis.T.Cars[i].Length;
                    string nm = (spec.name ?? "").ToLowerInvariant();
                    bool loco = spec.powered && nm.Contains("loco");
                    try { LodCar(vis.Cars[i], spec, L, loco); } catch (System.Exception ex) { GD.PrintErr("LOD car failed: " + ex.Message); }
                }
                foreach (var pn in vis.Pants) if (pn is GeometryInstance3D g) g.VisibilityRangeEnd = LodPant;
            }
            catch (System.Exception ex) { GD.PrintErr("LOD train failed: " + ex.Message); }
        }

        void LodCar(Node3D car, VehicleSpec v, float L, bool loco)
        {
            bool model = !(car is MeshInstance3D);          // a .glb loco is a plain Node3D; every other car is one MeshInstance3D
            float hi = (loco || model) ? LodLocoHi : LodCoachHi;
            Color tint = LodTint(car, v, model);
            var mid = LodCarMesh(L, tint, loco, 1); var far = LodCarMesh(L, tint, loco, 2);
            if (model) LodSetEnd(car, hi); else ((GeometryInstance3D)car).VisibilityRangeEnd = hi;
            car.AddChild(LodNode(mid, hi, LodMid));
            car.AddChild(LodNode(far, LodMid, LodFar));
        }

        MeshInstance3D LodNode(ArrayMesh m, float begin, float end)
        {
            return new MeshInstance3D
            {
                Mesh = m, MaterialOverride = carMat, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
                VisibilityRangeBegin = begin, VisibilityRangeEnd = end
            };
        }

        // every mesh of a model loco is drawn up to "end" (the wheel sets keep their own limit)
        static void LodSetEnd(Node n, float end)
        {
            foreach (Node ch in n.GetChildren())
            {
                if (ch is MultiMeshInstance3D) continue;
                if (ch is GeometryInstance3D g && g.VisibilityRangeEnd <= 0f) g.VisibilityRangeEnd = end;
                LodSetEnd(ch, end);
            }
        }

        // colour of the simple body: the baked body colour of the car mesh, or the main material colour of a model loco
        Color LodTint(Node3D car, VehicleSpec v, bool model)
        {
            Color fallback = new Color(((v.colorRgb >> 16) & 255) / 255f, ((v.colorRgb >> 8) & 255) / 255f, (v.colorRgb & 255) / 255f);
            try
            {
                if (!model)
                {
                    if (car is MeshInstance3D mi && mi.Mesh is ArrayMesh am && am.GetSurfaceCount() > 0)
                    {
                        var arr = am.SurfaceGetArrays(0);
                        var cols = arr[(int)Mesh.ArrayType.Color].AsColorArray();
                        if (cols != null && cols.Length > 0) return cols[0];
                    }
                }
                else
                {
                    float bestV = 0f; Color best = fallback;
                    LodScan(car, ref bestV, ref best);
                    return best;
                }
            }
            catch { }
            return fallback;
        }

        static void LodScan(Node n, ref float bestV, ref Color best)
        {
            if (n is MeshInstance3D mi && mi.Mesh != null && mi.Mesh.GetSurfaceCount() > 0)
            {
                var bb = mi.Mesh.GetAabb(); float vol = bb.Size.X * bb.Size.Y * bb.Size.Z;
                var mat = mi.GetActiveMaterial(0) as BaseMaterial3D;
                if (mat != null && vol > bestV)
                {
                    Color c = mat.AlbedoColor;
                    if (!(c.R > .9f && c.G > .9f && c.B > .9f)) { bestV = vol; best = c; }
                }
            }
            foreach (Node ch in n.GetChildren()) LodScan(ch, ref bestV, ref best);
        }

        // lvl 1: body, roof, underframe (and the window band of a coach); lvl 2: one box
        ArrayMesh LodCarMesh(float L, Color body, bool loco, int lvl)
        {
            string key = "lod" + lvl + "|" + L.ToString("0.0") + "|" + body.ToHtml() + "|" + loco;
            ArrayMesh m; if (carMeshes.TryGetValue(key, out m)) return m;
            m = BuildMesh(st =>
            {
                float bh = loco ? 3.4f : 3.0f, cy = 1.05f + bh * .5f, top = 1.05f + bh, bl = L - .6f;
                if (lvl == 1)
                {
                    BoxC(st, new Vector3(0f, cy, 0f), new Vector3(3.2f, bh, bl), body);
                    BoxC(st, new Vector3(0f, top + .1f, 0f), new Vector3(3.0f, .22f, bl - .6f), loco ? body.Darkened(.3f) : new Color(.50f, .50f, .52f));
                    BoxC(st, new Vector3(0f, .98f, 0f), new Vector3(2.4f, .42f, bl * .6f), new Color(.10f, .10f, .12f));
                    if (!loco) BoxC(st, new Vector3(0f, cy + .35f, 0f), new Vector3(3.24f, .8f, bl * .9f), new Color(.05f, .08f, .11f));
                }
                else BoxC(st, new Vector3(0f, (.7f + top) * .5f, 0f), new Vector3(3.2f, top - .7f, L), body);
            });
            carMeshes[key] = m; return m;
        }
    }
}
