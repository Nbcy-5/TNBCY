using Godot;
using System.Collections.Generic;

namespace TNBCY
{
    // The old brick walls, road and lamps of MainSecOldWalls.cs, spread over many frames: SecOldBuild used to run in one frame (about 0.23 to 0.32 s on the phone).
    // Same pieces and same random numbers. BushAuto calls SoTickSliced (SecOldTick and SecOldBuild are no longer called; change the placing here).
    // The meshes, the road pieces and SoFree are still in MainSecOldWalls.cs. soDone is set only at the END, so the fences wait for the wall and road positions.
    public partial class Main
    {
        object soBusyFor;          // the route graph the walls are being built for (null = not building)

        internal void SoTickSliced()
        {
            if (sc == null || sc.Graph == null) return;
            if (soDone && soGraph != null && !ReferenceEquals(soGraph, sc.Graph)) { SoClear(); soDone = false; soWait = 0; }
            if (soDone || ReferenceEquals(soBusyFor, sc.Graph)) return;
            if (!secDone || sbmEdgeId != "d0" || !bwlBuilt || !bwlPlanted) return;
            if (++soWait < 4) return;
            soBusyFor = sc.Graph;
            SoBuildSteps(sc.Graph);
        }

        // remembers the children added since 'before', so that SoClear can remove them
        void SoKeep(int before) { for (int i = before; i < GetChildCount(); i++) { var ch = GetChild(i); if (!soNodes.Contains(ch)) soNodes.Add(ch); } }

        async void SoBuildSteps(object graph)
        {
            try
            {
                if (!await BushFrame(graph)) return;
                SoClear();
                TStation stn = null;
                foreach (var s in sc.Graph.Stations)
                    if (s != null && s.Edge != null && !s.Edge.Virtual && RTIsSec(s) && s.Edge.Id == "d0") { stn = s; break; }
                if (stn == null) { soDone = true; soGraph = graph; return; }
                float lo, b0, b1; SbmPlan(stn, out lo, out b0, out b1);
                TEdge e = stn.Edge; float cs = (b0 + b1) * .5f, sm0 = stn.Side == "L" ? -1f : 1f, xb = SecEdge + SecW;
                Vector3 pc = e.PosAt(cs); pc.Y = 0f;
                var near = BwlNearEdges(pc, 2200f);
                if (!await BushFrame(graph)) return;
                var runs = new List<List<BwlPt>> { BwlWalk(e, b1 + 240f, 560f, true), BwlWalk(e, lo - 220f, 560f, false) };
                if (!await BushFrame(graph)) return;

                if (soWallMesh == null)
                {
                    var full0 = SoMakeWall(false);
                    if (!await BushFrame(graph)) return;
                    var broken0 = SoMakeWall(true);
                    if (!await BushFrame(graph)) return;
                    soBrokenMesh = broken0; soTuftMesh = RTTuftMesh();
                    soWallMat = new StandardMaterial3D { AlbedoColor = Colors.White, VertexColorUseAsAlbedo = true, Roughness = 1f, Metallic = 0f, CullMode = BaseMaterial3D.CullModeEnum.Disabled };
                    soRoadMat = new StandardMaterial3D { AlbedoColor = Colors.White, VertexColorUseAsAlbedo = true, Roughness = .93f, Metallic = 0f, CullMode = BaseMaterial3D.CullModeEnum.Disabled };
                    soGrassMat = new StandardMaterial3D { VertexColorUseAsAlbedo = true, Roughness = 1f, CullMode = BaseMaterial3D.CullModeEnum.Disabled };
                    soWallMesh = full0;          // set last: a complete set of meshes and materials
                }
                var rng = new RandomNumberGenerator { Seed = 5147 };
                var xings = BushCrossings();
                var full = new List<Transform3D>(); var fullC = new List<Color>(); var brk = new List<Transform3D>(); var brkC = new List<Color>(); var lamps = new List<Transform3D>();
                var tufts = new Dictionary<long, List<ScInst>>();
                int walls = 0, roadSegs = 0;
                if (!await BushFrame(graph)) return;
                ulong t0 = Time.GetTicksUsec();

                foreach (var run in runs)
                {
                    int n = run.Count; if (n == 0) continue;
                    var bss = new Basis[n]; var aw = new Vector3[n]; var rOk = new bool[n];
                    for (int i = 0; i < n; i++)
                    {
                        var q = run[i];
                        Basis bs = Basis.LookingAt(sm0 > 0f ? q.D : -q.D, Vector3.Up); bss[i] = bs; aw[i] = bs.X;
                        Vector3 w0 = q.P + bs.X * xb; w0.Y = 0f;
                        if (rng.Randf() >= .06f && SoFree(w0 + bs.X * .25f, 6.2f, 8f, 25f, near, xings, bs.X, bs.Z))
                        {
                            bool broken = rng.Randf() < .16f;
                            float k = rng.RandfRange(.82f, 1.08f);
                            Color tint = new Color(k, k * rng.RandfRange(.96f, 1.02f), k * rng.RandfRange(.92f, 1.0f), 1f);
                            if (broken) { brk.Add(new Transform3D(bs, w0)); brkC.Add(tint); } else { full.Add(new Transform3D(bs, w0)); fullC.Add(tint); }
                            SoWallTufts(tufts, bs, w0, broken, rng);
                            soWallPts.Add(w0);
                            walls++;
                        }
                        Vector3 rc = q.P + bs.X * (xb + 6.2f); rc.Y = 0f;
                        rOk[i] = SoFree(rc, 7f, 9f, 30f, near, xings, bs.X, bs.Z);
                        if (rOk[i]) soRoadPts.Add(rc);
                        if (rOk[i] && i % 3 == 0) lamps.Add(new Transform3D(bs, new Vector3(q.P.X + bs.X.X * (xb + 2.6f), 0f, q.P.Z + bs.X.Z * (xb + 2.6f))));
                        if (Time.GetTicksUsec() - t0 > 6000UL) { if (!await BushFrame(graph)) return; t0 = Time.GetTicksUsec(); }
                    }
                    SurfaceTool rst = null; int rseg = 0;
                    for (int i = 0; i + 1 < n; i++)
                    {
                        if (!rOk[i] || !rOk[i + 1]) continue;
                        if ((run[i].P - run[i + 1].P).Length() > 12.5f) continue;
                        if (rst == null) { rst = new SurfaceTool(); rst.Begin(Mesh.PrimitiveType.Triangles); rseg = 0; }
                        SoRoadSeg(rst, run[i].P, aw[i], run[i + 1].P, aw[i + 1], xb, rng); roadSegs++;
                        if (++rseg >= 40) { SoFlushRoad(rst); rst = null; }
                        if (Time.GetTicksUsec() - t0 > 6000UL) { if (!await BushFrame(graph)) return; t0 = Time.GetTicksUsec(); }
                    }
                    if (rst != null) SoFlushRoad(rst);
                }

                if (!await BushFrame(graph)) return;
                int before = GetChildCount();
                SoSpawn(soWallMesh, full, fullC);
                SoSpawn(soBrokenMesh, brk, brkC);
                SoKeep(before);
                if (!await BushFrame(graph)) return;
                t0 = Time.GetTicksUsec();
                foreach (var kv in tufts)
                {
                    var l = kv.Value; if (l.Count == 0) continue;
                    before = GetChildCount();
                    var mm = MM(soTuftMesh, soGrassMat, l.Count, 160f, true);
                    for (int i = 0; i < l.Count; i++) { mm.SetInstanceTransform(i, l[i].T); mm.SetInstanceColor(i, l[i].C); }
                    SoKeep(before);
                    if (Time.GetTicksUsec() - t0 > 6000UL) { if (!await BushFrame(graph)) return; t0 = Time.GetTicksUsec(); }
                }
                if (!await BushFrame(graph)) return;
                before = GetChildCount();
                ScnSpawnLamps(lamps, scnLampsSo);
                SoKeep(before);
                if (!await BushFrame(graph)) return;
                try { RefreshVisibilityAnchors(); } catch (System.Exception ex) { GD.PrintErr("Old walls anchors: " + ex.Message); }
                soDone = true; soGraph = graph; soBusyFor = null;
                GD.Print("Secunderabad: " + walls + " old brick wall pieces, " + roadSegs + " road pieces, " + lamps.Count + " street lamps");
            }
            catch (System.Exception ex) { soDone = true; soGraph = graph; soBusyFor = null; GD.PrintErr("Old brick walls and road: " + ex.Message); }
        }
    }
}
