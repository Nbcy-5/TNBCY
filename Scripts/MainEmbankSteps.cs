using Godot;
using System.Collections.Generic;
using System.Threading.Tasks;

namespace TNBCY
{
    // The embankment of MainEmbank.cs, spread over many frames: the whole build used to run in one frame (about 0.8 to 0.9 s on the phone).
    // Same shape, same meshes, same mask. BushEmbStep calls EmbTickSliced (EmbTick, EmbBuild, EmbBuildPart and EmbSink in MainEmbank.cs
    // are no longer called; change the embankment build here). EmbBuildMesh, EmbMask, EmbApply and the shape values are still in MainEmbank.cs.
    // A part that holds one frame for EmbSlowMs or more is noted in the long-run report file ("embankment part: ...").
    public partial class Main
    {
        const ulong EmbSliceUs = 6000UL;           // about this much work per frame
        const ulong EmbSlowMs = 50UL;
        object embBuildingFor, embSinkingFor;      // the route graph a sliced job is running for (null = no job)
        int embNotes;

        void EmbTime(string what, ulong t0)
        {
            ulong ms = (Time.GetTicksUsec() - t0) / 1000UL;
            if (ms < EmbSlowMs || embNotes >= 40) return;
            embNotes++;
            lrReport.Append("embankment part: " + what + " " + ms + " ms\n\n");
            GD.Print("Embankment part: " + what + " " + ms + " ms");
        }

        internal void EmbTickSliced()
        {
            ulong tNt = Time.GetTicksUsec();
            try { NtTick(); }
            catch (System.Exception ex) { GD.PrintErr("New tracks scenery: " + ex.Message); }
            StartTimerAuto.Acc("emb: NtTick", tNt);
            if (embGiveUp || sc == null || sc.Graph == null) return;
            if (embGraph != null && !ReferenceEquals(embGraph, sc.Graph)) EmbReset();
            if (embGraph == null)
            {
                embGraph = sc.Graph;
                embBuildingFor = sc.Graph;
                EmbBuildSteps(sc.Graph);
                return;
            }
            if (ReferenceEquals(embBuildingFor, sc.Graph)) return;      // still building: wait, so no half-built stretch is used
            if (!embReady)
            {
                foreach (var e in embParts) if (e.task == null || !e.task.IsCompleted) return;
                foreach (var e in embParts)
                    if (e.task.IsFaulted) { GD.PrintErr("Embankment mask failed"); embGiveUp = true; EmbDropMesh(); return; }
                foreach (var e in embParts)
                {
                    if (e.tex != null) continue;
                    ulong tTex = Time.GetTicksUsec();         // one mask picture per tick
                    e.tex = ImageTexture.CreateFromImage(Image.CreateFromData(e.w, e.h, false, Image.Format.R8, e.task.Result));
                    EmbTime("mask picture", tTex);
                    return;
                }
                ulong tApply = Time.GetTicksUsec();
                bool applied = EmbApply();
                EmbTime("put on the ground", tApply);
                if (applied)
                {
                    embReady = true; embLast = Time.GetTicksMsec(); embPasses = 1;
                    embSinkingFor = sc.Graph; EmbSinkSteps(sc.Graph);
                    foreach (var e in embParts) GD.Print("Embankment km " + ((e.sa - EmbDatum) / 1000f).ToString("0.00") + " to " + ((e.sb - EmbDatum) / 1000f).ToString("0.00") + " ready");
                }
                else if (++embWait > 240) { GD.PrintErr("Embankment: ground not found"); embGiveUp = true; EmbDropMesh(); }
                return;
            }
            EmbApply();                       // the weather build replaces the ground material once: follow it
            ulong now = Time.GetTicksMsec();
            if (embPasses < 30 && now - embLast > 4000UL && !ReferenceEquals(embSinkingFor, sc.Graph))
            {
                embLast = now; embPasses++;
                embSinkingFor = sc.Graph; EmbSinkSteps(sc.Graph);
            }
        }

        async void EmbBuildSteps(object graph)
        {
            try
            {
                if (!await BushFrame(graph)) return;
                ulong t0 = Time.GetTicksUsec();
                var rc = new RouteCentre(sc.Graph);
                EmbTime("route centre", t0);
                if (!await BushFrame(graph)) return;
                t0 = Time.GetTicksUsec();
                var allPts = new List<Vector3>();
                foreach (var ed in sc.Graph.Edges.Values) { if (ed == null || ed.Virtual) continue; allPts.AddRange(ed.Pts); }
                allPts.Sort((a, b) => a.Z.CompareTo(b.Z));
                EmbTime("track points", t0);
                if (!await BushFrame(graph)) return;
                t0 = Time.GetTicksUsec();
                var plan = EmbPlan(rc);
                EmbTime("plan", t0);
                if (!await BushFrame(graph)) return;
                foreach (var (sa, sb) in plan)
                {
                    if (embParts.Count >= EmbMaxParts) break;
                    var e = await EmbBuildPartSteps(graph, rc, allPts, sa, sb);
                    if (!ReferenceEquals(embGraph, graph) || sc == null || !ReferenceEquals(sc.Graph, graph)) return;
                    if (e != null) embParts.Add(e);
                }
                if (embParts.Count == 0) embGiveUp = true;
                embBuildingFor = null;
            }
            catch (System.Exception ex) { GD.PrintErr("Embankment build: " + ex.Message); embGiveUp = true; EmbDropMesh(); embBuildingFor = null; }
        }

        // null = the stretch was skipped, or the drive was left while building
        async Task<EmbPart> EmbBuildPartSteps(object graph, RouteCentre rc, List<Vector3> allPts, float sa, float sb)
        {
            var e = new EmbPart { sa = sa, sb = sb, s0 = sa - EmbRamp - 6f };
            float s1 = sb + EmbRamp + 6f;
            if (rc.Total < s1 + 1f) { GD.Print("Embankment: the route is only " + rc.Total + " m long, stretch skipped"); return null; }
            int n = Mathf.CeilToInt((s1 - e.s0) / EmbStep) + 1;
            e.n = n; e.pos = new Vector3[n]; e.dir = new Vector3[n]; e.rgt = new Vector3[n];
            ulong t = Time.GetTicksUsec();
            for (int k = 0; k < n; k++)
            {
                rc.At(e.s0 + k * EmbStep, out Vector3 p, out Vector3 d);
                e.pos[k] = p; e.dir[k] = d; e.rgt[k] = Right(d);
                if (Time.GetTicksUsec() - t > EmbSliceUs) { if (!await BushFrame(graph)) return null; t = Time.GetTicksUsec(); }
            }

            // sideways extent of the tracks at every sample, then the level shoulder beyond it
            var lo0 = new float[n]; var hi0 = new float[n];
            for (int k = 0; k < n; k++)
            {
                float lmin = 0f, lmax = 0f; Vector3 p0 = e.pos[k], d0 = e.dir[k], r0 = e.rgt[k];
                for (int j = EmbFirstAtZ(allPts, p0.Z - 61f); j < allPts.Count; j++)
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
                if (Time.GetTicksUsec() - t > EmbSliceUs) { if (!await BushFrame(graph)) return null; t = Time.GetTicksUsec(); }
            }
            e.lo = new float[n]; e.hi = new float[n];
            for (int k = 0; k < n; k++)
            {
                float lmin = 0f, lmax = 0f;
                for (int w = Mathf.Max(0, k - 5); w <= Mathf.Min(n - 1, k + 5); w++) { if (lo0[w] < lmin) lmin = lo0[w]; if (hi0[w] > lmax) lmax = hi0[w]; }
                e.lo[k] = lmin - EmbTop; e.hi[k] = lmax + EmbTop;
            }

            // box of the mask texture in metres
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

            // one 500 m mesh piece per frame
            for (int k0 = 0; k0 + 1 < n; k0 += 250)
            {
                if (!await BushFrame(graph) || !ReferenceEquals(embGraph, graph))
                {
                    foreach (var m in e.meshes) if (GodotObject.IsInstanceValid(m)) m.QueueFree();
                    return null;
                }
                ulong tMesh = Time.GetTicksUsec();
                EmbBuildMesh(e, k0, Mathf.Min(n - 1, k0 + 250));
                EmbTime("one mesh piece", tMesh);
            }

            e.task = Task.Run(() => EmbMask(e));
            return e;
        }

        // everything already standing in the area goes down with the ground, a few pieces per frame
        async void EmbSinkSteps(object graph)
        {
            try
            {
                var zones = new List<Aabb>();
                foreach (var e in embParts) zones.Add(new Aabb(new Vector3(e.box.X, -60f, e.box.Y), new Vector3(e.box.Z, 120f, e.box.W)));
                int moved = 0;
                var list = new List<MultiMeshInstance3D>();
                // looked through over several frames; a child skipped because others were removed meanwhile is caught by the next pass
                ulong tList = Time.GetTicksUsec();
                for (int i = 0; i < GetChildCount(); i++)
                {
                    var m0 = GetChild(i) as MultiMeshInstance3D; if (m0 != null) list.Add(m0);
                    if ((i & 63) == 63 && Time.GetTicksUsec() - tList > EmbSliceUs) { if (!await BushFrame(graph)) return; tList = Time.GetTicksUsec(); }
                }
                tList = Time.GetTicksUsec();
                foreach (var tile in tlsTiles)
                    foreach (var gi in tile.Nodes) { var m1 = gi as MultiMeshInstance3D; if (m1 != null && GodotObject.IsInstanceValid(m1) && m1.GetParent() == null) list.Add(m1); }
                EmbTime("list of hidden things to lower", tList);
                ulong t = Time.GetTicksUsec();
                foreach (var mmi in list)
                {
                    if (Time.GetTicksUsec() - t > EmbSliceUs) { if (!await BushFrame(graph)) return; t = Time.GetTicksUsec(); }
                    if (mmi == null || !GodotObject.IsInstanceValid(mmi) || mmi.Multimesh == null) continue;
                    if (!embSunk.Add(mmi.GetInstanceId())) continue;
                    var mm = mmi.Multimesh;
                    if (mm.TransformFormat != MultiMesh.TransformFormatEnum.Transform3D || mm.InstanceCount < 1) continue;
                    Vector3 off = mmi.Position;
                    var ab = mmi.GetAabb();
                    if (ab.Size.LengthSquared() > .0001f)
                    {
                        var g = new Aabb(ab.Position + off, ab.Size);
                        if (!zones.Exists(z => g.Intersects(z))) continue;
                    }
                    // one batch is lowered in one go: other code must never see it half lowered
                    ulong tOne = Time.GetTicksUsec();
                    int cnt = mm.InstanceCount;
                    for (int i = 0; i < cnt; i++)
                    {
                        Transform3D tr = mm.GetInstanceTransform(i);
                        float d = EmbDepthAt(tr.Origin + off);
                        if (d <= .003f) continue;
                        tr.Origin = new Vector3(tr.Origin.X, tr.Origin.Y - d, tr.Origin.Z);
                        mm.SetInstanceTransform(i, tr); moved++;
                    }
                    EmbTime("lowering one batch of " + cnt, tOne);
                }
                if (moved > 0)
                {
                    ulong tAnchor = Time.GetTicksUsec();
                    try { RefreshVisibilityAnchors(); } catch (System.Exception ex) { GD.PrintErr("Embankment anchors: " + ex.Message); }
                    EmbTime("anchors", tAnchor);
                    GD.Print("Embankment: " + moved + " trees, bushes and stones moved down with the ground");
                }
                embSinkingFor = null;
            }
            catch (System.Exception ex) { GD.PrintErr("Embankment sink: " + ex.Message); embSinkingFor = null; }
        }
    }
}
