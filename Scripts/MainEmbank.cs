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
    // v5.149: the first stretch now starts where the Secunderabad yard and its old walls and road end (EmbYardExit: the platform end + 1000 m) and runs to km 5.0,
    //    so the line from the yard to km 3 (and on) stands on the embankment too. If the yard end is not found, it starts at km 2.6 as before.
    // v5.168: faster start. The sideways extent of the tracks (the lo0 / hi0 loop in EmbBuildPart) used to test EVERY track point for EVERY 2 m sample (several seconds in one frame).
    //    The track points are now sorted by Z once and only the points within 60 m in Z of the sample are tested (the same points as before, so the same result).
    //    StartTimerAuto lines "emb: ..." show the seconds of the extent loop, the meshes, NtTick and the sinking (they change nothing else).
    // Started from BushTick (the tiny autoload BushAuto calls it twice a second). Every step is inside try / catch: if anything fails, the ground stays as it was.
    public partial class Main
    {
        const float EmbKmFrom = 2.6f, EmbKmTo = 5.0f, EmbDatum = 765f, EmbYardGap = 1000f;
        const float EmbRamp = 70f, EmbStep = 2f;
        const float EmbDepth = 1.1f, EmbTop = 5.2f, EmbSlope = 2.6f, EmbFlat = 38f, EmbBlend = 40f, EmbThr = .04f;
        const float EmbWin = 36f, EmbMargin = 120f;      // sideways reach of the tracks that are measured; extra ground around the stretch for the mask texture

        // v5.145: the embankment is a list of stretches: from the Secunderabad yard end to km 5.0, and from the end of the Charlapalli yard (node D6200) up to the Ghatkesar platforms.
        // NOTE FOR FUTURE TRACKS: inside a stretch, every new loop or extra track within EmbWin (36 m) of the Down main is picked up automatically.
        // A track further out needs a bigger EmbWin; a new part of the route needs one more line in EmbPlan.
        sealed class EmbPart
        {
            public float sa, sb, s0, cellX = 1f, cellZ = 1f; public int n, w, h;
            public Vector3[] pos, dir, rgt; public float[] lo, hi;
            public Vector4 box; public ImageTexture tex; public Task<byte[]> task;
            public readonly List<MeshInstance3D> meshes = new List<MeshInstance3D>();
        }
        const int EmbMaxParts = 2;            // the ground shader has this many masks
        readonly List<EmbPart> embParts = new List<EmbPart>();
        object embGraph; bool embReady, embGiveUp;
        int embWait, embPasses; ulong embLast;
        MeshInstance3D embPlane; ShaderMaterial embApplied;
        readonly HashSet<ulong> embSunk = new HashSet<ulong>();

        // the distance along the Down main where the Secunderabad yard, its cream and brick walls and its road are behind us (-1 if the station is not found)
        float EmbYardExit(RouteCentre rc)
        {
            try
            {
                TStation stn = null;
                foreach (var st in sc.Graph.Stations)
                    if (st != null && st.Edge != null && !st.Edge.Virtual && RTIsSec(st) && st.Edge.Id == "d0") { stn = st; break; }
                if (stn == null) return -1f;
                float lo, b0, b1; SbmPlan(stn, out lo, out b0, out b1);
                Vector3 pe = stn.Edge.PosAt(Mathf.Min(b1, stn.Edge.Length)); pe.Y = 0f;
                float best = 1e30f, bs = 0f;
                for (float s = 0f; s < rc.Total; s += 5f)
                {
                    rc.At(s, out Vector3 p, out Vector3 d);
                    float dx = p.X - pe.X, dz = p.Z - pe.Z, d2 = dx * dx + dz * dz;
                    if (d2 < best) { best = d2; bs = s; }
                }
                if (best > 20f * 20f) return -1f;
                return bs + EmbYardGap;
            }
            catch (System.Exception ex) { GD.PrintErr("Embankment yard exit: " + ex.Message); return -1f; }
        }

        List<(float sa, float sb)> EmbPlan(RouteCentre rc)
        {
            float from = EmbKmFrom * 1000f + EmbDatum;
            float yard = EmbYardExit(rc);
            if (yard > 0f && yard < from - 300f) from = yard;
            var list = new List<(float, float)> { (from, EmbKmTo * 1000f + EmbDatum) };
            float chz = rc.NodeS("D6200");            // the loops have joined the two main lines again here
            float gt = rc.Total - 460f;               // stops short of the Ghatkesar platforms (620 m long, at the end of the line)
            if (chz > 0f && gt > chz + 500f) list.Add((chz + 20f, gt));
            return list;
        }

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
            if (!embReady) return 0f;
            foreach (var e in embParts)
            {
                if (p.X < e.box.X || p.Z < e.box.Y || p.X > e.box.X + e.box.Z || p.Z > e.box.Y + e.box.W) continue;
                // the samples run along the line with z falling, so the nearest ones are found by a binary search on z and a short scan around it
                int lo = 0, hi = e.n - 1;
                while (lo < hi) { int mid = (lo + hi) / 2; if (e.pos[mid].Z > p.Z) lo = mid + 1; else hi = mid; }
                int best = -1; float bd = 1e30f;
                int k0 = Mathf.Max(0, lo - 80), k1 = Mathf.Min(e.n - 1, lo + 80);
                for (int k = k0; k <= k1; k++)
                {
                    float dx = e.pos[k].X - p.X, dz = e.pos[k].Z - p.Z, d2 = dx * dx + dz * dz;
                    if (d2 < bd) { bd = d2; best = k; }
                }
                if (best < 0 || bd > 130f * 130f) continue;
                float vx = p.X - e.pos[best].X, vz = p.Z - e.pos[best].Z;
                float along = vx * e.dir[best].X + vz * e.dir[best].Z, lat = vx * e.rgt[best].X + vz * e.rgt[best].Z;
                float s = e.s0 + best * EmbStep + along;
                float u = lat > e.hi[best] ? lat - e.hi[best] : (lat < e.lo[best] ? e.lo[best] - lat : 0f);
                float d = EmbFS(s, e.sa, e.sb) * EmbProfile(u);
                if (d > 0f) return d;
            }
            return 0f;
        }

        // ------------------------------------------------------------------ tick (called from BushTick, twice a second)
        internal void EmbTick()
        {
            ulong tNt = Time.GetTicksUsec();
            try { NtTick(); }      // DRAFT: the new tracks' wall, buffer stops and stabled coaches (MainNewTracks.cs)
            catch (System.Exception ex) { GD.PrintErr("New tracks scenery: " + ex.Message); }
            StartTimerAuto.Acc("emb: NtTick", tNt);      // v5.168: timer line (only while the start-up timer is running)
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
                foreach (var e in embParts) if (e.task == null || !e.task.IsCompleted) return;
                foreach (var e in embParts)
                {
                    if (e.task.IsFaulted) { GD.PrintErr("Embankment mask failed"); embGiveUp = true; EmbDropMesh(); return; }
                    if (e.tex == null) e.tex = ImageTexture.CreateFromImage(Image.CreateFromData(e.w, e.h, false, Image.Format.R8, e.task.Result));
                }
                if (EmbApply())
                {
                    embReady = true; embLast = Time.GetTicksMsec(); embPasses = 0;
                    ulong tSk = Time.GetTicksUsec();
                    EmbSink(); embPasses = 1;
                    StartTimerAuto.Acc("emb: sink", tSk);      // v5.168: timer line (only while the start-up timer is running)
                    foreach (var e in embParts) GD.Print("Embankment km " + ((e.sa - EmbDatum) / 1000f).ToString("0.00") + " to " + ((e.sb - EmbDatum) / 1000f).ToString("0.00") + " ready");
                }
                else if (++embWait > 240) { GD.PrintErr("Embankment: ground not found"); embGiveUp = true; EmbDropMesh(); }
                return;
            }
            EmbApply();                       // the weather build replaces the ground material once: follow it
            ulong now = Time.GetTicksMsec();
            if (embPasses < 30 && now - embLast > 4000UL)
            {
                embLast = now; embPasses++;
                ulong tSk = Time.GetTicksUsec();
                EmbSink();
                StartTimerAuto.Acc("emb: sink", tSk);      // v5.168: timer line (only while the start-up timer is running)
            }
        }

        void EmbDropMesh()
        {
            foreach (var e in embParts)
            {
                foreach (var m in e.meshes) if (GodotObject.IsInstanceValid(m)) m.QueueFree();
                e.meshes.Clear();
            }
        }

        void EmbReset()
        {
            EmbDropMesh(); embParts.Clear();
            embGraph = null; embReady = false; embApplied = null; embPlane = null;
            embWait = 0; embPasses = 0; embSunk.Clear();
        }

        // finds the ground plane (its shader has the emb_mask hole test) and gives its material the mask; the lowered mesh shares that material
        bool EmbApply()
        {
            if (embParts.Count == 0 || embParts[0].tex == null) return false;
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
                for (int i = 0; i < embParts.Count; i++)
                {
                    string nr = i == 0 ? "" : "2";
                    sm.SetShaderParameter("emb_mask" + nr, embParts[i].tex);
                    sm.SetShaderParameter("emb_box" + nr, embParts[i].box);
                    sm.SetShaderParameter("emb_on" + nr, 1f);
                }
                sm.SetShaderParameter("emb_thr", EmbThr / EmbDepth);
                embApplied = sm;
            }
            foreach (var e in embParts)
                foreach (var m in e.meshes)
                {
                    if (!GodotObject.IsInstanceValid(m)) continue;
                    if (!ReferenceEquals(m.MaterialOverride, sm)) m.MaterialOverride = sm;
                    m.Visible = true;
                }
            return true;
        }

        // ------------------------------------------------------------------ build
        void EmbBuild()
        {
            var rc = new RouteCentre(sc.Graph);
            var allPts = new List<Vector3>();
            foreach (var ed in sc.Graph.Edges.Values) { if (ed == null || ed.Virtual) continue; allPts.AddRange(ed.Pts); }
            allPts.Sort((a, b) => a.Z.CompareTo(b.Z));      // v5.168: sorted by Z once, so EmbBuildPart only looks at the points near a sample
            foreach (var (sa, sb) in EmbPlan(rc))
            {
                if (embParts.Count >= EmbMaxParts) break;
                var e = EmbBuildPart(rc, allPts, sa, sb);
                if (e != null) embParts.Add(e);
            }
            if (embParts.Count == 0) embGiveUp = true;
        }

        // v5.168: index of the first point of the Z-sorted list whose Z is at least z
        static int EmbFirstAtZ(List<Vector3> pts, float z)
        {
            int lo = 0, hi = pts.Count;
            while (lo < hi) { int mid = (lo + hi) / 2; if (pts[mid].Z < z) lo = mid + 1; else hi = mid; }
            return lo;
        }

        EmbPart EmbBuildPart(RouteCentre rc, List<Vector3> allPts, float sa, float sb)
        {
            var e = new EmbPart { sa = sa, sb = sb, s0 = sa - EmbRamp - 6f };
            float s1 = sb + EmbRamp + 6f;
            if (rc.Total < s1 + 1f) { GD.Print("Embankment: the route is only " + rc.Total + " m long, stretch skipped"); return null; }
            int n = Mathf.CeilToInt((s1 - e.s0) / EmbStep) + 1;
            e.n = n; e.pos = new Vector3[n]; e.dir = new Vector3[n]; e.rgt = new Vector3[n];
            for (int k = 0; k < n; k++)
            {
                rc.At(e.s0 + k * EmbStep, out Vector3 p, out Vector3 d);
                e.pos[k] = p; e.dir[k] = d; e.rgt[k] = Right(d);
            }

            // sideways extent of the tracks at every sample (the other main line is about 4.5 m away, the new tracks up to 26.5 m on the other side), then the level shoulder beyond it
            ulong tEx = Time.GetTicksUsec();
            var lo0 = new float[n]; var hi0 = new float[n];
            for (int k = 0; k < n; k++)
            {
                float lmin = 0f, lmax = 0f; Vector3 p0 = e.pos[k], d0 = e.dir[k], r0 = e.rgt[k];
                for (int j = EmbFirstAtZ(allPts, p0.Z - 61f); j < allPts.Count; j++)      // v5.168: only the points within 60 m in Z (allPts is sorted by Z)
                {
                    if (allPts[j].Z > p0.Z + 61f) break;
                    if (Mathf.Abs(allPts[j].Z - p0.Z) > 60f) continue;
                    float vx = allPts[j].X - p0.X, vz = allPts[j].Z - p0.Z;
                    float al = vx * d0.X + vz * d0.Z; if (al < -8f || al > 8f) continue;
                    float lat = vx * r0.X + vz * r0.Z; if (lat < -EmbWin || lat > EmbWin) continue;
                    if (lat < lmin) lmin = lat;
                    if (lat > lmax) lmax = lat;
                }
                lo0[k] = lmin; hi0[k] = lmax;
            }
            e.lo = new float[n]; e.hi = new float[n];
            for (int k = 0; k < n; k++)
            {
                float lmin = 0f, lmax = 0f;
                for (int w = Mathf.Max(0, k - 5); w <= Mathf.Min(n - 1, k + 5); w++) { if (lo0[w] < lmin) lmin = lo0[w]; if (hi0[w] > lmax) lmax = hi0[w]; }
                e.lo[k] = lmin - EmbTop; e.hi[k] = lmax + EmbTop;
            }
            StartTimerAuto.Acc("emb: extents", tEx);      // v5.168: timer line (only while the start-up timer is running)

            // box of the mask texture in metres; 1 m per texel, coarser only if a long stretch would not fit in 4096 texels
            float minX = 1e9f, minZ = 1e9f, maxX = -1e9f, maxZ = -1e9f;
            for (int k = 0; k < n; k++)
            {
                minX = Mathf.Min(minX, e.pos[k].X); maxX = Mathf.Max(maxX, e.pos[k].X);
                minZ = Mathf.Min(minZ, e.pos[k].Z); maxZ = Mathf.Max(maxZ, e.pos[k].Z);
            }
            float bw = maxX - minX + 2f * EmbMargin, bh = maxZ - minZ + 2f * EmbMargin;
            e.cellX = Mathf.Max(1f, Mathf.Ceil(bw / 4096f)); e.cellZ = Mathf.Max(1f, Mathf.Ceil(bh / 4096f));
            e.w = Mathf.CeilToInt(bw / e.cellX); e.h = Mathf.CeilToInt(bh / e.cellZ);
            if (e.w < 8 || e.h < 8) return null;
            e.box = new Vector4(minX - EmbMargin, minZ - EmbMargin, e.w * e.cellX, e.h * e.cellZ);

            ulong tMs = Time.GetTicksUsec();
            for (int k0 = 0; k0 + 1 < n; k0 += 250) EmbBuildMesh(e, k0, Mathf.Min(n - 1, k0 + 250));    // 500 m pieces, so those out of view are not drawn
            StartTimerAuto.Acc("emb: meshes", tMs);      // v5.168: timer line (only while the start-up timer is running)

            e.task = Task.Run(() => EmbMask(e));
            return e;
        }

        // the lowered ground: a strip along each side of the track, from 2 m under the shoulder out to 8 m beyond the end of the rise
        void EmbBuildMesh(EmbPart e, int first, int last)
        {
            float uEnd = EmbSlope + EmbFlat + EmbBlend;
            float[] us = { -2f, 0f, EmbSlope * .5f, EmbSlope, EmbSlope + EmbFlat * .5f, EmbSlope + EmbFlat, EmbSlope + EmbFlat + EmbBlend * .25f, EmbSlope + EmbFlat + EmbBlend * .5f,
                           EmbSlope + EmbFlat + EmbBlend * .75f, uEnd, uEnd + 8f };
            int m = us.Length, cnt = last - first + 1;
            var st = new SurfaceTool(); st.Begin(Mesh.PrimitiveType.Triangles);
            for (int side = 0; side < 2; side++)
            {
                var pts = new Vector3[cnt * m]; var nor = new Vector3[cnt * m];
                for (int k = 0; k < cnt; k++)
                {
                    int i = first + k; float s = e.s0 + i * EmbStep, f = EmbFS(s, e.sa, e.sb);
                    for (int j = 0; j < m; j++)
                    {
                        float u = us[j];
                        float lat = side == 0 ? e.hi[i] + u : e.lo[i] - u;
                        float dep = f * EmbProfile(u);
                        float ddu = f * (EmbProfile(u + .4f) - EmbProfile(Mathf.Max(u - .4f, 0f))) / .8f;
                        Vector3 p = e.pos[i] + e.rgt[i] * lat; p.Y = -.04f - dep;
                        Vector3 nn = (side == 0 ? e.rgt[i] : -e.rgt[i]) * ddu + Vector3.Up;
                        pts[k * m + j] = p; nor[k * m + j] = nn.Normalized();
                    }
                }
                for (int k = 0; k + 1 < cnt; k++)
                    for (int j = 0; j + 1 < m; j++)
                    {
                        int a = k * m + j, b = k * m + j + 1, c = (k + 1) * m + j + 1, d = (k + 1) * m + j;
                        EmbTri(st, pts[a], pts[b], pts[c], nor[a], nor[b], nor[c]);
                        EmbTri(st, pts[a], pts[c], pts[d], nor[a], nor[c], nor[d]);
                    }
            }
            var mesh = new MeshInstance3D { Mesh = st.Commit(), CastShadow = GeometryInstance3D.ShadowCastingSetting.Off, Visible = false };
            AddChild(mesh); e.meshes.Add(mesh);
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
        static byte[] EmbMask(EmbPart e)
        {
            var pos = e.pos; var rgt = e.rgt; var lo = e.lo; var hi = e.hi;
            int n = e.n, w = e.w, h = e.h; float s0 = e.s0, sa = e.sa, sb = e.sb, bx = e.box.X, bz = e.box.Y;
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
                            int ix = (int)((p.X + rx * lat - bx) / e.cellX), iz = (int)((p.Z + rz * lat - bz) / e.cellZ);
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
            var zones = new List<Aabb>();
            foreach (var e in embParts) zones.Add(new Aabb(new Vector3(e.box.X, -60f, e.box.Y), new Vector3(e.box.Z, 120f, e.box.W)));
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
                    if (!zones.Exists(z => g.Intersects(z))) continue;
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
