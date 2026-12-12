using Godot;
using System.Collections.Generic;

namespace TNBCY
{
    // Lazy track: the heavy parts of the track are built only near the train and freed again when the train has left.
    //
    // Lazy now (each one is a "piece" with its centre point; LzUpdate builds it inside 2.7 km of the camera and frees it beyond 3.1 km):
    //   - sleepers: about 66,000 sleepers in pieces of 40 (about 24 m), from stored numbers (v5.1xx first step)
    //   - ballast bed, rails, rail-head tops and the far rail strips: pieces of about 150 m (RTRibbonPiece). The mesh is generated when the piece is built.
    //   - grass tufts and small stones beside the track: chunks of 300 m (RTScatterChunk), each with its own seeded random numbers, so a chunk comes
    //     back the same every time it is rebuilt.
    // A built piece is the same as before (same meshes, materials, distance windows and anchors), so the track looks the same.
    //
    // Not lazy yet: ground plane, formation, gap fill, overhead line, points, fan sleepers, joints, trees, scenery, stations, signals and furniture.
    //
    // Time: building is limited to LzTickMs milliseconds per tick (4 ticks a second), nearest piece first, so there is no long frame.
    // The first tick after loading may take up to LzFirstMs to fill the area around the start (the briefing card is on screen then).
    //
    // Switch off: set LzEnabled to false. Every piece is then built straight away, as before.
    public partial class Main
    {
        const bool LzEnabled = true;
        const float LzIn = 2700f, LzOut = 3100f;               // build / free distance (the farthest sleeper tier and ballast end at 2600 m)
        const int LzMaxFree = 200;                             // pieces freed per tick
        const ulong LzTickMs = 10, LzFirstMs = 1800;           // build time allowed per tick; the first tick may be longer

        sealed class LzPiece
        {
            public int N, IdxBase;
            public Transform3D[] T, F;                         // sleeper pieces: the stored numbers
            public Color[] C;
            public System.Action Make;                         // other pieces: builds the nodes
            public Vector3 Ctr;
            public List<Node> Nodes;                           // null = not built
        }
        readonly List<LzPiece> lzPieces = new List<LzPiece>();
        bool lzReady, lzFirst = true;

        void LzAddJob(LzPiece j) { if (LzEnabled) lzPieces.Add(j); else LzBuild(j); }

        // The same as BuildRealTrack (MainRealTrack.cs); the ballast / rail pieces, the sleeper pieces and the grass are lazy.
        void BuildRealTrackTiled()
        {
            RTMaterials();
            MakeTrackMeshes();
            RTV24Init();                                            // v24: N26-style sleeper and rail fastening
            RTV28Init();                                            // v28 base track materials
            RTV29Init();                                            // v29: rounded rail profile, muddy ballast, gently bowed sleepers
            RTFixJoints();                                          // v23: both pieces share one direction at every joint
            lzPieces.Clear(); lzReady = false; lzFirst = true;
            var min = new Vector3(1e9f, 0, 1e9f); var max = new Vector3(-1e9f, 0, -1e9f);
            var fanZones = RTFindFanZones();
            foreach (var e in sc.Graph.Edges.Values)
            {
                RTRibbonsLazy(e); RTFormation(e); RTGapFill(e);
                int cnt = Mathf.Max(1, Mathf.RoundToInt(e.Length / RTSleeperSpacing)); float slStep = e.Length / cnt;
                for (int c0 = 0; c0 < cnt; c0 += 220)
                {
                    int cn = Mathf.Min(220, cnt - c0);
                    var tl = new List<Transform3D>(); var cl = new List<Color>(); var fl = new List<Transform3D>();
                    for (int k = 0; k < cn; k++)
                    {
                        float st = (c0 + k + .5f) * slStep; if (st > e.Length) break;
                        if (RTInFanZone(e, st, fanZones)) continue;
                        var p = e.PosAt(st); var q = Basis.LookingAt(e.DirAt(st), Vector3.Up);
                        min = min.Min(p); max = max.Max(p); if ((c0 + k) % 60 == 0) trackPts.Add(p);
                        float shade = .86f + .24f * RTHash(c0 + k, 11, 3);
                        Vector3 sp = p + Vector3.Up * .345f;
                        tl.Add(Xf(q, sp, new Vector3(2.75f, .21f, .26f))); cl.Add(new Color(shade, shade * .99f, shade * .96f));
                        fl.Add(Xf(q, sp + q.Y * .1f - q.X * RailG, Vector3.One)); fl.Add(Xf(q, sp + q.Y * .1f + q.X * RailG, Vector3.One));
                    }
                    if (tl.Count == 0) continue;
                    for (int pb = 0; pb < tl.Count; pb += RTSleeperPiece)
                    {
                        int pn = Mathf.Min(RTSleeperPiece, tl.Count - pb);
                        var job = new LzPiece { N = pn, IdxBase = c0 + pb, T = tl.GetRange(pb, pn).ToArray(), C = cl.GetRange(pb, pn).ToArray(), F = fl.GetRange(pb * 2, pn * 2).ToArray() };
                        job.Ctr = (job.T[0].Origin + job.T[pn - 1].Origin) * .5f;
                        LzAddJob(job);
                    }
                }
                RTBuildOHE(e);                                       // v23: realistic 25 kV overhead line
            }
            foreach (var zone in fanZones) RTBuildFanSleepers(zone);
            foreach (var e in sc.Graph.Edges.Values) if (e.Turnout) BuildJoints(e);
            RTTurnouts();
            var c = (min + max) * .5f;
            var gm = new ShaderMaterial { Shader = new Shader { Code = RTGroundShader } };
            gm.SetShaderParameter("grass_tex", ProcTex.Grass()); gm.SetShaderParameter("dirt_tex", ProcTex.Dirt()); gm.SetShaderParameter("macro_tex", ProcTex.Macro());
            AddChild(new MeshInstance3D { Mesh = new PlaneMesh { Size = new Vector2(max.X - min.X + 8000f, max.Z - min.Z + 8000f) }, MaterialOverride = gm, Position = new Vector3(c.X, -.03f, c.Z), CastShadow = GeometryInstance3D.ShadowCastingSetting.Off });
            RTScatterLazy();
            lzReady = LzEnabled;
            GD.Print("Lazy track: " + lzPieces.Count + " pieces kept as numbers, built near the train");
        }

        // Called from TlsUpdate (the 4-times-a-second tick).
        void LzUpdate()
        {
            if (!lzReady || cam == null || lzPieces.Count == 0) return;
            Vector3 c = cam.GlobalPosition; int freed = 0;
            var want = new List<KeyValuePair<float, LzPiece>>();
            foreach (var j in lzPieces)
            {
                float d = StrmDist(c, j.Ctr);
                if (j.Nodes == null) { if (d < LzIn) want.Add(new KeyValuePair<float, LzPiece>(d, j)); }
                else if (d > LzOut && freed < LzMaxFree) { LzFree(j); freed++; }
            }
            if (want.Count == 0) return;
            want.Sort((a, b) => a.Key.CompareTo(b.Key));                 // nearest first: the track under the train comes before the far track
            ulong limit = lzFirst ? LzFirstMs : LzTickMs; lzFirst = false;
            ulong t0 = Time.GetTicksMsec();
            for (int i = 0; i < want.Count; i++)
            {
                LzBuild(want[i].Value);
                if (Time.GetTicksMsec() - t0 >= limit) break;             // at least one piece per tick, then stop when the time is used up
            }
        }

        // Builds the nodes of one piece (the same nodes the old code made) and remembers them so they can be freed later.
        void LzBuild(LzPiece j)
        {
            int first = GetChildCount();
            try { LzMake(j); } catch (System.Exception ex) { GD.PrintErr("Lazy piece: " + ex.Message); }
            int mid = GetChildCount();
            for (int i = first; i < mid; i++)
            {
                var g = GetChild(i) as GeometryInstance3D;
                if (g != null) { try { LzFixAnchor(g); } catch (System.Exception ex) { GD.PrintErr("Lazy anchor: " + ex.Message); } }
            }
            int last = GetChildCount();
            j.Nodes = new List<Node>(last - first);
            for (int i = first; i < last; i++) j.Nodes.Add(GetChild(i));
        }

        void LzMake(LzPiece j)
        {
            if (j.Make != null) { j.Make(); return; }
            var pSlp = RTMultiMeshLodColor(rtSleeperN26, matConcrete, j.N, 0f, RTSleeperNearRange);
            var pMid = RTMultiMeshLodColor(rtSleeperMid, matConcrete, j.N, RTSleeperNearRange, 150f);
            var pFit = RTMultiMeshLod(fitMesh, matFit, j.N * 2, 0f, 55f);
            for (int pk = 0; pk < j.N; pk++)
            {
                pSlp.SetInstanceTransform(pk, j.T[pk]); pSlp.SetInstanceColor(pk, j.C[pk]);
                pMid.SetInstanceTransform(pk, j.T[pk]); pMid.SetInstanceColor(pk, j.C[pk]);
                pFit.SetInstanceTransform(pk * 2, j.F[pk * 2]); pFit.SetInstanceTransform(pk * 2 + 1, j.F[pk * 2 + 1]);
            }
            var fNear = new List<Transform3D>(); var fMid = new List<Transform3D>(); var fFar = new List<Transform3D>();
            for (int pk = 0; pk < j.N; pk++)
            {
                int sleeperIndex = j.IdxBase + pk;
                if (sleeperIndex % 2 == 0) fNear.Add(j.T[pk]);
                if (sleeperIndex % 4 == 0) fMid.Add(j.T[pk]);
                if (sleeperIndex % 8 == 0) fFar.Add(j.T[pk]);
            }
            var mNear = RTMultiMeshLod(rtSleeperFar1, matConcrete, fNear.Count, 90f, 480f);
            for (int i = 0; i < fNear.Count; i++) mNear.SetInstanceTransform(i, fNear[i]);
            var mMid = RTMultiMeshLod(rtSleeperFar1, matConcrete, fMid.Count, 480f, 1250f);
            for (int i = 0; i < fMid.Count; i++) mMid.SetInstanceTransform(i, fMid[i]);
            var mFar = RTMultiMeshLod(rtSleeperFar2, matConcrete, fFar.Count, 1250f, 2600f);
            for (int i = 0; i < fFar.Count; i++) mFar.SetInstanceTransform(i, fFar[i]);
        }

        // The visibility anchor of a MultiMesh is made before its transforms are set (it sits at the origin), so put it at the real centre now.
        // This is what RefreshVisibilityAnchors does for the pieces built at the start.
        void LzFixAnchor(GeometryInstance3D g)
        {
            var bb = g.GetAabb(); if (bb.Size.LengthSquared() < 0.0001f) return;
            Vector3 pos = ToLocal(g.ToGlobal(bb.GetCenter()));
            Node3D a;
            if (visibilityAnchors.TryGetValue(g, out a) && GodotObject.IsInstanceValid(a)) a.Position = pos;
            else AnchorVisibility(g);
        }

        void LzFree(LzPiece j)
        {
            if (j.Nodes == null) return;
            foreach (var n in j.Nodes)
            {
                try
                {
                    if (!GodotObject.IsInstanceValid(n)) continue;
                    var g = n as GeometryInstance3D;
                    if (g != null)
                    {
                        visibilityAnchors.Remove(g);
                        int ix = farNodes.LastIndexOf(g);                 // nodes made with Far() are in the quality list: take them out before they are freed
                        if (ix >= 0) { farNodes.RemoveAt(ix); farBase.RemoveAt(ix); }
                    }
                    n.QueueFree();
                }
                catch (System.Exception ex) { GD.PrintErr("Lazy free: " + ex.Message); }
            }
            j.Nodes = null;
        }

        // ------------------------------------------------------------------ ballast bed and rails (pieces of about 150 m)
        // The same pieces as RTRibbons (MainRealTrack.cs) makes, but each piece is only generated when it is needed.
        void RTRibbonsLazy(TEdge e)
        {
            var ss = new List<float> { 0f }; float s = 0f;
            while (s < e.Length - .01f)
            {
                float k = Curv(e, s); s = Mathf.Min(e.Length, s + Mathf.Clamp(.126f / Mathf.Sqrt(k + 1e-6f), 3f, 25f)); ss.Add(s);
            }
            float uvOff = RTUvBase(e);
            int i0 = 0;
            while (i0 < ss.Count - 1)
            {
                int i1 = i0 + 1; while (i1 < ss.Count - 1 && ss[i1] - ss[i0] < 150f) i1++;      // 150 m pieces, as before
                int a = i0, b = i1;
                var job = new LzPiece { Ctr = e.PosAt((ss[a] + ss[b]) * .5f) };
                job.Make = () => RTRibbonPiece(e, ss, a, b, uvOff);
                LzAddJob(job);
                i0 = i1;
            }
        }

        void RTRibbonPiece(TEdge e, List<float> ss, int i0, int i1, float uvOff)
        {
            var bed = new SurfaceTool(); bed.Begin(Mesh.PrimitiveType.Triangles);
            var rail = new SurfaceTool(); rail.Begin(Mesh.PrimitiveType.Triangles);
            var tread = new SurfaceTool(); tread.Begin(Mesh.PrimitiveType.Triangles);       // top of the rail head (own mesh, lighter and a little shiny)
            var far1 = new SurfaceTool(); far1.Begin(Mesh.PrimitiveType.Triangles);
            var far2 = new SurfaceTool(); far2.Begin(Mesh.PrimitiveType.Triangles);
            var far3 = new SurfaceTool(); far3.Begin(Mesh.PrimitiveType.Triangles);
            for (int i = i0; i < i1; i++)
            {
                float sa = ss[i], sb = ss[i + 1];
                Vector3 p0 = e.PosAt(sa), p1 = e.PosAt(sb), r0 = Right(e.DirAt(sa)), r1 = Right(e.DirAt(sb)), up = Vector3.Up;
                const float tw = 1.72f, bw = 2.15f, h = RTBallastCrown, dp = -.18f;
                Vector3 nl = (-r0 * h + up * (bw - tw)).Normalized(), nr = (r0 * h + up * (bw - tw)).Normalized();
                float ua = (sa + uvOff) * .5f, ub = (sb + uvOff) * .5f;       // v24: texture phase continues across piece joints
                Color cToe = new Color(.50f, .44f, .37f), cShl = new Color(.80f, .75f, .68f), cOut = new Color(.95f, .93f, .90f), cGrs = new Color(.46f, .43f, .40f), cMid = new Color(.68f, .65f, .60f);
                RTBand(bed, p0 - r0 * (bw + .25f) + up * dp, p0 - r0 * bw, p1 - r1 * (bw + .25f) + up * dp, p1 - r1 * bw, nl, -(bw + .25f) * .5f, -bw * .5f, ua, ub, cToe, cToe);
                RTBand(bed, p0 - r0 * bw, p0 - r0 * tw + up * h, p1 - r1 * bw, p1 - r1 * tw + up * h, nl, -bw * .5f, -tw * .5f, ua, ub, cToe, cShl);
                float[] la = { -tw, -1.30f, -RailG, -.45f, .45f, RailG, 1.30f, tw };
                float[] lh = { h, h, h, h - RTBallastDip, h - RTBallastDip, h, h, h };      // the ballast between the rails is a little lower, so the middle of the sleepers shows
                Color[] lc = { cShl, cOut, cGrs, cMid, cMid, cGrs, cOut, cShl };            // grease and dark stone right under the rails
                for (int bi = 0; bi < la.Length - 1; bi++)
                    RTBand(bed, p0 + r0 * la[bi] + up * lh[bi], p0 + r0 * la[bi + 1] + up * lh[bi + 1], p1 + r1 * la[bi] + up * lh[bi], p1 + r1 * la[bi + 1] + up * lh[bi + 1], up, la[bi] * .5f, la[bi + 1] * .5f, ua, ub, lc[bi], lc[bi + 1]);
                RTBand(bed, p0 + r0 * tw + up * h, p0 + r0 * bw, p1 + r1 * tw + up * h, p1 + r1 * bw, nr, tw * .5f, bw * .5f, ua, ub, cShl, cToe);
                RTBand(bed, p0 + r0 * bw, p0 + r0 * (bw + .25f) + up * dp, p1 + r1 * bw, p1 + r1 * (bw + .25f) + up * dp, nr, bw * .5f, (bw + .25f) * .5f, ua, ub, cToe, cToe);
                for (int side = -1; side <= 1; side += 2)
                {
                    if (e.Turnout && ((e.SkipStart > 0f && sb <= TongueLen && side == e.InnerStart) || (e.SkipEnd > 0f && sa >= e.Length - TongueLen && side == e.InnerEnd))) continue;   // v5.29: the inner rail can be either side (crossovers lead right)
                    RTRailExtrude(rail, tread, p0, p1, r0, r1, side * RailG, -side);
                    float fx = side * RailG;      // v26: flat dark-iron strips for the distance; wider the further away, so a rail never shrinks below a pixel
                    RTFarStrip(far1, p0, p1, r0, r1, fx, .10f); RTFarStrip(far2, p0, p1, r0, r1, fx, .30f); RTFarStrip(far3, p0, p1, r0, r1, fx, .60f);
                }
            }
            bed.GenerateTangents();
            var mb = new MeshInstance3D { Mesh = bed.Commit(), MaterialOverride = matGravel }; AddChild(mb); Far(mb, 2600f);
            var mr = new MeshInstance3D { Mesh = rail.Commit(), MaterialOverride = matRail }; AddChild(mr); Lod(mr, 0f, 140f);
            RTAddTread(tread.Commit());      // rail head top: shiny up to 45 m, matte from 45 to 140 m (MainTrackV30.cs)
            var m1 = new MeshInstance3D { Mesh = far1.Commit(), MaterialOverride = rtFarRail }; AddChild(m1); Lod(m1, 140f, 520f);
            var m2 = new MeshInstance3D { Mesh = far2.Commit(), MaterialOverride = rtFarRail }; AddChild(m2); Lod(m2, 520f, 1150f);
            var m3 = new MeshInstance3D { Mesh = far3.Commit(), MaterialOverride = rtFarRail }; AddChild(m3); Lod(m3, 1150f, 2600f);
        }

        // ------------------------------------------------------------------ grass tufts and small stones beside the track (chunks of 300 m)
        // The same as RTScatter (MainRealTrack.cs), but each 300 m chunk is made when it is needed, with its own seeded random numbers.
        void RTScatterLazy()
        {
            rtCenters.Clear();
            foreach (var e in sc.Graph.Edges.Values) for (float s = 0f; s <= e.Length; s += 1f) RTAddCenter(e.PosAt(s));
            foreach (var stn in sc.Graph.Stations)
            {
                float sm = stn.Side == "L" ? -1f : 1f;
                float s0 = Mathf.Max(0f, stn.Offset - 625f), s1 = Mathf.Min(stn.Edge.Length, stn.Offset + 12f);
                for (float s = s0; s <= s1; s += 2f)
                {
                    Vector3 p = stn.Edge.PosAt(s), r = Right(stn.Edge.DirAt(s)) * sm;
                    RTAddCenter(p + r * 1.8f); RTAddCenter(p + r * 3.5f); RTAddCenter(p + r * 5.2f);
                }
            }
            RTGapGridEnsure();      // used to keep grass tufts out of the ballast between parallel tracks
            var tuft = RTTuftMesh();
            var grassMat = new StandardMaterial3D { VertexColorUseAsAlbedo = true, Roughness = 1f, CullMode = BaseMaterial3D.CullModeEnum.Disabled };
            var rockMesh = new SphereMesh { Radius = .5f, Height = 1f, RadialSegments = 6, Rings = 3 };
            var rockMat = Mat(Colors.White); rockMat.VertexColorUseAsAlbedo = true;
            foreach (var e in sc.Graph.Edges.Values)
            {
                int chunks = Mathf.Max(1, Mathf.CeilToInt(e.Length / 300f));
                for (int ck = 0; ck < chunks; ck++)
                {
                    var edge = e; int chunk = ck;
                    var job = new LzPiece { Ctr = e.PosAt(Mathf.Min(e.Length, (ck + .5f) * 300f)) };
                    job.Make = () => RTScatterChunk(edge, chunk, tuft, grassMat, rockMesh, rockMat);
                    LzAddJob(job);
                }
            }
        }

        void RTScatterChunk(TEdge e, int ck, Mesh tuft, Material grassMat, Mesh rockMesh, Material rockMat)
        {
            ulong seed = 2024UL; foreach (char cc in e.Id) seed = seed * 31UL + cc; seed += (ulong)ck * 7919UL;
            var rng = new RandomNumberGenerator { Seed = seed };
            var gr = new RTChunk(); var ro = new RTChunk();
            float sStart = ck * 300f, sEnd = Mathf.Min(e.Length, (ck + 1) * 300f);
            for (float s = sStart; s < sEnd; s += 1.3f)
            {
                Vector3 c = e.PosAt(s), r = Right(e.DirAt(s));
                float gdR, gdL; TEdge geR, geL;
                RTGapNearest(e, c, e.DirAt(s), r, out gdR, out geR, out gdL, out geL);
                for (int side = -1; side <= 1; side += 2)
                {
                    if (rng.Randf() < .72f)
                    {
                        float lat = 2.75f + Mathf.Pow(rng.Randf(), 1.7f) * 5.5f;
                        Vector3 pos = c + r * (side * lat); pos.Y = -.01f;
                        if (RTFree(pos, 2.65f) && !(side > 0 ? RTInGap(gdR, geR, lat) : RTInGap(gdL, geL, lat)))
                        {
                            float sz = rng.RandfRange(.7f, 1.6f);
                            var bs = new Basis(Vector3.Up, rng.RandfRange(0f, Mathf.Tau)) * Basis.FromScale(new Vector3(sz, sz * rng.RandfRange(.8f, 1.5f), sz));
                            gr.T.Add(new Transform3D(bs, pos));
                            float tt = rng.Randf(); gr.C.Add(new Color(.6f + .45f * tt, .85f + .25f * tt, .55f + .1f * tt));
                        }
                    }
                    if (rng.Randf() < .35f)
                    {
                        float lat = 2.3f + rng.Randf() * 1.7f;
                        Vector3 pos = c + r * (side * lat);
                        if (RTFree(pos, 2.2f))
                        {
                            float sz = rng.RandfRange(.03f, .09f);                    // v48: small chips
                            var bs = new Basis(Vector3.Up, rng.RandfRange(0f, Mathf.Tau)) * Basis.FromScale(new Vector3(sz * rng.RandfRange(.9f, 1.7f), sz * rng.RandfRange(.45f, .9f), sz * rng.RandfRange(.9f, 1.7f)));
                            pos.Y = sz * .2f; ro.T.Add(new Transform3D(bs, pos));
                            float g = rng.RandfRange(.66f, .90f); ro.C.Add(new Color(g, g * .995f, g * .985f));   // v48: light grey granite like the ballast photo
                        }
                    }
                }
            }
            if (gr.T.Count > 0)
            {
                var mm = MM(tuft, grassMat, gr.T.Count, 190f, true);
                for (int i = 0; i < gr.T.Count; i++) { mm.SetInstanceTransform(i, gr.T[i]); mm.SetInstanceColor(i, gr.C[i]); }
            }
            if (ro.T.Count > 0)
            {
                var mm = MM(rockMesh, rockMat, ro.T.Count, 120f, true);
                for (int i = 0; i < ro.T.Count; i++) { mm.SetInstanceTransform(i, ro.T[i]); mm.SetInstanceColor(i, ro.C[i]); }
            }
        }
    }
}
