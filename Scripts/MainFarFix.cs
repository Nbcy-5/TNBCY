using Godot;
using System.Collections.Generic;

namespace TNBCY
{
    // v5.95: steadier track in the distance (nothing removed, nothing near the camera changes).
    //
    // Why it flickered: beyond about 100 m a rail is thinner than one screen pixel and a sleeper is only 26 cm wide, so the thin parts
    // are caught by some pixels and missed by others and the pattern crawls while the train moves. Sparse far sleepers (every 2nd, 4th, 8th)
    // also beat against the pixel grid.
    //
    // What this does, once, after the route is built (called by the FarFix autoload):
    //   1. Distance rail strips (the flat dark-iron strips used from 140 m): the three strips of 20 / 60 / 120 cm are replaced by six steps that
    //      get wider with distance, so a rail never shrinks below about one pixel and stays visible all the way to the horizon.
    //   2. Far sleepers (from 90 m): the same sleepers in the same places, but each one is stretched along the track until it touches the next
    //      one, so the far track bed is one steady band instead of crawling dashes.
    // The real rails, the real sleepers, the ballast and everything within 140 m are untouched. All code is in try/catch.
    //
    // Flicker fix (far sleepers):
    //   a. The stretch factor used a fixed .6 m sleeper spacing, but the real spacing is RTSleeperSpacing (.65 m). The stretched far sleepers
    //      therefore stopped about 10 cm short of each other and left crawling dashes. The factor now uses RTSleeperSpacing.
    //   b. The far sleeper tiers start at 90 m while the middle sleepers are still drawn until 150 m, so for 60 m both are drawn at exactly
    //      the same height (z-fighting). The comment in MainRealTrack.cs says the far tiers "sit 1.5 cm lower", but only the fan-zone
    //      sleepers were really lowered. The far tiers are now lowered by FarSleeperDrop here, once, with the stretch.
    public partial class Main
    {
        bool farFixDone;
        static readonly float[] FarRailEdges = { 140f, 260f, 430f, 700f, 1100f, 1700f, 2600f };   // metres, from the centre of each 150 m piece
        static readonly float[] FarRailHalf = { .18f, .31f, .54f, .86f, 1.35f, 2.1f };           // half width of the strip in each step (the old strips were .10 / .30 / .60)
        const float FarSleeperDrop = .015f;      // metres: far sleeper tiers sit this much lower than the middle sleepers they overlap (90 - 150 m)

        public void FarFixTick()
        {
            if (farFixDone) return;
            if (sc == null || cam == null || playerVis == null || rtFarRail == null || rtSleeperFar1 == null || rtSleeperFar2 == null) return;
            if (loadL != null && loadL.Visible) return;      // still building the route
            farFixDone = true;
            try { FarFixRun(); }
            catch (System.Exception ex) { GD.PrintErr("Far track smoothing skipped: " + ex.Message); }
        }

        // The strip mesh is made of quads (6 vertices each: a0 b0 b1 a0 b1 a1, a = left edge, b = right edge, 0 = start, 1 = end).
        // Every quad is widened about its own centre line by the factor f.
        static ArrayMesh FarWiden(ArrayMesh src, float f)
        {
            if (src == null || src.GetSurfaceCount() < 1) return null;
            var arrays = src.SurfaceGetArrays(0);
            if (arrays[(int)Mesh.ArrayType.Index].VariantType != Variant.Type.Nil) return null;
            var v = arrays[(int)Mesh.ArrayType.Vertex].AsVector3Array();
            if (v == null || v.Length < 6 || v.Length % 6 != 0) return null;
            float g = (f - 1f) * .5f;
            for (int q = 0; q + 5 < v.Length; q += 6)
            {
                Vector3 a0 = v[q], b0 = v[q + 1], b1 = v[q + 2], a1 = v[q + 5];
                Vector3 s0 = (b0 - a0) * g, s1 = (b1 - a1) * g;
                v[q] = a0 - s0; v[q + 3] = a0 - s0; v[q + 1] = b0 + s0;
                v[q + 2] = b1 + s1; v[q + 4] = b1 + s1; v[q + 5] = a1 - s1;
            }
            arrays[(int)Mesh.ArrayType.Vertex] = v;
            var m = new ArrayMesh();
            m.AddSurfaceFromArrays(Mesh.PrimitiveType.Triangles, arrays);
            return m;
        }

        void FarFixRun()
        {
            ulong railId = rtFarRail.GetInstanceId(), s1 = rtSleeperFar1.GetInstanceId(), s2 = rtSleeperFar2.GetInstanceId();
            var rails = new List<MeshInstance3D>(); var sleepers = new List<MultiMeshInstance3D>();
            foreach (Node n in GetChildren())
            {
                if (n is MeshInstance3D mi)
                {
                    if (mi.MaterialOverride != null && mi.MaterialOverride.GetInstanceId() == railId) rails.Add(mi);
                }
                else if (n is MultiMeshInstance3D mmi && mmi.Multimesh != null && mmi.Multimesh.Mesh != null)
                {
                    ulong id = mmi.Multimesh.Mesh.GetInstanceId();
                    if ((id == s1 || id == s2) && mmi.VisibilityRangeBegin >= 80f) sleepers.Add(mmi);
                }
            }

            // 1. rail strips: build the six wider steps from the old 140 m strip of each piece, then hide the three old strips
            int made = 0;
            foreach (var r in rails)
            {
                if (r.VisibilityRangeBegin < 100f || r.VisibilityRangeBegin > 200f) continue;
                var src = r.Mesh as ArrayMesh; if (src == null) continue;
                for (int t = 0; t < FarRailHalf.Length; t++)
                {
                    var wm = FarWiden(src, FarRailHalf[t] / .10f); if (wm == null) break;
                    var node = new MeshInstance3D { Mesh = wm, MaterialOverride = rtFarRail };
                    AddChild(node); Lod(node, FarRailEdges[t], FarRailEdges[t + 1]); made++;
                }
            }
            if (made > 0) foreach (var r in rails) r.Visible = false;

            // 2. far sleepers: stretch each one along the track until it touches the next far sleeper (real spacing RTSleeperSpacing x every 2nd / 4th / 8th),
            //    and lower it by FarSleeperDrop so it never z-fights with the middle sleepers where the two tiers overlap (90 - 150 m)
            foreach (var s in sleepers)
            {
                var mm = s.Multimesh; float b = s.VisibilityRangeBegin;
                float k = (b >= 1200f ? 8f : (b >= 400f ? 4f : 2f)) * RTSleeperSpacing / .26f * .99f;
                int cnt = mm.InstanceCount;
                for (int i = 0; i < cnt; i++)
                {
                    var t = mm.GetInstanceTransform(i);
                    t.Basis = new Basis(t.Basis.X, t.Basis.Y, t.Basis.Z * k);
                    t.Origin -= Vector3.Up * FarSleeperDrop;
                    mm.SetInstanceTransform(i, t);
                }
            }
            GD.Print("Far track smoothing: " + made + " rail steps, " + sleepers.Count + " far sleeper groups");
        }
    }
}
