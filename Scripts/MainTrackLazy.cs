using Godot;
using System.Collections.Generic;

namespace TNBCY
{
    // Lazy track: the heavy parts of the track are built only near the train and freed again when the train has left.
    //
    // Lazy now (each one is a "piece" with its centre point; LzUpdate builds it when the camera is near enough to see it and frees it 400 m later):
    //   - sleepers: about 66,000 sleepers in pieces of 40 (about 24 m), from stored numbers
    //   - ballast bed, rails, rail-head tops and the far rail strips: pieces of about 150 m (RTRibbonPiece)
    //   - muddy-cement formation strips: pieces of 300 m (RTFormationChunk)
    //   - ballast fill between parallel tracks: pieces of 240 m (RTGapChunk); the gap widths are worked out at the start, the mesh when needed
    //   - overhead line: wires in pieces of 180 m (RTOheWireChunk) and masts in groups of 8 (RTOheMastGroup)
    //   - grass tufts and small stones beside the track: chunks of 300 m (RTScatterChunk), each with its own seeded random numbers, so a chunk comes
    //     back the same every time it is rebuilt.
    // A built piece is the same as before (same meshes, materials, distance windows and anchors), so the track looks the same.
    //
    // Build distance (v5.135): each kind of piece is built only inside the distance its own nodes can be seen from, not 2.7 km for everything:
    //   Reach = the farthest view distance of the piece (formation 1200 m, wires 520 m, masts 1100 m, grass 190 m); the graphics scale is applied to it
    //   (visScale, as Far() does) and Pad covers half the length of the piece, because the engine measures a distance from the centre of a node.
    //   Sleepers, ballast / rails and the ballast fill are seen out to 2600 m and keep the 2.7 km distance.
    // Nothing that could be seen before is missing: a piece is built before its nearest node comes inside its own view distance.
    //
    // The one-time passes of other files that used to change the finished track nodes are done here when a piece is built, because a piece that is
    // built later would be missed by a pass that already ran:
    //   - MainFarFix.cs (smoother far rails: six widening steps; far sleepers stretched and lowered): done in RTRibbonPiece / LzMake; the pass itself is
    //     switched off (farFixDone = true) while the lazy track is on.
    //   - MainDarkBallast.cs (loose stones get the medium-grey tint): the stone material is tinted when it is made.
    //   - MainEmbank.cs (stones and grass beside the track go down with the lowered ground at km 3.0 - 3.5): applied when a chunk is built, and the node is marked so the embankment pass does not lower it twice.
    //
    // Not lazy yet: ground plane, points and crossings, fan sleepers, joints, Secunderabad portal gantries, trees, scenery, stations, signals and furniture.
    //
    // Time: building is limited to LzTickMs milliseconds per tick (4 ticks a second), nearest piece first, so there is no long frame.
    // The first tick after loading may take up to LzFirstMs to fill the area around the start (the briefing card is on screen then).
    // The longest build of the last 4 seconds is shown as "Bld" in the read-out (MainLazyStats.cs).
    // v5.174 (test): lzFirst is now a property; every time it is set to true StartTimerAuto.Note records which methods called (LzWho), so the Start-up box shows
    //   who gives the long first-tick time and in which frame. Nothing else changes.
    // v5.177: LzUpdate lets the background-track (LzBgAuto.cs: LzBgAdopt / FgAdopt) and sleeper-reuse (SleeperPoolAuto.cs: SlpTick) features take over their pieces
    //   BEFORE the first piece is built. They used to do it one tick later, freed the rail and sleeper pieces the first long tick had just built and switched the long
    //   tick on again, so the nearest rails and sleepers were built twice.
    // v5.190: the sleeper-reuse call below uses its current names (SlpEnabled / SlpTick). SpEnabled / SpTick are the Secunderabad throat scenery
    //   (MainSecThroatScene.cs), not the sleepers.
    // v5.178: while the camera stands still or crawls (moves less than LzSlowSpeed metres per second between two ticks) a tick may build for LzSlowMs (40 ms)
    //   instead of LzTickMs (10 ms), so the pieces that are still waiting after the first big build are filled in about four times faster. At speed nothing changes.
    //
    // Switch off: set LzEnabled to false. Every piece is then built straight away, as before (and MainFarFix.cs runs as before).
    public partial class Main
    {
        const bool LzEnabled = true;
        const float LzIn = 2700f, LzHyst = 400f;               // longest build distance (the farthest sleeper tier and ballast end at 2600 m) / how far beyond it a piece is freed
        const int LzMaxFree = 200;                             // pieces freed per tick
        const ulong LzTickMs = 10, LzFirstMs = 1800;           // build time allowed per tick; the first tick may be longer
        const ulong LzSlowMs = 40;                             // v5.178: build time per tick while the camera stands still or crawls
        const float LzSlowSpeed = 1.4f;                        // v5.178: metres per second (about 5 km/h): below this the camera counts as standing or crawling

        sealed class LzPiece
        {
            public int N, IdxBase;
            public Transform3D[] T, F;                         // sleeper pieces: the stored numbers
            public Color[] C;
            public System.Action Make;                         // other pieces: builds the nodes
            public Vector3 Ctr;
            public float Reach, Pad;                           // 0 = built inside LzIn; else the view distance of the piece's nodes and the allowance for its length
            public List<Node> Nodes;                           // null = not built
            public string Kind;                                // v5.167 (start-up timer only): sleep, rail, form, gap, wire, mast or grass
        }
        readonly List<LzPiece> lzPieces = new List<LzPiece>();
        bool lzReady, lzFirstV = true;
        ulong lzPeakMs, lzPeakAt;                              // longest build time of one tick in the last 4 seconds (for the read-out)
        Vector3 lzLastCam; ulong lzLastCamMs; bool lzCamSet;   // v5.178: where the camera was at the last LzUpdate, and when

        // v5.174 (test): lzFirst = true gives the next tick the long build time. Every time it is set to true, the start-up timer is told who did it.
        bool lzFirst
        {
            get { return lzFirstV; }
            set { lzFirstV = value; if (value) StartTimerAuto.Note("long budget on by " + LzWho()); }
        }

        static string LzWho()
        {
            var sb = new System.Text.StringBuilder(); int n = 0;
            try
            {
                var tr = new System.Diagnostics.StackTrace(2, false);     // skips LzWho and the property setter
                for (int i = 0; i < tr.FrameCount && n < 4; i++)
                {
                    var m = tr.GetFrame(i)?.GetMethod(); if (m == null) continue;
                    if (m.Name.StartsWith("InvokeGodot")) continue;
                    if (sb.Length > 0) sb.Append(" < ");
                    sb.Append(m.DeclaringType != null ? m.DeclaringType.Name : "?").Append(".").Append(m.Name); n++;
                }
            }
            catch (System.Exception) { }
            return sb.ToString();
        }

        void LzAddJob(LzPiece j) { if (LzEnabled) lzPieces.Add(j); else LzBuild(j); }

        float LzInDist(LzPiece j) { return j.Reach > 0f ? Mathf.Min(LzIn, j.Reach * Mathf.Max(visScale, 1f) + j.Pad) : LzIn; }

        // ------------------------------------------------------------------ faster mast spots (v5.157)
        // The same answers as MastPlace / MastClearOfOthers / NearMainLine (MainRealTrack.cs), only quicker: a track whose bounding box is farther away
        // from the point than the limit is skipped without looking at its points (every part of that track is then farther away than the limit too).
        // v5.161: LzBoxDist is also used by RTPortalClear (MainSecPortals.cs).
        readonly Dictionary<TEdge, float[]> lzBox = new Dictionary<TEdge, float[]>();

        float[] LzBoxOf(TEdge o)
        {
            float[] b;
            if (lzBox.TryGetValue(o, out b)) return b;
            b = new float[] { 1e9f, -1e9f, 1e9f, -1e9f };           // min X, max X, min Z, max Z
            foreach (var p in o.Pts)
            {
                if (p.X < b[0]) b[0] = p.X; if (p.X > b[1]) b[1] = p.X;
                if (p.Z < b[2]) b[2] = p.Z; if (p.Z > b[3]) b[3] = p.Z;
            }
            lzBox[o] = b; return b;
        }

        // flat distance (X and Z) from point q to the bounding box of track o: no part of the track can be closer than this
        float LzBoxDist(Vector3 q, TEdge o)
        {
            var b = LzBoxOf(o);
            float dx = Mathf.Max(Mathf.Max(b[0] - q.X, q.X - b[1]), 0f), dz = Mathf.Max(Mathf.Max(b[2] - q.Z, q.Z - b[3]), 0f);
            return Mathf.Sqrt(dx * dx + dz * dz);
        }

        // true when point q (flat, X and Z) is clearly farther than lim from every point of track o
        bool LzFarFromEdge(Vector3 q, TEdge o, float lim)
        {
            var b = LzBoxOf(o);
            float dx = Mathf.Max(Mathf.Max(b[0] - q.X, q.X - b[1]), 0f), dz = Mathf.Max(Mathf.Max(b[2] - q.Z, q.Z - b[3]), 0f);
            float far = lim + .001f;
            return dx * dx + dz * dz >= far * far;
        }

        bool LzMastClear(TEdge e, float t)
        {
            Vector3 q = e.PosAt(t) - Right(e.DirAt(t)) * MastOffset;
            foreach (var o in sc.Graph.Edges.Values)
            {
                if (o == e || !(o.Turnout || e.Turnout)) continue;      // only a loop line can come near a mast
                if (LzFarFromEdge(q, o, MastClear)) continue;
                if (DistToPts(q, o.Pts) < MastClear) return false;
            }
            return true;
        }

        bool LzNearMain(Vector3 p, TEdge e, float within)
        {
            foreach (var o in sc.Graph.Edges.Values)
                if (o != e && !o.Turnout && o.Id[0] == e.Id[0] && !LzFarFromEdge(p, o, within) && DistToPts(p, o.Pts) < within) return true;   // a main line of the same direction
            return false;
        }

        float LzMastPlace(TEdge e, float s)
        {
            if (e.Virtual || e.Crossover) return -1f;                    // no masts on a crossover or on a hidden twin
            if (e.Turnout && LzNearMain(e.PosAt(s), e, 5.5f)) return -1f;
            for (int k = 0; k <= 20; k++)
            {
                float t = s + (k == 0 ? 0f : ((k + 1) / 2) * 2f * (k % 2 == 1 ? 1f : -1f));
                if (t < 1f || t > e.Length - 1f) continue;
                if (LzMastClear(e, t)) return t;
            }
            return -1f;
        }

        // The same as BuildRealTrack (MainRealTrack.cs); the ballast / rail pieces, formation, ballast fill, overhead line, sleepers and grass are lazy.
        // v5.157 (test): StartTimerAuto.Mark / Acc lines time each step; they change nothing else.
        void BuildRealTrackTiled()
        {
            StartTimerAuto.Mark("(before the track)");
            RTMaterials(); StartTimerAuto.Mark("RTMaterials");
            MakeTrackMeshes(); StartTimerAuto.Mark("MakeTrackMeshes");
            RTV24Init(); StartTimerAuto.Mark("RTV24Init");            // v24: N26-style sleeper and rail fastening
            RTV28Init(); StartTimerAuto.Mark("RTV28Init");            // v28 base track materials
            RTV29Init(); StartTimerAuto.Mark("RTV29Init");            // v29: rounded rail profile, muddy ballast, gently bowed sleepers
            RTFixJoints(); StartTimerAuto.Mark("RTFixJoints");        // v23: both pieces share one direction at every joint
            lzPieces.Clear(); lzReady = false; lzFirst = true;
            var min = new Vector3(1e9f, 0, 1e9f); var max = new Vector3(-1e9f, 0, -1e9f);
            var fanZones = RTFindFanZones();
            StartTimerAuto.Mark("fan zones");
            foreach (var e in sc.Graph.Edges.Values)
            {
                ulong t = Time.GetTicksUsec();
                RTRibbonsLazy(e); StartTimerAuto.Acc("ribbons prep", t); t = Time.GetTicksUsec();
                RTFormationLazy(e); StartTimerAuto.Acc("formation prep", t); t = Time.GetTicksUsec();
                RTGapFillLazy(e); StartTimerAuto.Acc("gap fill prep", t); t = Time.GetTicksUsec();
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
                        var job = new LzPiece { N = pn, IdxBase = c0 + pb, T = tl.GetRange(pb, pn).ToArray(), C = cl.GetRange(pb, pn).ToArray(), F = fl.GetRange(pb * 2, pn * 2).ToArray(), Kind = "sleep" };
                        job.Ctr = (job.T[0].Origin + job.T[pn - 1].Origin) * .5f;
                        LzAddJob(job);
                    }
                }
                StartTimerAuto.Acc("sleeper numbers", t); t = Time.GetTicksUsec();
                RTBuildOHELazy(e);                                   // v23: realistic 25 kV overhead line
                StartTimerAuto.Acc("overhead line prep", t);
            }
            foreach (var zone in fanZones) RTBuildFanSleepers(zone);
            foreach (var e in sc.Graph.Edges.Values) if (e.Turnout) BuildJoints(e);
            StartTimerAuto.Mark("fan sleepers and joints");
            RTTurnouts();
            StartTimerAuto.Mark("turnouts");
            var c = (min + max) * .5f;
            var gm = new ShaderMaterial { Shader = new Shader { Code = RTGroundShader } };
            gm.SetShaderParameter("grass_tex", ProcTex.Grass()); gm.SetShaderParameter("dirt_tex", ProcTex.Dirt()); gm.SetShaderParameter("macro_tex", ProcTex.Macro());
            AddChild(new MeshInstance3D { Mesh = new PlaneMesh { Size = new Vector2(max.X - min.X + 8000f, max.Z - min.Z + 8000f) }, MaterialOverride = gm, Position = new Vector3(c.X, -.03f, c.Z), CastShadow = GeometryInstance3D.ShadowCastingSetting.Off });
            StartTimerAuto.Mark("ground plane");
            RTScatterLazy();
            StartTimerAuto.Mark("grass scatter prep");
            lzReady = LzEnabled;
            if (LzEnabled) farFixDone = true;                        // the lazy pieces are made with the smoothed far rails / sleepers already (MainFarFix.cs would find nothing, or damage a piece)
            GD.Print("Lazy track: " + lzPieces.Count + " pieces kept as numbers, built near the train");
        }

        // Called from TlsUpdate (the 4-times-a-second tick).
        void LzUpdate()
        {
            if (!lzReady || cam == null || lzPieces.Count == 0) return;
            // v5.177: the background-track and sleeper-reuse features take over their pieces now, before anything is built (see the header)
            if ((LzBgEnabled && !lzBgAdopted) || (SlpEnabled && !spAdopted)) { LzBgTick(); SlpTick(); }
            Vector3 c = cam.GlobalPosition; int freed = 0;
            // v5.178: is the camera standing or crawling? (moved less than LzSlowSpeed metres per second since the last tick)
            ulong lzNowMs = Time.GetTicksMsec();
            bool lzSlow = !lzCamSet || c.DistanceTo(lzLastCam) <= LzSlowSpeed * Mathf.Max((lzNowMs - lzLastCamMs) / 1000f, .05f);
            lzLastCam = c; lzLastCamMs = lzNowMs; lzCamSet = true;
            var want = new List<KeyValuePair<float, LzPiece>>();
            foreach (var j in lzPieces)
            {
                float d = StrmDist(c, j.Ctr), inD = LzInDist(j);
                if (j.Nodes == null) { if (d < inD) want.Add(new KeyValuePair<float, LzPiece>(d, j)); }
                else if (d > inD + LzHyst && freed < LzMaxFree) { LzFree(j); freed++; }
            }
            ulong now = Time.GetTicksMsec();
            if (now - lzPeakAt > 4000UL) { lzPeakMs = 0; lzPeakAt = now; }
            if (want.Count == 0) return;
            want.Sort((a, b) => a.Key.CompareTo(b.Key));                 // nearest first: the track under the train comes before the far track
            ulong limit = lzFirst ? LzFirstMs : (lzSlow ? LzSlowMs : LzTickMs); lzFirst = false;
            ulong t0 = Time.GetTicksMsec();
            ulong tb = Time.GetTicksUsec();
            int built = 0;                                               // v5.167 (start-up timer only): pieces built in this tick
            for (int i = 0; i < want.Count; i++)
            {
                var pc = want[i].Value; ulong tp = Time.GetTicksUsec();
                LzBuild(pc); built++;
                StartTimerAuto.LazyPiece(pc.Kind, (Time.GetTicksUsec() - tp) / 1000.0);
                if (Time.GetTicksMsec() - t0 >= limit) break;             // at least one piece per tick, then stop when the time is used up
            }
            StartTimerAuto.Acc("post-build: LzUpdate builds", tb);      // v5.161: timer line (only while the start-up timer is running)
            ulong spent = Time.GetTicksMsec() - t0;
            if (spent > lzPeakMs) lzPeakMs = spent;
            StartTimerAuto.LazyTick(spent, built, want.Count - built);   // v5.167: timer line (only while the start-up timer is running)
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

        // far sleepers (MainFarFix.cs): stretched along the track until they touch the next far sleeper, and lowered so they never z-fight with the middle sleepers
        Transform3D LzFarSleeper(Transform3D t, float rangeBegin)
        {
            float k = (rangeBegin >= 1200f ? 8f : (rangeBegin >= 400f ? 4f : 2f)) * RTSleeperSpacing / .26f * .99f;
            t.Basis = new Basis(t.Basis.X, t.Basis.Y, t.Basis.Z * k);
            t.Origin -= Vector3.Up * FarSleeperDrop;
            return t;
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
                if (sleeperIndex % 2 == 0) fNear.Add(LzFarSleeper(j.T[pk], 90f));
                if (sleeperIndex % 4 == 0) fMid.Add(LzFarSleeper(j.T[pk], 480f));
                if (sleeperIndex % 8 == 0) fFar.Add(LzFarSleeper(j.T[pk], 1250f));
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
                var job = new LzPiece { Ctr = e.PosAt((ss[a] + ss[b]) * .5f), Kind = "rail" };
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
            var far1 = new SurfaceTool(); far1.Begin(Mesh.PrimitiveType.Triangles);         // the distance strips are made from this one (six widening steps, MainFarFix.cs)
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
                    RTFarStrip(far1, p0, p1, r0, r1, side * RailG, .10f);
                }
            }
            bed.GenerateTangents();
            var mb = new MeshInstance3D { Mesh = bed.Commit(), MaterialOverride = matGravel }; AddChild(mb); Far(mb, 2600f);
            var mr = new MeshInstance3D { Mesh = rail.Commit(), MaterialOverride = matRail }; AddChild(mr); Lod(mr, 0f, 140f);
            RTAddTread(tread.Commit());      // rail head top: shiny up to 45 m, matte from 45 to 140 m (MainTrackV30.cs)
            // distance rails: six strips that get wider with distance (what MainFarFix.cs makes from the old three strips)
            var farMesh = far1.Commit();
            for (int t = 0; t < FarRailHalf.Length; t++)
            {
                var wm = FarWiden(farMesh, FarRailHalf[t] / .10f); if (wm == null) break;
                var node = new MeshInstance3D { Mesh = wm, MaterialOverride = rtFarRail };
                AddChild(node); Lod(node, FarRailEdges[t], FarRailEdges[t + 1]);
            }
        }

        // ------------------------------------------------------------------ muddy cement formation (pieces of 300 m)
        // The same as RTFormation (MainTrackV23.cs); each 300 m strip is made when it is needed.
        void RTFormationLazy(TEdge e)
        {
            if (rtMudMat == null)
            {
                var t = RTMakeMudCement(256);
                rtMudMat = new ShaderMaterial { Shader = new Shader { Code = RTMudShader } };
                rtMudMat.SetShaderParameter("mud_tex", RTTexture(t.Albedo, t.Size, false));
                rtMudMat.SetShaderParameter("macro_tex", ProcTex.Macro());
            }
            float y = .05f + (int)((uint)e.Id.GetHashCode() % 4u) * .006f;     // tiny height separation, no z-fighting between neighbouring beds
            int n = Mathf.Max(1, Mathf.CeilToInt(e.Length / 5f)); float ds = e.Length / n;
            for (int c0 = 0; c0 < n; c0 += 60)
            {
                int a = c0, b = Mathf.Min(n, c0 + 60);
                var job = new LzPiece { Ctr = e.PosAt((a + b) * .5f * ds), Reach = 1200f, Pad = 200f, Kind = "form" };
                job.Make = () => RTFormationChunk(e, a, b, ds, y);
                LzAddJob(job);
            }
        }

        void RTFormationChunk(TEdge e, int c0, int c1, float ds, float y)
        {
            const float hw = 2.18f; // just beyond the 2.15 m ballast shoulder; avoids wide overlapping strips between tracks
            var st = new SurfaceTool(); st.Begin(Mesh.PrimitiveType.Triangles);
            for (int i = c0; i < c1; i++)
            {
                float sa = i * ds, sb = (i + 1) * ds;
                Vector3 p0 = e.PosAt(sa), p1 = e.PosAt(sb), r0 = Right(e.DirAt(sa)), r1 = Right(e.DirAt(sb)), up = Vector3.Up;
                Vector3 a0 = p0 - r0 * hw, b0 = p0 + r0 * hw, a1 = p1 - r1 * hw, b1 = p1 + r1 * hw; a0.Y = y; b0.Y = y; a1.Y = y; b1.Y = y;
                RTV(st, a0, up, Vector2.Zero, Colors.White); RTV(st, b0, up, Vector2.Zero, Colors.White); RTV(st, b1, up, Vector2.Zero, Colors.White);
                RTV(st, a0, up, Vector2.Zero, Colors.White); RTV(st, b1, up, Vector2.Zero, Colors.White); RTV(st, a1, up, Vector2.Zero, Colors.White);
            }
            var mi = new MeshInstance3D { Mesh = st.Commit(), MaterialOverride = rtMudMat }; AddChild(mi); Far(mi, 1200f);
        }

        // ------------------------------------------------------------------ ballast fill between parallel tracks (pieces of 240 m)
        // The same as RTGapFill (MainTrackV30.cs). The gap widths are worked out here (cheap); the mesh of a piece is made when it is needed.
        void RTGapFillLazy(TEdge e)
        {
            if (e == null || e.Virtual || e.Crossover || sc == null) return;
            try
            {
                RTGapGridEnsure();
                float uvOff = RTUvBase(e);
                int n = Mathf.Max(1, Mathf.CeilToInt(e.Length / 4f)); float ds = e.Length / n;
                var outR = new float[n + 1]; var outL = new float[n + 1];
                for (int i = 0; i <= n; i++)
                {
                    float sPos = i * ds; Vector3 cPos = e.PosAt(sPos), dPos = e.DirAt(sPos), rPos = Right(dPos);
                    if (RTGapNearPlatform(cPos)) continue;
                    float dR, dL; TEdge eR, eL;
                    RTGapNearest(e, cPos, dPos, rPos, out dR, out eR, out dL, out eL);
                    outR[i] = (eR != null && dR >= RTGapMin && dR <= RTGapMax && string.CompareOrdinal(e.Id, eR.Id) < 0) ? dR - RTGapIn : 0f;
                    outL[i] = (eL != null && dL >= RTGapMin && dL <= RTGapMax && string.CompareOrdinal(e.Id, eL.Id) < 0) ? dL - RTGapIn : 0f;
                }
                for (int c0 = 0; c0 < n; c0 += 60)
                {
                    int a = c0, b = Mathf.Min(n, c0 + 60); bool any = false;
                    for (int i = a; i < b && !any; i++)
                        if ((outR[i] > RTGapIn + .1f && outR[i + 1] > RTGapIn + .1f) || (outL[i] > RTGapIn + .1f && outL[i + 1] > RTGapIn + .1f)) any = true;
                    if (!any) continue;                                   // no gap in this piece: nothing to build, ever
                    var job = new LzPiece { Ctr = e.PosAt((a + b) * .5f * ds), Kind = "gap" };
                    job.Make = () => RTGapChunk(e, a, b, ds, uvOff, outR, outL);
                    LzAddJob(job);
                }
            }
            catch (System.Exception ex) { GD.PrintErr("Ballast fill between tracks not added: " + ex.Message); }
        }

        void RTGapChunk(TEdge e, int c0, int c1, float ds, float uvOff, float[] outR, float[] outL)
        {
            const float gy = .04f;      // below the formation strips (.05 and up), above the ground (-.03)
            Vector3 up = Vector3.Up; Color white = Colors.White;
            var st = new SurfaceTool(); st.Begin(Mesh.PrimitiveType.Triangles); bool any = false;
            for (int i = c0; i < c1; i++)
            {
                float sa = i * ds, sb = (i + 1) * ds;
                Vector3 p0 = e.PosAt(sa), p1 = e.PosAt(sb), r0 = Right(e.DirAt(sa)), r1 = Right(e.DirAt(sb));
                p0.Y = gy; p1.Y = gy;
                float ua = (sa + uvOff) * .5f, ub = (sb + uvOff) * .5f;
                for (int side = -1; side <= 1; side += 2)
                {
                    float La = side > 0 ? outR[i] : outL[i], Lb = side > 0 ? outR[i + 1] : outL[i + 1];
                    if (La <= RTGapIn + .1f || Lb <= RTGapIn + .1f) continue;
                    float lo = side * RTGapIn, la = side * La, lb = side * Lb;
                    if (side > 0)
                        RTBand(st, p0 + r0 * lo, p0 + r0 * la, p1 + r1 * lo, p1 + r1 * lb, up, lo * .5f, (la + lb) * .25f, ua, ub, white, white);
                    else
                        RTBand(st, p0 + r0 * la, p0 + r0 * lo, p1 + r1 * lb, p1 + r1 * lo, up, (la + lb) * .25f, lo * .5f, ua, ub, white, white);
                    any = true;
                }
            }
            if (!any) return;
            st.GenerateTangents();
            var mi = new MeshInstance3D { Mesh = st.Commit(), MaterialOverride = matGravel }; AddChild(mi); Far(mi, 2600f);
        }

        // ------------------------------------------------------------------ overhead line (wires in pieces of 180 m, masts in groups of 8)
        // The same as RTBuildOHE (MainTrackV23.cs). The Secunderabad portal gantries are still built at the start.
        // v5.157: the mast spots come from LzMastPlace (the same spots as MastPlace, found faster); two timer lines show portals and mast spots separately.
        void RTBuildOHELazy(TEdge e)
        {
            RTOheInit();
            if (e.Id == "d0") { ulong tp = Time.GetTicksUsec(); RTSecPortals(); StartTimerAuto.Acc("  of that: Secunderabad portals", tp); }      // v5.22: portal gantries over all Secunderabad tracks
            int n = Mathf.Max(1, Mathf.CeilToInt(e.Length / 4.5f)); float step = e.Length / n;
            for (int c0 = 0; c0 < n; c0 += 40)
            {
                int a = c0, b = Mathf.Min(n, c0 + 40);
                var job = new LzPiece { Ctr = e.PosAt((a + b) * .5f * step), Reach = 520f, Pad = 150f, Kind = "wire" };
                job.Make = () => RTOheWireChunk(e, step, a, b);
                LzAddJob(job);
            }
            // masts: cantilever to the track, standing on the driver's left
            ulong tm = Time.GetTicksUsec();
            var tr = new List<Transform3D>(); var par = new List<int>();
            for (int m = 0; (m + .5f) * MastSpacing < e.Length; m++)
            {
                float sp = LzMastPlace(e, (m + .5f) * MastSpacing); if (sp < 0f) continue;
                if (RTInPortalZone(e.PosAt(sp))) continue;           // v5.22: the station area is carried by portal gantries, no single mast between the tracks
                tr.Add(Xf(Basis.LookingAt(e.DirAt(sp), Vector3.Up), e.PosAt(sp), Vector3.One)); par.Add(m & 1);
            }
            StartTimerAuto.Acc("  of that: mast spots", tm);
            const int group = 8;
            for (int g0 = 0; g0 < tr.Count; g0 += group)
            {
                int ga = g0, gb = Mathf.Min(tr.Count, g0 + group);
                var job = new LzPiece { Ctr = (tr[ga].Origin + tr[gb - 1].Origin) * .5f, Reach = 1100f, Pad = 300f, Kind = "mast" };
                job.Make = () => RTOheMastGroup(tr, par, ga, gb);
                LzAddJob(job);
            }
        }

        void RTOheWireChunk(TEdge e, float step, int c0, int c1)
        {
            Color cu = new Color(.55f, .33f, .2f), mess = new Color(.62f, .64f, .66f), drop = new Color(.55f, .57f, .6f);
            var st = new SurfaceTool(); st.Begin(Mesh.PrimitiveType.Triangles);
            for (int i = c0; i < c1; i++)
            {
                float sa = i * step, sb = (i + 1) * step;
                Vector3 ma = e.PosAt(sa) + Vector3.Up * RTMessH(e, sa), mb = e.PosAt(sb) + Vector3.Up * RTMessH(e, sb);
                Vector3 ca = e.PosAt(sa) + Right(e.DirAt(sa)) * RTStagger(e, sa) + Vector3.Up * OheContact;
                Vector3 cb = e.PosAt(sb) + Right(e.DirAt(sb)) * RTStagger(e, sb) + Vector3.Up * OheContact;
                RTBar(st, ma, mb, .03f, mess);
                RTBar(st, ca, cb, .026f, cu);
                if ((i & 1) == 1)
                {
                    float g = sb / MastSpacing - .5f; float f = g - Mathf.Floor(g); float dm = Mathf.Min(f, 1f - f) * MastSpacing;
                    int lastM = (int)RTLastMast(e);
                    if (dm > 3f && lastM >= 0 && sb > .5f * MastSpacing && sb < (lastM + .5f) * MastSpacing)
                        RTBar(st, mb, cb, .012f, drop);   // dropper joins the messenger to the contact wire
                }
            }
            var mi = new MeshInstance3D { Mesh = st.Commit(), MaterialOverride = rtMatCu }; AddChild(mi); Far(mi, 520f);
        }

        void RTOheMastGroup(List<Transform3D> tr, List<int> par, int ga, int gb)
        {
            var ta = new List<Transform3D>(); var tb = new List<Transform3D>();
            for (int i = ga; i < gb; i++) { if (par[i] == 0) ta.Add(tr[i]); else tb.Add(tr[i]); }
            if (ta.Count > 0) { var mm = MM(rtMastA, rtMatMast, ta.Count, 1100f); for (int i = 0; i < ta.Count; i++) mm.SetInstanceTransform(i, ta[i]); }
            if (tb.Count > 0) { var mm = MM(rtMastB, rtMatMast, tb.Count, 1100f); for (int i = 0; i < tb.Count; i++) mm.SetInstanceTransform(i, tb[i]); }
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
            rockMat.AlbedoColor = RTDarkStoneTint;      // MainDarkBallast.cs gives the loose stones this tint in a one-time pass; the pieces are made after that pass, so tint the material now
            foreach (var e in sc.Graph.Edges.Values)
            {
                int chunks = Mathf.Max(1, Mathf.CeilToInt(e.Length / 300f));
                for (int ck = 0; ck < chunks; ck++)
                {
                    var edge = e; int chunk = ck;
                    var job = new LzPiece { Ctr = e.PosAt(Mathf.Min(e.Length, (ck + .5f) * 300f)), Reach = 190f, Pad = 200f, Kind = "grass" };
                    job.Make = () => RTScatterChunk(edge, chunk, tuft, grassMat, rockMesh, rockMat);
                    LzAddJob(job);
                }
            }
        }

        void RTScatterChunk(TEdge e, int ck, Mesh tuft, Material grassMat, Mesh rockMesh, Material rockMat)
        {
            ulong seed = 2024UL; foreach (char cc in e.Id) seed = seed * 31UL + cc; seed += (ulong)ck * 7919UL;
            var rng = new RandomNumberGenerator { Seed = seed };
            bool emb = embReady;      // embankment (MainEmbank.cs): once its ground is lowered, new plants and stones are placed at the lowered height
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
                            if (emb) pos.Y -= EmbDepthAt(pos);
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
                            pos.Y = sz * .2f; if (emb) pos.Y -= EmbDepthAt(pos);
                            ro.T.Add(new Transform3D(bs, pos));
                            float g = rng.RandfRange(.66f, .90f); ro.C.Add(new Color(g, g * .995f, g * .985f));   // v48: light grey granite like the ballast photo
                        }
                    }
                }
            }
            int before = GetChildCount();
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
            if (emb)      // already at the lowered height: the embankment pass must not lower these again
                for (int i = before; i < GetChildCount(); i++) { var ch = GetChild(i); if (ch is MultiMeshInstance3D) embSunk.Add(ch.GetInstanceId()); }
        }
    }
}
