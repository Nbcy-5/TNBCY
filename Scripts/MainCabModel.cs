using Godot;
using System.Collections.Generic;

namespace TNBCY
{
    // Cab view shows the real cab interior that is built into the loco models (photo panels, handles, gauges).
    // v5.46: the eye is raised well above the dash so the window openings sit lower over the track and scenery.
    // v5.47: the slatted bars across the glass and the centre post (CAB1 sign and gauge) are cut out of the model while in Cab view.
    //        The cut is made by position, measured from the driver's eye, so it does not depend on material names:
    //        a copy of the mesh without the cut parts is swapped in for Cab view and swapped back for every other view (outside views are untouched).
    // v5.48: a triangle was removed when its CENTRE was inside the cut; meshes without an index list are cut too.
    // v5.49: build fix. Mesh has no SurfaceGetPrimitiveType (only ArrayMesh does). The cut works on ArrayMesh and leaves any other mesh type as it is.
    // v5.50: green and white spikes were left across the windscreen (long frame triangles whose centre was outside the cut). A triangle was removed
    //        when any of 15 sample points on it was in the cut volume.
    // v5.51: smooth edges. Triangles are CLIPPED at the faces of the cut volume (the part inside is dropped, the part outside stays), so the window
    //        opening has clean straight edges. Surfaces that cannot be clipped (skinned or custom data) still use the whole-triangle cut of v5.50.
    //        Cab view works for every loco model that has a cab interior: Data/locos.json "cabInterior" = 1 (has one), 0 (none: the built-in cab
    //        is used) or -1 / missing (found out from the model itself, so new locos need no code change).
    // v5.52: fuller view. The eye is raised more (the dash sits lower on the screen, so more of the outside world shows) and the loco nose
    //        beyond the dash (grille, bonnet top, headlight box) is cut away in Cab view, so it no longer stands across the track.
    // v5.54: correct the raised-eye roof obstruction. Keep the driver's eye lower inside the cab and open the upper windscreen cut
    // enough to remove the broad roof underside from the forward view; retain the outer side pillars and a slim roof header.
    //
    // To tune the view: CabModelEyeUp bigger = dash lower on the screen and more of the outside visible (too big and the roof or the eye leaves the cab);
    // CabModelPitch more negative = look further down. CabCut* set what is removed in front of the eye (metres); CabNose* the nose beyond the dash.
    public partial class Main
    {
        const float CabModelEyeUp = .62f;       // metres the eye is raised inside the model cab
        const float CabModelPitch = -.05f;      // radians; negative looks down
        const float CabBuiltinDrop = .14f;      // metres the built-in cab (dash and frame) is lowered, so more track shows above the dash

        const float CabCutNear = .35f;          // the cut starts this far in front of the eye
        const float CabCutFar = 6f;             // ... and ends this far in front of it
        const float CabCutHalfW = 1.32f;        // half width of the window cut (slats, glass, frame pieces): the full window opening
        const float CabCutBottom = -.10f;       // bottom of the cut, relative to eye height: just above the dash ledge
        const float CabCutTop = 1.05f;           // top of the window cut, relative to eye height
        const float CabCutPillarW = .60f;       // half width of the centre post cut
        const float CabCutPillarTop = 1.12f;    // the centre post is cut up to here (just under the roof lining)

        const float CabNoseNear = 2.3f;         // the nose cut starts this far in front of the eye (beyond the dash)
        const float CabNoseFar = 8f;            // ... and ends this far in front of it
        const float CabNoseBottom = -.70f;      // everything above this height (relative to the eye) beyond the dash is cut: grille, bonnet top, lamp box
        const float CabNoseTop = 1.20f;
        const float CabNoseHalfW = 1.80f;       // half width of the nose cut

        const float CabMinArea = 1e-7f;         // clipped pieces smaller than this (m2) are dropped
        const int CabInteriorMin = 40;          // a model counts as having a cab interior when this many triangles lie where the dash would be

        readonly List<KeyValuePair<MeshInstance3D, int>> cabGlass = new List<KeyValuePair<MeshInstance3D, int>>();
        Node3D cabGlassOwner; bool cabGlassOn;

        class CabCut { public MeshInstance3D Mi; public Mesh Orig, Cut; }
        readonly List<CabCut> cabCuts = new List<CabCut>();
        bool cabCutBuilt, cabCutOn;
        readonly Dictionary<ulong, bool> cabInteriorCache = new Dictionary<ulong, bool>();

        // One corner of a triangle or of a piece of it while it is being clipped.
        struct CabVx
        {
            public Vector3 PL;      // position in the loco's space (used for the tests)
            public Vector3 PO;      // position in the mesh's own space (what is stored)
            public Vector3 N;
            public Vector2 U, U2;
            public Color C;
            public Vector4 T;
        }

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

        static Transform3D CabRel(Node n, Node3D holder)
        {
            var t = Transform3D.Identity;
            Node p = n;
            while (p != null && p != holder) { if (p is Node3D p3) t = p3.Transform * t; p = p.GetParent(); }
            return t;
        }

        // Counts the triangles of the model that lie where a driver's dash would be (just in front of and below the eye).
        void CabCountInterior(Node n, Node3D holder, float ze, float ye, ref int hits)
        {
            if (n is MeshInstance3D mi && mi.Mesh != null)
            {
                var t = CabRel(mi, holder);
                var box = new Aabb(new Vector3(-1.4f, ye - 1.6f, ze + .4f), new Vector3(2.8f, 1.45f, 1.8f));
                var am = mi.Mesh as ArrayMesh;
                if (am != null && (t * mi.Mesh.GetAabb()).Intersects(box))
                {
                    int cnt = mi.Mesh.GetSurfaceCount();
                    for (int s = 0; s < cnt; s++)
                    {
                        if (am.SurfaceGetPrimitiveType(s) != Mesh.PrimitiveType.Triangles) continue;
                        var a = mi.Mesh.SurfaceGetArrays(s);
                        var vv = a[(int)Mesh.ArrayType.Vertex];
                        if (vv.VariantType == Variant.Type.Nil) continue;
                        var verts = vv.AsVector3Array();
                        var iv = a[(int)Mesh.ArrayType.Index];
                        int[] idx = null;
                        if (iv.VariantType != Variant.Type.Nil) idx = iv.AsInt32Array();
                        int tris = idx != null ? idx.Length / 3 : verts.Length / 3;
                        for (int k = 0; k < tris; k++)
                        {
                            int i0 = idx != null ? idx[3 * k] : 3 * k, i1 = idx != null ? idx[3 * k + 1] : 3 * k + 1, i2 = idx != null ? idx[3 * k + 2] : 3 * k + 2;
                            var c = t * ((verts[i0] + verts[i1] + verts[i2]) / 3f);
                            if (box.HasPoint(c)) hits++;
                        }
                    }
                }
            }
            foreach (Node ch in n.GetChildren()) CabCountInterior(ch, holder, ze, ye, ref hits);
        }

        // True when the player's loco is a model that carries its own cab interior (WAP-7 always; others by Data/locos.json or by looking at the model).
        bool CabModelActive()
        {
            if (sc == null || playerVis == null || playerVis.Cars.Count == 0 || sc.Train.Cars.Count == 0) return false;
            var node = playerVis.Cars[0];
            if (node == null || node is MeshInstance3D) return false;      // box-built loco: no interior
            var spec = sc.Train.Cars[0].Spec;
            if (spec == null || string.IsNullOrEmpty(spec.model)) return false;
            if (spec.model.StartsWith("wap7")) return true;
            int flag = -1;
            LocoSpec ls;
            if (locoCat.TryGetValue(spec.model, out ls) && ls != null) flag = ls.cabInterior;
            if (flag == 0) return false;
            if (flag > 0) return true;
            ulong id = node.GetInstanceId();
            bool has;
            if (!cabInteriorCache.TryGetValue(id, out has))
            {
                int hits = 0;
                try { CabCountInterior(node, node, sc.Train.Cars[0].Length * .5f - 2.8f, 3.3f + CabModelEyeUp, ref hits); } catch { hits = 0; }
                has = hits >= CabInteriorMin;
                cabInteriorCache[id] = has;
            }
            return has;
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
            float ax = Mathf.Abs(p.X);
            if (dz >= CabCutNear && dz <= CabCutFar && dy >= CabCutBottom && ((dy < CabCutTop && ax < CabCutHalfW) || (dy < CabCutPillarTop && ax < CabCutPillarW))) return true;
            return dz >= CabNoseNear && dz <= CabNoseFar && dy >= CabNoseBottom && dy < CabNoseTop && ax < CabNoseHalfW;
        }

        // Quick test: does the bounding box of the triangle touch the cut volumes at all?
        static bool CabTriNear(Vector3 a, Vector3 b, Vector3 c, float ze, float ye)
        {
            float minX = Mathf.Min(a.X, Mathf.Min(b.X, c.X)), maxX = Mathf.Max(a.X, Mathf.Max(b.X, c.X));
            float minY = Mathf.Min(a.Y, Mathf.Min(b.Y, c.Y)), maxY = Mathf.Max(a.Y, Mathf.Max(b.Y, c.Y));
            float minZ = Mathf.Min(a.Z, Mathf.Min(b.Z, c.Z)), maxZ = Mathf.Max(a.Z, Mathf.Max(b.Z, c.Z));
            if (maxZ - ze < CabCutNear || minZ - ze > Mathf.Max(CabCutFar, CabNoseFar)) return false;
            if (maxY - ye < Mathf.Min(CabCutBottom, CabNoseBottom) || minY - ye > Mathf.Max(CabCutPillarTop, CabNoseTop)) return false;
            if (minX > Mathf.Max(CabCutHalfW, CabNoseHalfW) || maxX < -Mathf.Max(CabCutHalfW, CabNoseHalfW)) return false;
            return true;
        }

        // Whole-triangle test (fallback for surfaces that cannot be clipped): any of 15 sample points of the triangle in the cut volumes.
        static bool CabTriInCut(Vector3 a, Vector3 b, Vector3 c, float ze, float ye)
        {
            if (!CabTriNear(a, b, c, ze, ye)) return false;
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

        // ------------------------------------------------------------------ clipping of triangles at the faces of the cut volumes
        static float CabAx(Vector3 p, int axis) { return axis == 0 ? p.X : (axis == 1 ? p.Y : p.Z); }

        static CabVx CabMix(CabVx a, CabVx b, float f)
        {
            var r = new CabVx();
            r.PL = a.PL + (b.PL - a.PL) * f;
            r.PO = a.PO + (b.PO - a.PO) * f;
            var n = a.N + (b.N - a.N) * f;
            r.N = n.LengthSquared() > 1e-12f ? n.Normalized() : a.N;
            r.U = a.U + (b.U - a.U) * f;
            r.U2 = a.U2 + (b.U2 - a.U2) * f;
            r.C = new Color(a.C.R + (b.C.R - a.C.R) * f, a.C.G + (b.C.G - a.C.G) * f, a.C.B + (b.C.B - a.C.B) * f, a.C.A + (b.C.A - a.C.A) * f);
            r.T = new Vector4(a.T.X + (b.T.X - a.T.X) * f, a.T.Y + (b.T.Y - a.T.Y) * f, a.T.Z + (b.T.Z - a.T.Z) * f, a.T.W);
            return r;
        }

        // Splits a convex polygon by the plane coordinate[axis] = v: lo gets the part at or below v, hi the part at or above it.
        static void CabSplit(List<CabVx> poly, int axis, float v, List<CabVx> lo, List<CabVx> hi)
        {
            int n = poly.Count;
            for (int i = 0; i < n; i++)
            {
                var a = poly[i]; var b = poly[(i + 1) % n];
                float da = CabAx(a.PL, axis) - v, db = CabAx(b.PL, axis) - v;
                if (da <= 0f) lo.Add(a);
                if (da >= 0f) hi.Add(a);
                if ((da < 0f && db > 0f) || (da > 0f && db < 0f))
                {
                    var m = CabMix(a, b, da / (da - db));
                    lo.Add(m); hi.Add(m);
                }
            }
        }

        static float CabArea(List<CabVx> p)
        {
            float s = 0f;
            for (int i = 1; i + 1 < p.Count; i++) s += (p[i].PL - p[0].PL).Cross(p[i + 1].PL - p[0].PL).Length();
            return s * .5f;
        }

        // The part of a convex polygon that lies inside the box.
        static List<CabVx> CabInsideBox(List<CabVx> poly, Vector3 mn, Vector3 mx)
        {
            var cur = poly;
            for (int ax = 0; ax < 3; ax++)
            {
                var lo = new List<CabVx>(); var hi = new List<CabVx>();
                CabSplit(cur, ax, CabAx(mn, ax), lo, hi); cur = hi;
                if (cur.Count < 3) return cur;
                lo = new List<CabVx>(); hi = new List<CabVx>();
                CabSplit(cur, ax, CabAx(mx, ax), lo, hi); cur = lo;
                if (cur.Count < 3) return cur;
            }
            return cur;
        }

        static bool CabTouches(List<CabVx> poly, Vector3 mn, Vector3 mx)
        {
            var inside = CabInsideBox(poly, mn, mx);
            return inside.Count >= 3 && CabArea(inside) > CabMinArea;
        }

        // Cuts the box out of a convex polygon: the parts outside the box are added to 'outside', the part inside is dropped.
        static void CabSubtract(List<CabVx> poly, Vector3 mn, Vector3 mx, List<List<CabVx>> outside)
        {
            var rest = poly;
            for (int ax = 0; ax < 3; ax++)
            {
                if (rest.Count < 3) return;
                var lo = new List<CabVx>(); var hi = new List<CabVx>();
                CabSplit(rest, ax, CabAx(mn, ax), lo, hi);
                if (lo.Count >= 3 && CabArea(lo) > CabMinArea) outside.Add(lo);
                rest = hi;
                if (rest.Count < 3) return;
                lo = new List<CabVx>(); hi = new List<CabVx>();
                CabSplit(rest, ax, CabAx(mx, ax), lo, hi);
                if (hi.Count >= 3 && CabArea(hi) > CabMinArea) outside.Add(hi);
                rest = lo;
            }
        }

        // The parts of a triangle that lie outside all the cut boxes (window, centre post, nose). False when the triangle is not touched by the cut.
        static bool CabClipTri(CabVx a, CabVx b, CabVx c, Vector3[] mn, Vector3[] mx, List<List<CabVx>> pieces)
        {
            var cur = new List<List<CabVx>> { new List<CabVx> { a, b, c } };
            bool any = false;
            for (int bi = 0; bi < mn.Length; bi++)
            {
                var next = new List<List<CabVx>>();
                foreach (var poly in cur)
                {
                    if (CabTouches(poly, mn[bi], mx[bi])) { CabSubtract(poly, mn[bi], mx[bi], next); any = true; }
                    else next.Add(poly);
                }
                cur = next;
            }
            if (!any) return false;
            pieces.AddRange(cur);
            return true;
        }

        // One surface of a mesh with the cut applied. a = the surface arrays (changed in place); t = the mesh's transform relative to the loco node.
        // Returns null when nothing is cut.
        static Godot.Collections.Array CabCutSurface(Godot.Collections.Array a, Transform3D t, float ze, float ye)
        {
            var vv = a[(int)Mesh.ArrayType.Vertex];
            if (vv.VariantType == Variant.Type.Nil) return null;
            var verts = vv.AsVector3Array();
            var iv = a[(int)Mesh.ArrayType.Index];
            int[] idx;
            if (iv.VariantType == Variant.Type.Nil)          // mesh without an index list: the triangles are the vertices in order
            {
                idx = new int[verts.Length - verts.Length % 3];
                for (int i = 0; i < idx.Length; i++) idx[i] = i;
            }
            else idx = iv.AsInt32Array();
            if (idx.Length < 3) return null;
            var tv = new Vector3[verts.Length];
            for (int i = 0; i < verts.Length; i++) tv[i] = t * verts[i];

            // the data that can be carried along when a triangle is clipped
            bool plain = true;
            for (int k = (int)Mesh.ArrayType.Custom0; k <= (int)Mesh.ArrayType.Weights; k++) if (a[k].VariantType != Variant.Type.Nil) plain = false;
            Vector3[] nrm = null; Vector2[] uv0 = null, uv1 = null; Color[] col = null; float[] tan = null;
            if (plain)
            {
                var nv = a[(int)Mesh.ArrayType.Normal]; if (nv.VariantType != Variant.Type.Nil) nrm = nv.AsVector3Array();
                var uvv = a[(int)Mesh.ArrayType.TexUV]; if (uvv.VariantType != Variant.Type.Nil) uv0 = uvv.AsVector2Array();
                var u2v = a[(int)Mesh.ArrayType.TexUV2]; if (u2v.VariantType != Variant.Type.Nil) uv1 = u2v.AsVector2Array();
                var cv = a[(int)Mesh.ArrayType.Color]; if (cv.VariantType != Variant.Type.Nil) col = cv.AsColorArray();
                var tgv = a[(int)Mesh.ArrayType.Tangent]; if (tgv.VariantType != Variant.Type.Nil) tan = tgv.AsFloat32Array();
                if (nrm != null && nrm.Length == 0) nrm = null;
                if (uv0 != null && uv0.Length == 0) uv0 = null;
                if (uv1 != null && uv1.Length == 0) uv1 = null;
                if (col != null && col.Length == 0) col = null;
                if (tan != null && tan.Length == 0) tan = null;
                if ((nrm != null && nrm.Length != verts.Length) || (uv0 != null && uv0.Length != verts.Length) || (uv1 != null && uv1.Length != verts.Length)
                    || (col != null && col.Length != verts.Length) || (tan != null && tan.Length != verts.Length * 4)) plain = false;
            }

            if (!plain)         // fallback: leave out every whole triangle that touches the cut
            {
                var keepW = new List<int>(idx.Length);
                for (int i = 0; i + 2 < idx.Length; i += 3)
                {
                    if (CabTriInCut(tv[idx[i]], tv[idx[i + 1]], tv[idx[i + 2]], ze, ye)) continue;
                    keepW.Add(idx[i]); keepW.Add(idx[i + 1]); keepW.Add(idx[i + 2]);
                }
                if (keepW.Count == idx.Length) return null;
                if (keepW.Count == 0) { keepW.Add(idx[0]); keepW.Add(idx[0]); keepW.Add(idx[0]); }     // a surface may not be empty: one degenerate triangle
                a[(int)Mesh.ArrayType.Index] = Variant.From(keepW.ToArray());
                return a;
            }

            var boxMn = new Vector3[]
            {
                new Vector3(-CabCutHalfW, ye + CabCutBottom, ze + CabCutNear),         // window
                new Vector3(-CabCutPillarW, ye + CabCutBottom, ze + CabCutNear),       // centre post
                new Vector3(-CabNoseHalfW, ye + CabNoseBottom, ze + CabNoseNear)       // nose beyond the dash
            };
            var boxMx = new Vector3[]
            {
                new Vector3(CabCutHalfW, ye + CabCutTop, ze + CabCutFar),
                new Vector3(CabCutPillarW, ye + CabCutPillarTop, ze + CabCutFar),
                new Vector3(CabNoseHalfW, ye + CabNoseTop, ze + CabNoseFar)
            };

            var oV = new List<Vector3>(verts);
            var oN = nrm != null ? new List<Vector3>(nrm) : null;
            var oU = uv0 != null ? new List<Vector2>(uv0) : null;
            var oU2 = uv1 != null ? new List<Vector2>(uv1) : null;
            var oC = col != null ? new List<Color>(col) : null;
            var oT = tan != null ? new List<float>(tan) : null;

            CabVx Make(int i)
            {
                var r = new CabVx { PL = tv[i], PO = verts[i] };
                if (nrm != null) r.N = nrm[i];
                if (uv0 != null) r.U = uv0[i];
                if (uv1 != null) r.U2 = uv1[i];
                if (col != null) r.C = col[i];
                if (tan != null) r.T = new Vector4(tan[4 * i], tan[4 * i + 1], tan[4 * i + 2], tan[4 * i + 3]);
                return r;
            }
            int Add(CabVx v)
            {
                oV.Add(v.PO);
                if (oN != null) oN.Add(v.N);
                if (oU != null) oU.Add(v.U);
                if (oU2 != null) oU2.Add(v.U2);
                if (oC != null) oC.Add(v.C);
                if (oT != null) { oT.Add(v.T.X); oT.Add(v.T.Y); oT.Add(v.T.Z); oT.Add(v.T.W); }
                return oV.Count - 1;
            }

            var keep = new List<int>(idx.Length);
            var pieces = new List<List<CabVx>>();
            bool changed = false;
            for (int i = 0; i + 2 < idx.Length; i += 3)
            {
                int i0 = idx[i], i1 = idx[i + 1], i2 = idx[i + 2];
                if (!CabTriNear(tv[i0], tv[i1], tv[i2], ze, ye)) { keep.Add(i0); keep.Add(i1); keep.Add(i2); continue; }
                pieces.Clear();
                if (!CabClipTri(Make(i0), Make(i1), Make(i2), boxMn, boxMx, pieces)) { keep.Add(i0); keep.Add(i1); keep.Add(i2); continue; }
                changed = true;
                foreach (var poly in pieces)
                {
                    int b0 = Add(poly[0]);
                    for (int k = 1; k + 1 < poly.Count; k++)
                    {
                        int b1 = Add(poly[k]), b2 = Add(poly[k + 1]);
                        keep.Add(b0); keep.Add(b1); keep.Add(b2);
                    }
                }
            }
            if (!changed) return null;
            if (keep.Count == 0) { keep.Add(0); keep.Add(0); keep.Add(0); }
            a[(int)Mesh.ArrayType.Vertex] = Variant.From(oV.ToArray());
            if (oN != null) a[(int)Mesh.ArrayType.Normal] = Variant.From(oN.ToArray());
            if (oU != null) a[(int)Mesh.ArrayType.TexUV] = Variant.From(oU.ToArray());
            if (oU2 != null) a[(int)Mesh.ArrayType.TexUV2] = Variant.From(oU2.ToArray());
            if (oC != null) a[(int)Mesh.ArrayType.Color] = Variant.From(oC.ToArray());
            if (oT != null) a[(int)Mesh.ArrayType.Tangent] = Variant.From(oT.ToArray());
            a[(int)Mesh.ArrayType.Index] = Variant.From(keep.ToArray());
            return a;
        }

        // A copy of src with the cut volumes cut out of it; null when nothing would be removed.
        // t = this mesh's transform relative to the loco node.
        ArrayMesh CabCutMesh(Mesh src, Transform3D t, float ze, float ye)
        {
            try
            {
                var srcAm = src as ArrayMesh;       // only ArrayMesh reports the primitive type of a surface
                if (srcAm == null) return null;
                float hw = Mathf.Max(CabCutHalfW, CabNoseHalfW);
                float yLo = Mathf.Min(CabCutBottom, CabNoseBottom), yHi = Mathf.Max(CabCutPillarTop, CabNoseTop);
                float zHi = Mathf.Max(CabCutFar, CabNoseFar);
                var box = new Aabb(new Vector3(-hw, ye + yLo, ze + CabCutNear), new Vector3(2f * hw, yHi - yLo, zHi - CabCutNear));
                if (!(t * src.GetAabb()).Intersects(box)) return null;
                int cnt = src.GetSurfaceCount();
                var arr = new Godot.Collections.Array[cnt];
                bool changed = false;
                for (int s = 0; s < cnt; s++)
                {
                    arr[s] = src.SurfaceGetArrays(s);
                    if (srcAm.SurfaceGetPrimitiveType(s) != Mesh.PrimitiveType.Triangles) continue;
                    var res = CabCutSurface(arr[s], t, ze, ye);
                    if (res != null) { arr[s] = res; changed = true; }
                }
                if (!changed) return null;
                var am = new ArrayMesh();
                for (int s = 0; s < cnt; s++)
                {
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
                var t = CabRel(mi, holder);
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
