using Godot;
using System.Collections.Generic;
using System.Threading.Tasks;

namespace TNBCY
{
    // v5.119 / APK 164: railway embankment (the km posts: post N stands N * 1000 + 765 m along the Down main).
    // DRAFT (new tracks): the embankment now runs from km 2.6 to km 5.0, the whole length of the new stabling tracks (Scripts/Core/NewTracks.cs, MainNewTracks.cs),
    // and its width follows every track up to 36 m beside the Down main, so the loop track and both stabling tracks stand on it.
    // The distance along the line now follows the real Down main node by node (RouteCentre), so km 5.0 is really 5 km from the start point.
    //  - The track and its level shoulder (5.2 m beyond the outermost track) stay where they are, like the ballast bed in the reference photo.
    //  - The ground beside the track is taken down by 1.1 m: a straight slope of 2.6 m, a flat field 38 m wide, then it rises back to the normal ground over 40 m.
    //    At both ends of the stretch the lowering fades in and out over 70 m, so there is no sudden step.
    //  - How: the big ground plane gets a hole (a small mask texture, see GroundShaderV89 in MainGroundV89.cs), and a lowered ground mesh that uses the SAME ground material
    //    (so season, rain, mud and colour match) fills the hole. The mesh marks its vertices with UV (-1,-1), so the shader never cuts a hole in it.
    //  - Trees, bushes, rocks and grass already placed in that area (MultiMeshes) are moved down with the ground, and the new bushes of MainBushes.cs are placed at the ground height.
    //    The route tiles (MainTiles.cs) take far pieces out of the scene, so the pieces held by the tiles are sunk too (they are found through tlsTiles).
    // Started from BushTick (the tiny autoload BushAuto calls it twice a second). Every step is inside try / catch: if anything fails, the ground stays as it was.
    public partial class Main
    {
        const float EmbKmFrom = 2.6f, EmbKmTo = 5.0f, EmbDatum = 765f;
        const float EmbRamp = 70f, EmbStep = 2f;
        const float EmbDepth = 1.1f, EmbTop = 5.2f, EmbSlope = 2.6f, EmbFlat = 38f, EmbBlend = 40f, EmbThr = .04f;
        const float EmbWin = 36f, EmbMargin = 120f;      // sideways reach of the tracks that are measured; extra ground around the stretch for the mask texture

        object embGraph; bool embBuilt, embReady, embGiveUp;
        int embN, embW, embH, embWait, embPasses; ulong embLast;
        float embS0, embSa, embSb;
        Vector3[] embPos, embDir, embRgt; float[] embLo, embHi;
        Vector4 embBox; ImageTexture embTex; Task<byte[]> embTask;
        MeshInstance3D embMesh, embPlane; ShaderMaterial embApplied;
        readonly HashSet<ulong> embSunk = new HashSet<ulong>();

        // ------------------------------------------------------------------ shape
        static float EmbSs(float a, float b, float x)
        {
            x = Mathf.Clamp((x - a) / (b - a), 0f, 1f);
            return x * x * (3f - 2f * x);
        }

        // 1 inside the stretch, fading to 0 over EmbRamp metres at both ends
        static float EmbFS(float s, float sa, float sb) { return EmbSs(sa - EmbRamp, sa, s) * (1f - EmbSs(sb, sb + EmbRamp, s)); }

        // how deep the ground lies u metres outside the level shoulder (0 = on the shoulder)
        static float EmbProfile(float u)
        {
            if (u <= 0f) return 0f;
            if (u < EmbSlope) return EmbDepth * u / EmbSlope;
            if (u < EmbSlope + EmbFlat) return EmbDepth;
            float t = (u - EmbSlope - EmbFlat) / EmbBlend;
            if (t >= 1f) return 0f;
            return EmbDepth * (1f - t * t * (3f - 2f * t));
        }

        // depth of the lowered ground below the normal ground at a world point (0 outside the area, 0 on the track and its shoulder)
        internal float EmbDepthAt(Vector3 p)
        {
            if (!embReady || embN < 2) return 0f;
            if (p.X < embBox.X || p.Z < embBox.Y || p.X > embBox.X + embBox.Z || p.Z > embBox.Y + embBox.W) return 0f;
            // the samples run along the line with z falling, so the nearest ones are found by a binary search on z and a short scan around it
            int lo = 0, hi = embN - 1;
            while (lo < hi) { int mid = (lo + hi) / 2; if (embPos[mid].Z > p.Z) lo = mid + 1; else hi = mid; }
            int best = -1; float bd = 1e30f;
            int k0 = Mathf.Max(0, lo - 80), k1 = Mathf.Min(embN - 1, lo + 80);
            for (int k = k0; k <= k1; k++)
            {
                float dx = embPos[k].X - p.X, dz = embPos[k].Z - p.Z, d2 = dx * dx + dz * dz;
                if (d2 < bd) { bd = d2; best = k; }
            }
            if (best < 0 || bd > 130f * 130f) return 0f;
            float vx = p.X - embPos[best].X, vz = p.Z - embPos[best].Z;
            float along = vx * embDir[best].X + vz * embDir[best].Z, lat = vx * embRgt[best].X + vz * embRgt[best].Z;
            float s = embS0 + best * EmbStep + along;
            float u = lat > embHi[best] ? lat - embHi[best] : (lat < embLo[best] ? embLo[best] - lat : 0f);
            return EmbFS(s, embSa, embSb) * EmbProfile(u);
        }

        // ------------------------------------------------------------------ tick (called from BushTick, twice a second)
        internal void EmbTick()
        {
            try { NtTick(); }      // DRAFT: the new tracks' wall, buffer stops and stabled coaches (MainNewTracks.cs)
            catch (System.Exception ex) { GD.PrintErr("New tracks scenery: " + ex.Message); }
            if (embGiveUp || sc == null || sc.Graph == null) return;
            if (embGraph != null && !ReferenceEquals(embGraph, sc.Graph)) { EmbReset(); }
            if (embGraph == null)
            {
                embGraph = sc.Graph;
                try { EmbBuild(); }
                catch (System.Exception ex) { GD.PrintErr("Embankment build: " + ex.Message); embGiveUp = true; EmbDropMesh(); return; }
                if (embGiveUp) { EmbDropMesh(); return; }
            }
            if (!embReady)
            {
                if (embTask == null || !embTask.IsCompleted) return;
                if (embTask.IsFaulted) { GD.PrintErr("Embankment mask failed"); embGiveUp = true; EmbDropMesh(); return; }
                if (embTex == null)
                {
                    var img = Image.CreateFromData(embW, embH, false, Image.Format.R8, embTask.Result);
                    embTex = ImageTexture.CreateFromImage(img);
                }
                if (EmbApply())
                {
                    embReady = true; embLast = Time.GetTicksMsec(); embPasses = 0;
                    EmbSink(); embPasses = 1;
                    GD.Print("Embankment km " + EmbKmFrom + " to " + EmbKmTo + " ready");
                }
                else if (++embWait > 240) { GD.PrintErr("Embankment: ground not found"); embGiveUp = true; EmbDropMesh(); }
                return;
            }
            EmbApply();                       // the weather build replaces the ground material once: follow it
            ulong now = Time.GetTicksMsec();
            if (embPasses < 30 && now - embLast > 4000UL) { embLast = now; embPasses++; EmbSink(); }
        }

        void EmbDropMesh()
        {
            if (embMesh != null && GodotObject.IsInstanceValid(embMesh)) embMesh.QueueFree();
            embMesh = null;
        }

        void EmbReset()
        {
            EmbDropMesh();
            embGraph = null; embBuilt = false; embReady = false; embN = 0; embTask = null; embTex = null; embApplied = null; embPlane = null;
            embWait = 0; embPasses = 0; embSunk.Clear();
        }

        // finds the ground plane (its shader has the emb_mask hole test) and gives its material the mask; the lowered mesh shares that material
        bool EmbApply()
        {
            if (embTex == null) return false;
            if (embPlane == null || !GodotObject.IsInstanceValid(embPlane))
            {
                embPlane = null;
                foreach (Node ch in GetChildren())
                {
                    var mi = ch as MeshInstance3D; if (mi == null) continue;
                    var pm = mi.Mesh as PlaneMesh; if (pm == null || pm.Size.X < 3000f) continue;
                    var sm0 = mi.MaterialOverride as ShaderMaterial; if (sm0 == null || sm0.Shader == null) continue;
                    if (!sm0.Shader.Code.Contains("emb_mask")) continue;
                    embPlane = mi; break;
                }
                if (embPlane == null) return false;
            }
            var sm = embPlane.MaterialOverride as ShaderMaterial;
            if (sm == null) return false;
            if (!ReferenceEquals(sm, embApplied))
            {
                sm.SetShaderParameter("emb_mask", embTex);
                sm.SetShaderParameter("emb_box", embBox);
                sm.SetShaderParameter("emb_thr", EmbThr / EmbDepth);
                sm.SetShaderParameter("emb_on", 1f);
                embApplied = sm;
            }
            if (embMesh != null && GodotObject.IsInstanceValid(embMesh))
            {
                if (!ReferenceEquals(embMesh.MaterialOverride, sm)) embMesh.MaterialOverride = sm;
                embMesh.Visible = true;
            }
            return true;
        }

        // ------------------------------------------------------------------ build
        void EmbBuild()
        {
            var rc = new RouteCentre(sc.Graph);
            embSa = EmbKmFrom * 1000f + EmbDatum; embSb = EmbKmTo * 1000f + EmbDatum;
            embS0 = embSa - EmbRamp - 6f; float s1 = embSb + EmbRamp + 6f;
            if (rc.Total < s1 + 1f) { GD.Print("Embankment: the route is only " + rc.Total + " m long, skipped"); embGiveUp = true; return; }
            int n = Mathf.CeilToInt((s1 - embS0) / EmbStep) + 1;
            embN = n; embPos = new Vector3[n]; embDir = new Vector3[n]; embRgt = new Vector3[n];
            for (int k = 0; k < n; k++)
            {
                float s = embS0 + k * EmbStep;
                rc.At(s, out Vector3 p, out Vector3 d);
                embPos[k] = p; embDir[k] = d; embRgt[k] = Right(d);
            }

            // sideways extent of the tracks at every sample (the other main line is about 4.5 m away, the new tracks up to 26.5 m on the other side), then the level shoulder beyond it
            var allPts = new List<Vector3>();
            foreach (var ed in sc.Graph.Edges.Values) { if (ed == null || ed.Virtual) continue; allPts.AddRange(ed.Pts); }
            var lo0 = new float[n]; var hi0 = new float[n];
            for (int k = 0; k < n; k++)
            {
                float lmin = 0f, lmax = 0f; Vector3 p0 = embPos[k], d0 = embDir[k], r0 = embRgt[k];
                for (int j = 0; j < allPts.Count; j++)
                {
                    float vx = allPts[j].X - p0.X, vz = allPts[j].Z - p0.Z;
                    float al = vx * d0.X + vz * d0.Z; if (al < -8f || al > 8f) continue;
                    float lat = vx * r0.X + vz * r0.Z; if (lat < -EmbWin || lat > EmbWin) continue;
                    if (lat < lmin) lmin = lat;
                    if (lat > lmax) lmax = lat;
                }
                lo0[k] = lmin; hi0[k] = lmax;
            }
            embLo = new float[n]; embHi = new float[n];
            for (int k = 0; k < n; k++)
            {
                float lmin = 0f, lmax = 0f;
                for (int w = Mathf.Max(0, k - 5); w <= Mathf.Min(n - 1, k + 5); w++) { if (lo0[w] < lmin) lmin = lo0[w]; if (hi0[w] > lmax) lmax = hi0[w]; }
                embLo[k] = lmin - EmbTop; embHi[k] = lmax + EmbTop;
            }

            // box of the mask texture (1 m per texel)
            float minX = 1e9f, minZ = 1e9f, maxX = -1e9f, maxZ = -1e9f;
            for (int k = 0; k < n; k++)
            {
                minX = Mathf.Min(minX, embPos[k].X); maxX = Mathf.Max(maxX, embPos[k].X);
                minZ = Mathf.Min(minZ, embPos[k].Z); maxZ = Mathf.Max(maxZ, embPos[k].Z);
            }
            embW = Mathf.CeilToInt(maxX - minX + 2f * EmbMargin); embH = Mathf.CeilToInt(maxZ - minZ + 2f * EmbMargin);
            if (embW > 4096 || embH > 4096 || embW < 8 || embH < 8) { GD.Print("Embankment: mask " + embW + " x " + embH + " is too big, skipped"); embGiveUp = true; return; }
            embBox = new Vector4(minX - EmbMargin, minZ - EmbMargin, embW, embH);

            EmbBuildMesh();

            var posL = embPos; var rgtL = embRgt; var loL = embLo; var hiL = embHi;
            int nL = embN, wL = embW, hL = embH; float s0L = embS0, saL = embSa, sbL = embSb, bxL = embBox.X, bzL = embBox.Y;
            embTask = Task.Run(() => EmbMask(posL, rgtL, loL, hiL, nL, s0L, saL, sbL, bxL, bzL, wL, hL));
            embBuilt = true;
        }

        // the lowered ground: a strip along each side of the track, from 2 m under the shoulder out to 8 m beyond the end of the rise
        void EmbBuildMesh()
        {
            float uEnd = EmbSlope + EmbFlat + EmbBlend;
            float[] us = { -2f, 0f, EmbSlope * .5f, EmbSlope, EmbSlope + EmbFlat * .5f, EmbSlope + EmbFlat, EmbSlope + EmbFlat + EmbBlend * .25f, EmbSlope + EmbFlat + EmbBlend * .5f,
                           EmbSlope + EmbFlat + EmbBlend * .75f, uEnd, uEnd + 8f };
            int m = us.Length;
            var st = new SurfaceTool(); st.Begin(Mesh.PrimitiveType.Triangles);
            for (int side = 0; side < 2; side++)
            {
                var pts = new Vector3[embN * m]; var nor = new Vector3[embN * m];
                for (int k = 0; k < embN; k++)
                {
                    float s = embS0 + k * EmbStep, f = EmbFS(s, embSa, embSb);
                    for (int j = 0; j < m; j++)
                    {
                        float u = us[j];
                        float lat = side == 0 ? embHi[k] + u : embLo[k] - u;
                        float dep = f * EmbProfile(u);
                        float ddu = f * (EmbProfile(u + .4f) - EmbProfile(Mathf.Max(u - .4f, 0f))) / .8f;
                        Vector3 p = embPos[k] + embRgt[k] * lat; p.Y = -.04f - dep;
                        Vector3 nn = (side == 0 ? embRgt[k] : -embRgt[k]) * ddu + Vector3.Up;
                        pts[k * m + j] = p; nor[k * m + j] = nn.Normalized();
                    }
                }
                for (int k = 0; k + 1 < embN; k++)
                    for (int j = 0; j + 1 < m; j++)
                    {
                        int a = k * m + j, b = k * m + j + 1, c = (k + 1) * m + j + 1, d = (k + 1) * m + j;
                        EmbTri(st, pts[a], pts[b], pts[c], nor[a], nor[b], nor[c]);
                        EmbTri(st, pts[a], pts[c], pts[d], nor[a], nor[c], nor[d]);
                    }
            }
            embMesh = new MeshInstance3D { Mesh = st.Commit(), CastShadow = GeometryInstance3D.ShadowCastingSetting.Off, Visible = false };
            AddChild(embMesh);
        }

        // one triangle that always faces up (clockwise seen from above is the front face in Godot); UV (-1,-1) tells the ground shader not to cut a hole in it
        static void EmbTri(SurfaceTool st, Vector3 a, Vector3 b, Vector3 c, Vector3 na, Vector3 nb, Vector3 nc)
        {
            float cy = (b.Z - a.Z) * (c.X - b.X) - (b.X - a.X) * (c.Z - b.Z);
            if (cy > 0f) { Vector3 t = b; b = c; c = t; Vector3 tn = nb; nb = nc; nc = tn; }
            Vector2 mark = new Vector2(-1f, -1f);
            st.SetUV(mark); st.SetNormal(na); st.AddVertex(a);
            st.SetUV(mark); st.SetNormal(nb); st.AddVertex(b);
            st.SetUV(mark); st.SetNormal(nc); st.AddVertex(c);
        }

        // mask texture: the depth of the lowered ground / EmbDepth, as a byte (0 = normal ground). Made on a worker thread; it only reads the arrays it is given.
        static byte[] EmbMask(Vector3[] pos, Vector3[] rgt, float[] lo, float[] hi, int n, float s0, float sa, float sb, float bx, float bz, int w, int h)
        {
            var data = new byte[w * h];
            float uEnd = EmbSlope + EmbFlat + EmbBlend + 2f; const int sub = 4;
            for (int k = 0; k + 1 < n; k++)
                for (int q = 0; q < sub; q++)
                {
                    float t = q / (float)sub, s = s0 + (k + t) * EmbStep, f = EmbFS(s, sa, sb);
                    if (f <= .001f) continue;
                    Vector3 p = pos[k].Lerp(pos[k + 1], t), r = rgt[k].Lerp(rgt[k + 1], t);
                    float rl = Mathf.Sqrt(r.X * r.X + r.Z * r.Z); if (rl < 1e-4f) continue;
                    float rx = r.X / rl, rz = r.Z / rl;
                    float l0 = Mathf.Lerp(lo[k], lo[k + 1], t), h0 = Mathf.Lerp(hi[k], hi[k + 1], t);
                    for (int side = 0; side < 2; side++)
                        for (float u = 0f; u <= uEnd; u += .4f)
                        {
                            float dep = f * EmbProfile(u); if (dep < .004f) continue;
                            float lat = side == 0 ? h0 + u : l0 - u;
                            int ix = (int)(p.X + rx * lat - bx), iz = (int)(p.Z + rz * lat - bz);
                            if (ix < 0 || iz < 0 || ix >= w || iz >= h) continue;
                            int val = Mathf.Clamp(Mathf.RoundToInt(dep / EmbDepth * 255f), 1, 255);
                            int idx = iz * w + ix; if (val > data[idx]) data[idx] = (byte)val;
                        }
                }
            return data;
        }

        // ------------------------------------------------------------------ everything already standing in the area goes down with the ground
        void EmbSink()
        {
            if (!embReady) return;
            var zone = new Aabb(new Vector3(embBox.X, -60f, embBox.Y), new Vector3(embBox.Z, 120f, embBox.W));
            int moved = 0;
            var list = new List<MultiMeshInstance3D>();
            foreach (Node ch in GetChildren()) { var m0 = ch as MultiMeshInstance3D; if (m0 != null) list.Add(m0); }
            foreach (var t in tlsTiles)       // pieces that the route tiles took out of the scene (far from the train) are sunk too
                foreach (var gi in t.Nodes) { var m1 = gi as MultiMeshInstance3D; if (m1 != null && GodotObject.IsInstanceValid(m1) && m1.GetParent() == null) list.Add(m1); }
            foreach (var mmi in list)
            {
                if (mmi == null || mmi.Multimesh == null) continue;
                if (!embSunk.Add(mmi.GetInstanceId())) continue;
                var mm = mmi.Multimesh;
                if (mm.TransformFormat != MultiMesh.TransformFormatEnum.Transform3D || mm.InstanceCount < 1) continue;
                Vector3 off = mmi.Position;          // the world pieces are children of Main with no turn, so Position is the world position (also right for a piece that is out of the scene)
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
                    float d = EmbDepthAt(t.Origin + off);
                    if (d <= .003f) continue;
                    t.Origin = new Vector3(t.Origin.X, t.Origin.Y - d, t.Origin.Z);
                    mm.SetInstanceTransform(i, t); moved++;
                }
            }
            if (moved > 0)
            {
                try { RefreshVisibilityAnchors(); } catch (System.Exception ex) { GD.PrintErr("Embankment anchors: " + ex.Message); }
                GD.Print("Embankment: " + moved + " trees, bushes and stones moved down with the ground");
            }
        }
    }
}
