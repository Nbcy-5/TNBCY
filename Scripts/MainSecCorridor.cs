using Godot;
using System.Collections.Generic;

namespace TNBCY
{
    // v5.164 / APK 208: the service road and its street lamps go on from the km 2.5 post (where the streets of the building areas end, MainScnRules.cs) to the road tunnel (MainTunnelCrossing.cs),
    // on both sides of the line. It is the same road as everywhere else (BsRoadSeg: flat strips, kerbs, dashed centre line, worn wheel tracks) and the same street lamps (ScnSpawnLamps, they glow at night and
    // join the night lights). The road lies 10.2 m + 3.2 m outside the outermost track, so it keeps clear of the hedge belts on the slope, and on the lowered ground of the embankment it follows the ground.
    // It stops 24 m short of the tunnel (the pit and its ramps are cut there) and every spot goes through the same tests as the streets: not between tracks, clear of level crossings, platforms,
    // the footbridge and the buildings. SCENERY RULE: beside the tracks only (SCENERY_RULES.txt). Started by BushAuto (CorTick) after the streets are built. Every step is inside try / catch.
    // The road is built in small steps: after about 6 ms of work it waits for the next frame, so it causes no long freeze while driving.
    public partial class Main
    {
        bool corDone; object corGraph; int corWait;

        internal void CorTick()
        {
            if (sc == null || sc.Graph == null) return;
            if (!scnStreetsDone || scnStreetGraph == null || !ReferenceEquals(scnStreetGraph, sc.Graph)) { corDone = false; corWait = 0; return; }
            if (corDone && ReferenceEquals(corGraph, sc.Graph)) return;
            if (!sfDone || !(embReady || embGiveUp)) return;
            if (++corWait < 6) return;
            corDone = true; corGraph = sc.Graph;
            CorBuild();
        }

        async void CorBuild()
        {
            try
            {
                if (scnRoadMat == null) return;
                var graph = sc.Graph;
                TStation stn = null;
                foreach (var st in graph.Stations)
                    if (st != null && st.Edge != null && !st.Edge.Virtual && RTIsSec(st) && st.Edge.Id == "d0") { stn = st; break; }
                if (stn == null) return;
                float lo, b0, b1; SbmPlan(stn, out lo, out b0, out b1);
                TEdge e = stn.Edge;
                var rc = new RouteCentre(graph);
                float tunS = SfTunnelS(rc); if (tunS <= 0f) return;          // without the road tunnel nothing is added
                float sB1 = SfRouteS(rc, e.PosAt(Mathf.Min(b1, e.Length)));
                float startS = TsbEndS - 10f, endS = tunS - 24f;
                if (endS - startS < 60f) return;
                rc.At(tunS, out Vector3 tp, out Vector3 td); tp.Y = 0f; td.Y = 0f;
                if (td.LengthSquared() < 1e-6f) return;
                td = td.Normalized();
                float walk = endS - sB1 - 20f; if (walk < 100f) return;
                var path = BwlWalk(e, Mathf.Min(b1 + 20f, e.Length), walk, true);
                int n = path.Count; if (n < 4) return;

                // the distance along the line of every point of the walk
                var sK = new float[n]; sK[0] = sB1 + 20f;
                for (int k = 1; k < n; k++) sK[k] = sK[k - 1] + (path[k].P - path[k - 1].P).Length();

                var xings = BushCrossings();
                int before = GetChildCount();
                ulong t0 = Time.GetTicksUsec();

                // the new road parts are noted as scenery straight away, before other code can add its own parts
                void Collect()
                {
                    for (int i = before; i < GetChildCount(); i++) { var ch = GetChild(i); if (!scnNodes.Contains(ch)) scnNodes.Add(ch); }
                    before = GetChildCount();
                }
                // waits for the next frame when this one has had enough work; false = the drive was left, so stop
                async System.Threading.Tasks.Task<bool> Pause()
                {
                    if (Time.GetTicksUsec() - t0 < 6000) return true;
                    Collect();
                    await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
                    if (!GodotObject.IsInstanceValid(this) || !IsInsideTree() || sc == null || !ReferenceEquals(graph, sc.Graph)) return false;
                    before = GetChildCount(); t0 = Time.GetTicksUsec();
                    return true;
                }

                var rawMax = new float[n]; var rawMin = new float[n]; var maxA = new float[n]; var minA = new float[n];
                for (int k = 0; k < n; k++)
                {
                    Vector3 d = path[k].D; ScnExtent(path[k].P, d, Right(d), out rawMin[k], out rawMax[k]);
                    if (!await Pause()) return;
                }
                for (int k = 0; k < n; k++)
                {
                    float mx = 0f, mn = 0f;
                    for (int j = Mathf.Max(0, k - 4); j <= Mathf.Min(n - 1, k + 4); j++) { if (rawMax[j] > mx) mx = rawMax[j]; if (rawMin[j] < mn) mn = rawMin[j]; }
                    maxA[k] = mx; minA[k] = mn;
                }

                var rng = new RandomNumberGenerator { Seed = 5164 };
                var lamps = new List<Transform3D>();
                int roadSegs = 0;
                for (int side = 0; side < 2; side++)
                {
                    var ok = new bool[n]; var aw = new Vector3[n]; var rf = new float[n];
                    for (int k = 0; k < n; k++)
                    {
                        if (!await Pause()) return;
                        Vector3 d = path[k].D, r0 = Right(d);
                        aw[k] = side == 0 ? r0 : -r0;
                        rf[k] = (side == 0 ? maxA[k] : -minA[k]) + 10.2f;
                        if (sK[k] < startS || sK[k] > endS) continue;
                        Vector3 c = path[k].P + aw[k] * (rf[k] + 6.2f); c.Y = 0f;
                        float al = (c.X - tp.X) * td.X + (c.Z - tp.Z) * td.Z;
                        if (al > -24f && al < 24f) continue;                                   // the pit of the road tunnel
                        if (BushNear(bwlWallPts, c, 9f) || BushNear(xings, c, 30f) || PfFobZone(c) || HrdInZone(c, 6f)) continue;
                        bool onPlat = false;
                        foreach (var f in fxPlat) { float ex = f.X - c.X, ez = f.Z - c.Z; if (ex * ex + ez * ez < 64f) { onPlat = true; break; } }
                        if (onPlat) continue;
                        if (ScnBetweenTracks(c, aw[k], d, 60f)) continue;
                        ok[k] = true;
                    }
                    SurfaceTool rst = null; int rseg = 0;
                    for (int k = 0; k + 1 < n; k++)
                    {
                        if (!ok[k] || !ok[k + 1]) continue;
                        if ((path[k].P - path[k + 1].P).Length() > 12.5f) continue;
                        if (rst == null) { rst = new SurfaceTool(); rst.Begin(Mesh.PrimitiveType.Triangles); rseg = 0; }
                        BsRoadSeg(rst, path[k].P, aw[k], rf[k], path[k + 1].P, aw[k + 1], rf[k + 1], rng); roadSegs++;
                        if (++rseg >= 40) { BsFlush(rst); rst = null; if (!await Pause()) return; }
                    }
                    if (rst != null) BsFlush(rst);

                    for (int k = 0; k < n; k++)
                    {
                        if (!ok[k] || k % 3 != 0) continue;       // a street lamp every 30 m
                        Vector3 ax = aw[k];
                        var bs = new Basis(ax, Vector3.Up, ax.Cross(Vector3.Up).Normalized());
                        Vector3 lp = path[k].P + ax * (rf[k] + 2.6f); lp.Y = -EmbDepthAt(lp);
                        lamps.Add(new Transform3D(bs, lp));
                    }
                }
                if (!await Pause()) return;
                ScnSpawnLamps(lamps, scnLampsBs);
                Collect();
                try { RefreshVisibilityAnchors(); } catch (System.Exception ex) { GD.PrintErr("Corridor anchors: " + ex.Message); }
                GD.Print("Corridor: " + roadSegs + " road pieces and " + lamps.Count + " street lamps from the km 2.5 post to the road tunnel");
            }
            catch (System.Exception ex) { GD.PrintErr("Corridor road: " + ex.Message); }
        }
    }
}
