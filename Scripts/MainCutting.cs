using Godot;
using System.Collections.Generic;

namespace TNBCY
{
    // v5.166 / APK 210 DRAFT: a real rail CUTTING on the approach to Moula Ali (the last ~500 m before the station throat, node D2600).
    //  - The ground beside the tracks RISES into two earth banks (about 4.5 m high on the east side, 4 m on the west side, the height wanders a little along the line).
    //    Seen from the cab the train runs in a trench: level shoulder (5.4 m beyond the outermost track), a steep concave face, a rounded crest and a gentle back slope down to the field.
    //  - Real ground colour: red-brown laterite soil with strata bands, rain gullies, dusty tan patches and grass tufts. The fine grain is taken from the ground shader's own dirt and grass textures
    //    (SCENERY_RULES.txt rule 7); the back slope turns to grass and straw so it fades into the field.
    //  - Patches of green erosion-control netting with steel mesh and anchor plates cover parts of the face (like the reference photo of a netted railway cutting).
    //  - Everything that already stands in the area (fences, houses, trees, bushes: the MultiMeshes) is lifted onto the bank, the reverse of the embankment sink (MainEmbank.cs EmbSink).
    //  - East side starts 120 m past D2500 (the loops have joined the mains there), west side starts where the yard lead has left (D2500 + 520 m), both end 50 m before D2600 and fade in and out over 70 m,
    //    so there is no sudden step. Lateral extent of the mains is measured from the track graph, the yard tracks (mly_lead, mly_y1_run, mly_y2_out, mly_y2_run) are not counted.
    // Started from BushAuto (CutTick, twice a second). One build only. Everything is inside try / catch: if anything fails the ground stays as it was.
    // NOTE: written without a compiler or a test run: look for "Cutting built" or "Cutting skipped" in the Output panel.
    public partial class Main
    {
        const float CutShoulder = 5.4f, CutStep = 3f, CutReach = 21f, CutBefore = 50f, CutLen = 520f, CutWin = 36f;
        const int CutCols = 25;
        static readonly float[] CutPU = { 0f, 1.2f, 2.6f, 4.2f, 5.8f, 6.9f, 8.2f, 10f, 13f, 17f, 21f };      // metres beyond the shoulder
        static readonly float[] CutPH = { 0f, .9f, 2.0f, 3.2f, 4.2f, 4.5f, 4.55f, 4.3f, 3.0f, 1.2f, 0f };    // height of the bank there

        const string CutShader = @"
shader_type spatial;
render_mode diffuse_lambert, specular_disabled;
uniform sampler2D grass_tex : source_color, filter_linear_mipmap_anisotropic, repeat_enable;
uniform sampler2D dirt_tex : source_color, filter_linear_mipmap_anisotropic, repeat_enable;
float hs(vec2 p) { return fract(sin(dot(p, vec2(127.1, 311.7))) * 43758.5453); }
float vn(vec2 p) {
    vec2 i = floor(p); vec2 f = fract(p); f = f * f * (3.0 - 2.0 * f);
    return mix(mix(hs(i), hs(i + vec2(1.0, 0.0)), f.x), mix(hs(i + vec2(0.0, 1.0)), hs(i + vec2(1.0, 1.0)), f.x), f.y);
}
float fb(vec2 p) {
    float a = 0.5; float s = 0.0;
    for (int i = 0; i < 4; i++) { s += a * vn(p); p = p * 2.03 + vec2(5.3, 1.7); a *= 0.5; }
    return s;
}
void fragment() {
    vec2 q = UV;
    float sd = COLOR.r;
    float face = COLOR.g;
    float top = COLOR.b;
    float fd = smoothstep(50.0, 260.0, length(VERTEX));
    float big = fb(q * vec2(0.03, 0.08) + sd * 7.0);
    float mid = fb(q * vec2(0.2, 0.3) + 9.0);
    vec3 soil = mix(vec3(0.48, 0.23, 0.16), vec3(0.64, 0.36, 0.25), smoothstep(0.3, 0.7, big));
    soil = mix(soil, vec3(0.72, 0.56, 0.40), smoothstep(0.58, 0.85, mid) * 0.45);
    float bands = sin(q.y * 2.2 + big * 7.0 + sd * 3.0);
    soil *= 0.9 + 0.1 * bands;
    float gul = smoothstep(0.62, 0.9, vn(vec2(q.x * 1.6 + sd * 13.0, q.y * 0.07)));
    soil *= 1.0 - 0.3 * gul * (1.0 - top);
    float dg = dot(texture(dirt_tex, q * 0.18).rgb, vec3(0.3333));
    soil *= 1.0 + clamp(dg - 0.4, -0.25, 0.25) * (1.0 - 0.7 * fd);
    float gm = smoothstep(0.55, 0.8, fb(q * vec2(0.5, 0.7) + 11.0)) * (0.5 * (1.0 - face) + 0.2);
    gm += top * smoothstep(0.3, 0.55, fb(q * 0.18 + 3.0)) * 0.9;
    gm = clamp(gm, 0.0, 0.95);
    vec3 gcol = mix(vec3(0.34, 0.46, 0.18), vec3(0.62, 0.57, 0.34), smoothstep(0.35, 0.75, vn(q * 0.11)));
    float gg = dot(texture(grass_tex, q * 0.35).rgb, vec3(0.3333));
    gcol *= 1.0 + clamp(gg - 0.4, -0.25, 0.25);
    vec3 col = mix(soil, gcol, gm);
    float npat = smoothstep(0.46, 0.54, vn(vec2(q.x * 0.018 + sd * 9.0, 1.0)));
    float lim = 0.55 + 0.35 * vn(vec2(q.x * 0.05 + sd * 4.0, 2.0));
    float net = npat * (1.0 - smoothstep(lim - 0.06, lim, face)) * (1.0 - top);
    vec3 ncol = vec3(0.23, 0.36, 0.20) * (0.8 + 0.4 * fb(q * vec2(0.9, 0.6)));
    vec2 dq = vec2(q.x + q.y, q.x - q.y) * 1.9;
    vec2 gq = abs(fract(dq) - 0.5);
    float msh = smoothstep(0.38, 0.5, max(gq.x, gq.y));
    ncol = mix(ncol, ncol * 0.55 + vec3(0.04), msh * 0.6 * (1.0 - fd));
    vec2 pg = fract(vec2(q.x / 6.0, q.y / 5.0)) - 0.5;
    float plate = 1.0 - smoothstep(0.16, 0.2, max(abs(pg.x) * 6.0, abs(pg.y) * 5.0));
    ncol = mix(ncol, vec3(0.72, 0.74, 0.76), plate * (1.0 - 0.6 * fd));
    col = mix(col, ncol, net);
    ALBEDO = pow(col, vec3(2.2));
    ROUGHNESS = 0.97;
}";

        object cutGraph; bool cutBuilt, cutGiveUp, cutTexOk;
        int cutN, cutPasses, cutTexTries; ulong cutLast;
        float cutS0, cutSb; readonly float[] cutSa = new float[2]; readonly bool[] cutOn = new bool[2];
        Vector3[] cutPos, cutDir, cutRgt; float[] cutLo, cutHi; Vector4 cutBox;
        ShaderMaterial cutMat; readonly List<MeshInstance3D> cutMeshes = new List<MeshInstance3D>();
        readonly HashSet<ulong> cutLifted = new HashSet<ulong>();

        // ------------------------------------------------------------------ shape
        static float CutTan(int i)
        {
            int n = CutPU.Length, a = Mathf.Max(0, i - 1), b = Mathf.Min(n - 1, i + 1);
            return (CutPH[b] - CutPH[a]) / (CutPU[b] - CutPU[a]);
        }

        // height of the bank u metres beyond the level shoulder (smooth curve through the control points above)
        static float CutProfile(float u)
        {
            if (u <= 0f || u >= CutReach) return 0f;
            int n = CutPU.Length, i = 0;
            while (i < n - 2 && u > CutPU[i + 1]) i++;
            float x0 = CutPU[i], dx = CutPU[i + 1] - x0, t = (u - x0) / dx, t2 = t * t, t3 = t2 * t;
            float h = (2f * t3 - 3f * t2 + 1f) * CutPH[i] + (t3 - 2f * t2 + t) * dx * CutTan(i) + (-2f * t3 + 3f * t2) * CutPH[i + 1] + (t3 - t2) * dx * CutTan(i + 1);
            return Mathf.Max(0f, h);
        }

        // the height wanders a little along the line, so the crest is not a ruler line
        static float CutMul(float s) { return 1f + .10f * Mathf.Sin(s * .011f) + .07f * Mathf.Sin(s * .037f + 1.3f); }

        // 1 inside the stretch of that side, fading to 0 over EmbRamp metres at both ends (side 0 = east, 1 = west)
        float CutF(int side, float s) { return EmbSs(cutSa[side] - EmbRamp, cutSa[side], s) * (1f - EmbSs(cutSb, cutSb + EmbRamp, s)); }

        // height of the bank above the normal ground at a world point (0 outside the area and on the track and its shoulder)
        internal float CutHeightAt(Vector3 p)
        {
            if (!cutBuilt) return 0f;
            if (p.X < cutBox.X || p.Z < cutBox.Y || p.X > cutBox.X + cutBox.Z || p.Z > cutBox.Y + cutBox.W) return 0f;
            int lo = 0, hi = cutN - 1;
            while (lo < hi) { int mid = (lo + hi) / 2; if (cutPos[mid].Z > p.Z) lo = mid + 1; else hi = mid; }
            int best = -1; float bd = 1e30f;
            int k0 = Mathf.Max(0, lo - 40), k1 = Mathf.Min(cutN - 1, lo + 40);
            for (int k = k0; k <= k1; k++)
            {
                float dx = cutPos[k].X - p.X, dz = cutPos[k].Z - p.Z, d2 = dx * dx + dz * dz;
                if (d2 < bd) { bd = d2; best = k; }
            }
            if (best < 0 || bd > 70f * 70f) return 0f;
            float vx = p.X - cutPos[best].X, vz = p.Z - cutPos[best].Z;
            float along = vx * cutDir[best].X + vz * cutDir[best].Z, lat = vx * cutRgt[best].X + vz * cutRgt[best].Z;
            float s = cutS0 + best * CutStep + along, u; int side;
            if (lat > cutHi[best] + CutShoulder) { side = 0; u = lat - cutHi[best] - CutShoulder; }
            else if (lat < cutLo[best] - CutShoulder) { side = 1; u = cutLo[best] - CutShoulder - lat; }
            else return 0f;
            if (!cutOn[side] || u >= CutReach) return 0f;
            return CutF(side, s) * CutMul(s) * (side == 0 ? 1f : .88f) * CutProfile(u);
        }

        // ------------------------------------------------------------------ tick (called from BushAuto, twice a second)
        internal void CutTick()
        {
            try
            {
                if (cutGiveUp || sc == null || sc.Graph == null || !MoulaliStation.Applied) return;
                if (cutGraph != null && !ReferenceEquals(cutGraph, sc.Graph)) CutReset();
                if (cutGraph == null)
                {
                    cutGraph = sc.Graph;
                    try { CutBuild(); }
                    catch (System.Exception ex) { GD.PrintErr("Cutting build: " + ex.Message); cutGiveUp = true; CutDrop(); }
                    return;
                }
                if (!cutBuilt) return;
                if (!cutTexOk) CutTextures();
                ulong now = Time.GetTicksMsec();
                if (cutPasses < 30 && now - cutLast > 4000UL) { cutLast = now; cutPasses++; CutLift(); }
            }
            catch (System.Exception ex) { GD.PrintErr("Cutting: " + ex.Message); }
        }

        void CutDrop()
        {
            foreach (var m in cutMeshes) if (GodotObject.IsInstanceValid(m)) m.QueueFree();
            cutMeshes.Clear(); cutBuilt = false;
        }

        void CutReset()
        {
            CutDrop(); cutGraph = null; cutTexOk = false; cutTexTries = 0; cutPasses = 0; cutLifted.Clear(); cutMat = null;
        }

        // the bank uses the ground's own dirt and grass textures for its fine grain
        void CutTextures()
        {
            if (cutTexOk || cutMat == null) return;
            if (++cutTexTries > 240) { cutTexOk = true; return; }
            foreach (Node ch in GetChildren())
            {
                var mi = ch as MeshInstance3D; if (mi == null) continue;
                var pm = mi.Mesh as PlaneMesh; if (pm == null || pm.Size.X < 3000f) continue;
                var sm = mi.MaterialOverride as ShaderMaterial; if (sm == null || sm.Shader == null) continue;
                if (!sm.Shader.Code.Contains("dirt_tex")) continue;
                var g = sm.GetShaderParameter("grass_tex"); var d = sm.GetShaderParameter("dirt_tex");
                if (g.VariantType != Variant.Type.Object || d.VariantType != Variant.Type.Object) continue;
                cutMat.SetShaderParameter("grass_tex", g); cutMat.SetShaderParameter("dirt_tex", d);
                cutTexOk = true; return;
            }
        }

        // ------------------------------------------------------------------ build
        void CutBuild()
        {
            var rc = new RouteCentre(sc.Graph);
            float sd = rc.NodeS("D2600"), s25 = rc.NodeS("D2500");
            if (sd < 600f || s25 < 0f || sd <= s25 + 300f) { GD.Print("Cutting skipped: nodes D2500 / D2600 not found"); cutGiveUp = true; return; }
            cutSb = sd - CutBefore;
            cutSa[0] = Mathf.Max(s25 + 120f, cutSb - CutLen);                                // east: the loops have joined the mains
            cutSa[1] = Mathf.Max(s25 + MoulaliStation.LeadLen, cutSb - CutLen);              // west: the yard lead has left the main
            cutOn[0] = cutSb - cutSa[0] > 150f; cutOn[1] = cutSb - cutSa[1] > 120f;
            if (!cutOn[0] && !cutOn[1]) { GD.Print("Cutting skipped: the stretch before Moula Ali is too short"); cutGiveUp = true; return; }
            float sMin = 1e9f;
            for (int i = 0; i < 2; i++) if (cutOn[i] && cutSa[i] < sMin) sMin = cutSa[i];
            cutS0 = sMin - EmbRamp - 6f;
            float s1 = cutSb + EmbRamp + 6f;
            if (rc.Total < s1 + 1f) { GD.Print("Cutting skipped: the route is too short"); cutGiveUp = true; return; }
            int n = Mathf.CeilToInt((s1 - cutS0) / CutStep) + 1;
            cutN = n; cutPos = new Vector3[n]; cutDir = new Vector3[n]; cutRgt = new Vector3[n];
            for (int k = 0; k < n; k++)
            {
                rc.At(cutS0 + k * CutStep, out Vector3 p, out Vector3 d);
                cutPos[k] = p; cutDir[k] = d; cutRgt[k] = Right(d);
            }

            // sideways extent of the tracks at every sample (the yard tracks are not counted), smoothed over +-5 samples
            var allPts = new List<Vector3>();
            foreach (var ed in sc.Graph.Edges.Values)
            {
                if (ed == null || ed.Virtual) continue;
                string id = ed.Id;
                if (id != null && (id == MoulaliStation.EdgeLead || id == MoulaliStation.EdgeY1 || id == MoulaliStation.EdgeY2Out || id == MoulaliStation.EdgeY2)) continue;
                allPts.AddRange(ed.Pts);
            }
            var lo0 = new float[n]; var hi0 = new float[n];
            for (int k = 0; k < n; k++)
            {
                float lmin = 0f, lmax = 0f; Vector3 p0 = cutPos[k], d0 = cutDir[k], r0 = cutRgt[k];
                for (int j = 0; j < allPts.Count; j++)
                {
                    if (Mathf.Abs(allPts[j].Z - p0.Z) > 60f) continue;
                    float vx = allPts[j].X - p0.X, vz = allPts[j].Z - p0.Z;
                    float al = vx * d0.X + vz * d0.Z; if (al < -8f || al > 8f) continue;
                    float lat = vx * r0.X + vz * r0.Z; if (lat < -CutWin || lat > CutWin) continue;
                    if (lat < lmin) lmin = lat;
                    if (lat > lmax) lmax = lat;
                }
                lo0[k] = lmin; hi0[k] = lmax;
            }
            cutLo = new float[n]; cutHi = new float[n];
            for (int k = 0; k < n; k++)
            {
                float lmin = 0f, lmax = 0f;
                for (int w = Mathf.Max(0, k - 5); w <= Mathf.Min(n - 1, k + 5); w++) { if (lo0[w] < lmin) lmin = lo0[w]; if (hi0[w] > lmax) lmax = hi0[w]; }
                cutLo[k] = lmin; cutHi[k] = lmax;
            }

            float minX = 1e9f, minZ = 1e9f, maxX = -1e9f, maxZ = -1e9f;
            for (int k = 0; k < n; k++)
            {
                minX = Mathf.Min(minX, cutPos[k].X); maxX = Mathf.Max(maxX, cutPos[k].X);
                minZ = Mathf.Min(minZ, cutPos[k].Z); maxZ = Mathf.Max(maxZ, cutPos[k].Z);
            }
            float pad = CutWin + CutShoulder + CutReach + 20f;
            cutBox = new Vector4(minX - pad, minZ - pad, maxX - minX + 2f * pad, maxZ - minZ + 2f * pad);

            cutMat = new ShaderMaterial { Shader = new Shader { Code = CutShader } };
            cutBuilt = true;
            for (int side = 0; side < 2; side++) if (cutOn[side]) CutBuildMesh(side);
            GD.Print("Cutting built before Moula Ali: east " + (cutOn[0] ? Mathf.RoundToInt(cutSb - cutSa[0]) + " m" : "none") + ", west " + (cutOn[1] ? Mathf.RoundToInt(cutSb - cutSa[1]) + " m" : "none"));
        }

        void CutBuildMesh(int side)
        {
            int n = cutN, m = CutCols;
            var us = new float[m]; var slant = new float[m]; var hf = new float[m];
            for (int j = 0; j < m; j++) { us[j] = CutReach * j / (m - 1); hf[j] = CutProfile(us[j]); }
            for (int j = 1; j < m; j++) { float du = us[j] - us[j - 1], dh = hf[j] - hf[j - 1]; slant[j] = slant[j - 1] + Mathf.Sqrt(du * du + dh * dh); }
            var pts = new Vector3[n * m]; var nor = new Vector3[n * m]; var uv = new Vector2[n * m]; var col = new Color[n * m];
            float sideMul = side == 0 ? 1f : .88f;
            for (int k = 0; k < n; k++)
            {
                float s = cutS0 + k * CutStep, mul = CutF(side, s) * CutMul(s) * sideMul;
                for (int j = 0; j < m; j++)
                {
                    float lat = side == 0 ? cutHi[k] + CutShoulder + us[j] : cutLo[k] - CutShoulder - us[j];
                    Vector3 p = cutPos[k] + cutRgt[k] * lat; p.Y = mul * hf[j] - .04f;
                    int ix = k * m + j;
                    pts[ix] = p; uv[ix] = new Vector2(s - cutS0, slant[j]);
                    col[ix] = new Color(side, Mathf.Clamp(us[j] / 5.8f, 0f, 1f), Mathf.Clamp((us[j] - 6f) / 3f, 0f, 1f), 1f);
                }
            }
            for (int k = 0; k < n; k++)
                for (int j = 0; j < m; j++)
                {
                    Vector3 ds = pts[Mathf.Min(n - 1, k + 1) * m + j] - pts[Mathf.Max(0, k - 1) * m + j];
                    Vector3 du = pts[k * m + Mathf.Min(m - 1, j + 1)] - pts[k * m + Mathf.Max(0, j - 1)];
                    Vector3 nn = ds.Cross(du);
                    if (nn.LengthSquared() < 1e-8f) nn = Vector3.Up;
                    nn = nn.Normalized(); if (nn.Y < 0f) nn = -nn;
                    nor[k * m + j] = nn;
                }
            var st = new SurfaceTool(); st.Begin(Mesh.PrimitiveType.Triangles);
            for (int k = 0; k + 1 < n; k++)
                for (int j = 0; j + 1 < m; j++)
                {
                    int a = k * m + j, b = k * m + j + 1, c = (k + 1) * m + j + 1, d = (k + 1) * m + j;
                    CutTri(st, pts, nor, uv, col, a, b, c);
                    CutTri(st, pts, nor, uv, col, a, c, d);
                }
            var mesh = new MeshInstance3D { Mesh = st.Commit(), MaterialOverride = cutMat, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off };
            mesh.VisibilityRangeEnd = 3000f;
            AddChild(mesh); cutMeshes.Add(mesh);
        }

        // one triangle that always faces up (clockwise seen from above is the front face in Godot)
        static void CutTri(SurfaceTool st, Vector3[] pts, Vector3[] nor, Vector2[] uv, Color[] col, int a, int b, int c)
        {
            float cy = (pts[b].Z - pts[a].Z) * (pts[c].X - pts[b].X) - (pts[b].X - pts[a].X) * (pts[c].Z - pts[b].Z);
            if (cy > 0f) { int t = b; b = c; c = t; }
            st.SetColor(col[a]); st.SetUV(uv[a]); st.SetNormal(nor[a]); st.AddVertex(pts[a]);
            st.SetColor(col[b]); st.SetUV(uv[b]); st.SetNormal(nor[b]); st.AddVertex(pts[b]);
            st.SetColor(col[c]); st.SetUV(uv[c]); st.SetNormal(nor[c]); st.AddVertex(pts[c]);
        }

        // ------------------------------------------------------------------ everything already standing in the area goes up with the ground
        void CutLift()
        {
            if (!cutBuilt) return;
            var zone = new Aabb(new Vector3(cutBox.X, -60f, cutBox.Y), new Vector3(cutBox.Z, 120f, cutBox.W));
            int moved = 0;
            var list = new List<MultiMeshInstance3D>();
            foreach (Node ch in GetChildren()) { var m0 = ch as MultiMeshInstance3D; if (m0 != null) list.Add(m0); }
            foreach (var t in tlsTiles)       // pieces that the route tiles took out of the scene (far from the train) are lifted too
                foreach (var gi in t.Nodes) { var m1 = gi as MultiMeshInstance3D; if (m1 != null && GodotObject.IsInstanceValid(m1) && m1.GetParent() == null) list.Add(m1); }
            foreach (var mmi in list)
            {
                if (mmi == null || mmi.Multimesh == null) continue;
                if (!cutLifted.Add(mmi.GetInstanceId())) continue;
                var mm = mmi.Multimesh;
                if (mm.TransformFormat != MultiMesh.TransformFormatEnum.Transform3D || mm.InstanceCount < 1) continue;
                Vector3 off = mmi.Position;
                var ab = mmi.GetAabb();
                if (ab.Size.LengthSquared() > .0001f)
                {
                    var g = new Aabb(ab.Position + off, ab.Size);
                    if (!g.Intersects(zone)) continue;
                }
                int cnt = mm.InstanceCount;
                for (int i = 0; i < cnt; i++)
                {
                    Transform3D t = mm.GetInstanceTransform(i);
                    float h = CutHeightAt(t.Origin + off);
                    if (h <= .02f) continue;
                    t.Origin = new Vector3(t.Origin.X, t.Origin.Y + h, t.Origin.Z);
                    mm.SetInstanceTransform(i, t); moved++;
                }
            }
            if (moved > 0)
            {
                try { RefreshVisibilityAnchors(); } catch (System.Exception ex) { GD.PrintErr("Cutting anchors: " + ex.Message); }
                GD.Print("Cutting: " + moved + " fences, trees, bushes and houses lifted onto the bank");
            }
        }
    }
}
