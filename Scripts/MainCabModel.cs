using Godot;
using System.Collections.Generic;

namespace TNBCY
{
    // Cab view shows the real cab interior that is built into the WAP-7 loco models (photo panels, handles, gauges).
    // v5.46: the eye is raised well above the dash so the window openings sit lower over the track and scenery.
    // v5.47: the slatted bars across the glass and the centre post (CAB1 sign and gauge) are cut out of the model while in Cab view.
    //        The cut is made by position, measured from the driver's eye, so it does not depend on material names:
    //        every triangle inside the cut volume is left out of a copy of the mesh, which is swapped in
    //        for Cab view and swapped back for every other view (outside views are untouched).
    // v5.48: the v5.47 cut missed the bars and the centre post. Fixes: a triangle is removed when its CENTRE is inside the cut
    //        (before, all three corners had to be inside, which the large post and frame triangles never were);
    //        meshes without an index list are cut too; the post cut is wider and the window cut covers the full opening.
    // v5.49: build fix. Mesh has no SurfaceGetPrimitiveType (only ArrayMesh does), which broke the C# build of v5.47 and v5.48.
    //        The cut now works on ArrayMesh and leaves any other mesh type as it is.
    // v5.50: green and white spikes were left across the windscreen: long frame triangles whose centre is outside the cut but
    //        whose body passes through the window opening. A triangle is now removed when ANY of 15 sample points spread over it
    //        (corners, edges and inside) is in the cut volume. The window cut is a little wider and taller.
    // Locos without an interior (WAP-4, EOG-1, box-built locos) keep the built-in cab, lowered a little for the same reason.
    //
    // To tune the view: CabModelEyeUp bigger = windows lower on the screen and more track visible (too big and the roof shows);
    // CabModelPitch more negative = look further down. CabCut* set what is removed in front of the eye (metres).
    public partial class Main
    {
        const float CabModelEyeUp = .38f;       // metres the eye is raised inside the model cab
        const float CabModelPitch = -.04f;      // radians; negative looks down
        const float CabBuiltinDrop = .10f;      // metres the built-in cab (dash and frame) is lowered, so more track shows above the dash

        const float CabCutNear = .35f;          // the cut starts this far in front of the eye
        const float CabCutFar = 6f;             // ... and ends this far in front of it
        const float CabCutHalfW = 1.45f;        // half width of the window cut (slats, glass, frame spikes): the full window opening
        const float CabCutBottom = -.10f;       // bottom of the cut, relative to eye height: just above the dash ledge
        const float CabCutTop = .85f;           // top of the window cut, relative to eye height
        const float CabCutPillarW = .60f;       // half width of the centre post cut
        const float CabCutPillarTop = 1.00f;    // the centre post is cut up to here (just under the roof lining)

        readonly List<KeyValuePair<MeshInstance3D, int>> cabGlass = new List<KeyValuePair<MeshInstance3D, int>>();
        Node3D cabGlassOwner; bool cabGlassOn;

        class CabCut { public MeshInstance3D Mi; public Mesh Orig, Cut; }
        readonly List<CabCut> cabCuts = new List<CabCut>();
        bool cabCutBuilt, cabCutOn;

        static bool CabNameExcluded(string s)
        {
            if (string.IsNullOrEmpty(s)) return false;
            s = s.ToLowerInvariant();
            return s.Contains("fan") || s.Contains("wheel");
        }

        // material names that mean glass, a window blind or a slatted screen
        static bool CabIsGlassName(string s)
        {
            if (string.IsNullOrEmpty(s) || CabNameExcluded(s)) return false;
            s = s.ToLowerInvariant();
            return s.Contains("glass") || s.Contains("windscreen") || s.Contains("windshield") || s.Contains("window")
                || s.Contains("louver") || s.Contains("louvre") || s.Contains("grill") || s.Contains("visor");
        }

        // mesh node names (only used for meshes with a single surface); window frames are not hidden
        static bool CabIsGlassNode(string s)
        {
            if (string.IsNullOrEmpty(s) || CabNameExcluded(s)) return false;
            s = s.ToLowerInvariant();
            return s.Contains("glass") || s.Contains("windscreen") || s.Contains("windshield")
                || s.Contains("louver") || s.Contains("louvre") || s.Contains("grill") || s.Contains("visor");
        }

        // True when the player's loco is a WAP-7 model that carries its own cab interior.
        bool CabModelActive()
        {
            if (sc == null || playerVis == null || playerVis.Cars.Count == 0 || sc.Train.Cars.Count == 0) return false;
            var node = playerVis.Cars[0];
            if (node == null || node is MeshInstance3D) return false;      // box-built loco: no interior
            var spec = sc.Train.Cars[0].Spec;
            return spec != null && !string.IsNullOrEmpty(spec.model) && spec.model.StartsWith("wap7");
        }

        void CabCollectGlass(Node n)
        {
            if (n is MeshInstance3D mi && mi.Mesh != null)
            {
                int cnt = mi.Mesh.GetSurfaceCount();
                string nodeName = mi.Name.ToString();
                for (int s = 0; s < cnt; s++)
                {
                    var mat = mi.Mesh.SurfaceGetMaterial(s);
                    string nm = mat != null ? (mat.ResourceName ?? "") : "";
                    bool clear = CabIsGlassName(nm);
                    if (!clear && cnt == 1 && CabIsGlassNode(nodeName)) clear = true;
                    if (!clear)
                    {
                        var bm = mat as BaseMaterial3D;       // see-through materials (glass, slatted screens made with an alpha texture)
                        if (bm != null && bm.Transparency != BaseMaterial3D.TransparencyEnum.Disabled && !CabNameExcluded(nm)) clear = true;
                    }
                    if (clear) cabGlass.Add(new KeyValuePair<MeshInstance3D, int>(mi, s));
                }
            }
            foreach (Node ch in n.GetChildren()) CabCollectGlass(ch);
        }

        // p is a point in the loco's own space (+Z = front); ze / ye = where the driver's eye is in that space.
        static bool CabInCut(Vector3 p, float ze, float ye)
        {
            float dz = p.Z - ze, dy = p.Y - ye;
            if (dz < CabCutNear || dz > CabCutFar || dy < CabCutBottom) return false;
            float ax = Mathf.Abs(p.X);
            return (dy < CabCutTop && ax < CabCutHalfW) || (dy < CabCutPillarTop && ax < CabCutPillarW);
        }

        // True when any part of the triangle a-b-c passes through the cut volume. Long frame triangles have their centre outside the cut
        // but their body across the window opening, so the triangle is sampled at 15 points (corners, edges and inside) and not only at its centre.
        static bool CabTriInCut(Vector3 a, Vector3 b, Vector3 c, float ze, float ye)
        {
            float minX = Mathf.Min(a.X, Mathf.Min(b.X, c.X)), maxX = Mathf.Max(a.X, Mathf.Max(b.X, c.X));
            float minY = Mathf.Min(a.Y, Mathf.Min(b.Y, c.Y)), maxY = Mathf.Max(a.Y, Mathf.Max(b.Y, c.Y));
            float minZ = Mathf.Min(a.Z, Mathf.Min(b.Z, c.Z)), maxZ = Mathf.Max(a.Z, Mathf.Max(b.Z, c.Z));
            if (maxZ - ze < CabCutNear || minZ - ze > CabCutFar) return false;      // quick reject: the triangle's box misses the cut volume
            if (maxY - ye < CabCutBottom || minY - ye > CabCutPillarTop) return false;
            if (minX > CabCutHalfW || maxX < -CabCutHalfW) return false;
            const int N = 4;
            for (int i = 0; i <= N; i++)
                for (int j = 0; j <= N - i; j++)
                {
                    int k = N - i - j;
                    var p = (a * (float)i + b * (float)j + c * (float)k) / (float)N;
                    if (CabInCut(p, ze, ye)) return true;
                }
            return false;
        }

        // A copy of src without the triangles that pass through the cut volume; null when nothing would be removed.
        // t = this mesh's transform relative to the loco node.
        ArrayMesh CabCutMesh(Mesh src, Transform3D t, float ze, float ye)
        {
            try
            {
                var srcAm = src as ArrayMesh;       // only ArrayMesh reports the primitive type of a surface
                if (srcAm == null) return null;
                var box = new Aabb(new Vector3(-CabCutHalfW, ye + CabCutBottom, ze + CabCutNear), new Vector3(2f * CabCutHalfW, CabCutPillarTop - CabCutBottom, CabCutFar - CabCutNear));
                if (!(t * src.GetAabb()).Intersects(box)) return null;
                int cnt = src.GetSurfaceCount();
                var arr = new Godot.Collections.Array[cnt];
                var idxNew = new int[cnt][];
                bool changed = false;
                for (int s = 0; s < cnt; s++)
                {
                    arr[s] = src.SurfaceGetArrays(s);
                    if (srcAm.SurfaceGetPrimitiveType(s) != Mesh.PrimitiveType.Triangles) continue;
                    var vv = arr[s][(int)Mesh.ArrayType.Vertex];
                    if (vv.VariantType == Variant.Type.Nil) continue;
                    var verts = vv.AsVector3Array();
                    var iv = arr[s][(int)Mesh.ArrayType.Index];
                    int[] idx;
                    if (iv.VariantType == Variant.Type.Nil)          // mesh without an index list: the triangles are the vertices in order
                    {
                        idx = new int[verts.Length - verts.Length % 3];
                        for (int i = 0; i < idx.Length; i++) idx[i] = i;
                    }
                    else idx = iv.AsInt32Array();
                    if (idx.Length < 3) continue;
                    var tv = new Vector3[verts.Length];
                    for (int i = 0; i < verts.Length; i++) tv[i] = t * verts[i];
                    var keep = new List<int>(idx.Length);
                    for (int i = 0; i + 2 < idx.Length; i += 3)
                    {
                        if (CabTriInCut(tv[idx[i]], tv[idx[i + 1]], tv[idx[i + 2]], ze, ye)) continue;
                        keep.Add(idx[i]); keep.Add(idx[i + 1]); keep.Add(idx[i + 2]);
                    }
                    if (keep.Count == idx.Length) continue;
                    if (keep.Count == 0) { keep.Add(idx[0]); keep.Add(idx[0]); keep.Add(idx[0]); }     // a surface may not be empty: one degenerate triangle
                    idxNew[s] = keep.ToArray(); changed = true;
                }
                if (!changed) return null;
                var am = new ArrayMesh();
                for (int s = 0; s < cnt; s++)
                {
                    if (idxNew[s] != null) arr[s][(int)Mesh.ArrayType.Index] = Variant.From(idxNew[s]);
                    am.AddSurfaceFromArrays(srcAm.SurfaceGetPrimitiveType(s), arr[s]);
                    am.SurfaceSetMaterial(s, src.SurfaceGetMaterial(s));
                }
                return am;
            }
            catch { return null; }      // a mesh that cannot be cut stays as it is
        }

        void CabCollectCuts(Node n, Node3D holder, float ze, float ye)
        {
            if (n is MeshInstance3D mi && mi.Mesh != null)
            {
                var t = Transform3D.Identity;
                Node p = mi;
                while (p != null && p != holder) { if (p is Node3D p3) t = p3.Transform * t; p = p.GetParent(); }
                var cut = CabCutMesh(mi.Mesh, t, ze, ye);
                if (cut != null) cabCuts.Add(new CabCut { Mi = mi, Orig = mi.Mesh, Cut = cut });
            }
            foreach (Node ch in n.GetChildren()) CabCollectCuts(ch, holder, ze, ye);
        }

        // Swaps a mesh and keeps the per-surface material overrides (hidden wheels, cleared glass).
        static void CabSwapMesh(CabCut c, Mesh m)
        {
            var mi = c.Mi;
            int cnt = m.GetSurfaceCount();
            var ov = new Material[cnt];
            int have = mi.Mesh != null ? mi.Mesh.GetSurfaceCount() : 0;
            for (int s = 0; s < cnt && s < have; s++) ov[s] = mi.GetSurfaceOverrideMaterial(s);
            mi.Mesh = m;
            for (int s = 0; s < cnt; s++) if (ov[s] != null) mi.SetSurfaceOverrideMaterial(s, ov[s]);
        }

        // Cab view on (on = true) or off. Clears the glass surfaces and swaps in the cut meshes of the player's loco model.
        // The meshes are prepared the first time Cab view is needed (during the briefing); after that it only does work when the state changes.
        void CabModelApply(bool on)
        {
            if (playerVis == null || playerVis.Cars.Count == 0) return;
            var node = playerVis.Cars[0];
            if (node == null) return;
            if (node != cabGlassOwner)
            {
                cabGlass.Clear(); cabGlassOn = false; cabCuts.Clear(); cabCutBuilt = false; cabCutOn = false;
                cabGlassOwner = node; CabCollectGlass(node);
            }
            if (on && !cabCutBuilt)
            {
                cabCutBuilt = true;
                float len = sc.Train.Cars[0].Length;
                CabCollectCuts(node, node, len * .5f - 2.8f, 3.3f + CabModelEyeUp);
            }
            if (on != cabCutOn)
            {
                cabCutOn = on;
                foreach (var c in cabCuts)
                    if (IsInstanceValid(c.Mi)) CabSwapMesh(c, on ? c.Cut : c.Orig);
            }
            if (on != cabGlassOn)
            {
                cabGlassOn = on;
                foreach (var kv in cabGlass)
                    if (IsInstanceValid(kv.Key)) kv.Key.SetSurfaceOverrideMaterial(kv.Value, on ? HideMat() : null);
            }
        }
    }
}
