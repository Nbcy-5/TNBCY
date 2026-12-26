using Godot;
using System.Collections.Generic;

namespace TNBCY
{
    // v5.154 / APK 198: three things.
    //  1. A rule that every wall, fence and road piece follows: it must never stand BETWEEN tracks. ScnBetweenTracks says yes when a track lies on the outer side of a piece (or right at it),
    //     so the piece would have tracks on both sides. Used by the old brick walls and road (MainSecOldWalls.cs), and the fences of MainSecFences.cs are filtered with it after they are placed.
    //  2. Streets in the building areas (the houses, flats and shops of MainTracksideBuildings.cs, from the platform end to the km 2.5 post): a service road with kerbs and worn lines runs
    //     between the line and the houses, short lanes lead off it towards the buildings, and street lamps stand along it. On the lowered ground of the embankment the road and the lamps follow the ground.
    //  3. Street lights for night: the lamp heads glow at night (their material follows rzDark of MainRealism.cs), and every lamp is added to rzLamps, so the real lights of the game (the 3 nearest lamps
    //     within 70 m of the train) light the road. The lamps are placed by SecOldBuild and by the streets below, through ScnSpawnLamps.
    // SCENERY RULE (SCENERY_RULES.txt): only beside the tracks and in the building areas along them, never over the empty ground.
    // Started by BushAuto (ScnTick, twice a second). Every step is inside try / catch.
    // The streets are built in small steps: after about 6 ms of work the build waits for the next frame, so it causes no long freeze while driving.
    //
    // v5.163 / APK 207: the streets use the same flat, non-overlapping road strips as the old service road (SoBandO / SoBandK / SoRoadY of MainSecOldWalls.cs): the lines are no longer laid on top of the
    // asphalt (they flickered far away), the road lies 7 cm above the ground, and it has dusty edges and worn wheel tracks.
    public partial class Main
    {
        Dictionary<long, List<Vector3>> scnGrid; object scnGridGraph;
        bool scnStreetsDone, scnStreetsBuilding, scnFenceFiltered; object scnStreetGraph; int scnWait, scnFWait, scnAddedSo, scnAddedBs;
        readonly List<Node> scnNodes = new List<Node>();
        readonly List<Vector3> scnLampsSo = new List<Vector3>(), scnLampsBs = new List<Vector3>();
        object scnLampScenario;
        ArrayMesh scnPoleMesh, scnHeadMesh; StandardMaterial3D scnPoleMat, scnHeadMat, scnRoadMat;
        readonly HashSet<string> scnErrs = new HashSet<string>();

        void ScnErr(string what, System.Exception ex) { if (scnErrs.Add(what)) GD.PrintErr("Streets " + what + ": " + ex.Message); }

        // ------------------------------------------------------------------ the between-the-tracks rule
        // a grid (24 m cells) of points every 4 m along every track
        Dictionary<long, List<Vector3>> ScnGrid()
        {
            if (scnGrid != null && ReferenceEquals(scnGridGraph, sc.Graph)) return scnGrid;
            var g = new Dictionary<long, List<Vector3>>();
            foreach (var ed in sc.Graph.Edges.Values)
            {
                if (ed == null || ed.Virtual || ed.Pts == null || ed.Pts.Count < 2) continue;
                for (float t = 0f; t <= ed.Length; t += 4f)
                {
                    Vector3 q = ed.PosAt(t); q.Y = 0f;
                    long ck = ScKey(q.X, q.Z, 24f);
                    List<Vector3> l; if (!g.TryGetValue(ck, out l)) { l = new List<Vector3>(); g[ck] = l; }
                    l.Add(q);
                }
            }
            scnGrid = g; scnGridGraph = sc.Graph;
            return g;
        }

        // away = the direction out of the railway for this piece, along = along the piece. True when a track lies on the outer side within reach metres, or closer than 2.5 m inside.
        bool ScnBetweenTracks(Vector3 p, Vector3 away, Vector3 along, float reach)
        {
            var g = ScnGrid(); int rc = Mathf.CeilToInt(reach / 24f);
            for (int gx = -rc; gx <= rc; gx++)
                for (int gz = -rc; gz <= rc; gz++)
                {
                    List<Vector3> l; if (!g.TryGetValue(ScKey(p.X + gx * 24f, p.Z + gz * 24f, 24f), out l)) continue;
                    foreach (var t in l)
                    {
                        float vx = t.X - p.X, vz = t.Z - p.Z;
                        float al = vx * along.X + vz * along.Z; if (al < -12f || al > 12f) continue;
                        float lat = vx * away.X + vz * away.Z;
                        if (lat > -2.5f && lat < reach) return true;
                    }
                }
            return false;
        }

        // sideways extent of the tracks around a point of the Down main (r0 = right of the line)
        void ScnExtent(Vector3 P, Vector3 d, Vector3 r0, out float lmin, out float lmax)
        {
            lmin = 0f; lmax = 0f; var g = ScnGrid();
            for (int gx = -2; gx <= 2; gx++)
                for (int gz = -2; gz <= 2; gz++)
                {
                    List<Vector3> l; if (!g.TryGetValue(ScKey(P.X + gx * 24f, P.Z + gz * 24f, 24f), out l)) continue;
                    foreach (var t in l)
                    {
                        float vx = t.X - P.X, vz = t.Z - P.Z;
                        float al = vx * d.X + vz * d.Z; if (al < -7f || al > 7f) continue;
                        float lat = vx * r0.X + vz * r0.Z; if (lat < -40f || lat > 40f) continue;
                        if (lat < lmin) lmin = lat;
                        if (lat > lmax) lmax = lat;
                    }
                }
        }

        // fence pieces that would stand between tracks are hidden (the pieces are instances of a MultiMesh, so they are shrunk to nothing)
        void ScnFilterFences()
        {
            int hidden = 0, total = 0;
            foreach (var n in sfNodes)
            {
                var mmi = n as MultiMeshInstance3D;
                if (mmi == null || !GodotObject.IsInstanceValid(mmi) || mmi.Multimesh == null) continue;
                var mm = mmi.Multimesh; Vector3 off = mmi.Position; int cnt = mm.InstanceCount;
                for (int i = 0; i < cnt; i++)
                {
                    Transform3D t = mm.GetInstanceTransform(i); total++;
                    Vector3 pos = t.Origin + off; pos.Y = 0f;
                    if (!ScnBetweenTracks(pos, t.Basis.X.Normalized(), t.Basis.Z.Normalized(), 60f)) continue;
                    mm.SetInstanceTransform(i, new Transform3D(Basis.FromScale(new Vector3(.0001f, .0001f, .0001f)), t.Origin)); hidden++;
                }
            }
            GD.Print("Fences: " + hidden + " of " + total + " pieces would stand between tracks and were taken away");
        }

        // ------------------------------------------------------------------ street lamps (shared by the old walls road and the building streets)
        void ScnLampInit()
        {
            if (scnPoleMesh != null) return;
            scnPoleMesh = BuildMesh(sf =>
            {
                Color steel = new Color(.16f, .17f, .18f), conc = new Color(.48f, .46f, .43f);
                SoBox(sf, -.15f, .15f, 0f, .45f, -.15f, .15f, conc);
                SoBox(sf, -.06f, .06f, .45f, 6.6f, -.06f, .06f, steel);
                SoBox(sf, -.05f, 1.75f, 6.5f, 6.6f, -.04f, .04f, steel);
            });
            scnHeadMesh = BuildMesh(sf => { SoBox(sf, 1.35f, 1.95f, 6.36f, 6.5f, -.15f, .15f, new Color(.95f, .90f, .70f)); });
            scnPoleMat = new StandardMaterial3D { AlbedoColor = Colors.White, VertexColorUseAsAlbedo = true, Roughness = .7f, Metallic = .3f, CullMode = BaseMaterial3D.CullModeEnum.Disabled };
            scnHeadMat = new StandardMaterial3D { AlbedoColor = new Color(.95f, .90f, .70f), EmissionEnabled = true, Emission = new Color(1f, .88f, .55f), EmissionEnergyMultiplier = 0f, CullMode = BaseMaterial3D.CullModeEnum.Disabled };
        }

        // lamps: local x = away from the track (the arm reaches over the road). reg = where the light positions go
        void ScnSpawnLamps(List<Transform3D> lamps, List<Vector3> reg)
        {
            ScnLampInit();
            for (int c0 = 0; c0 < lamps.Count; c0 += 12)
            {
                int cn = Mathf.Min(12, lamps.Count - c0);
                var m1 = MM(scnPoleMesh, scnPoleMat, cn, 500f);
                var m2 = MM(scnHeadMesh, scnHeadMat, cn, 500f);
                for (int i = 0; i < cn; i++) { m1.SetInstanceTransform(i, lamps[c0 + i]); m2.SetInstanceTransform(i, lamps[c0 + i]); }
            }
            foreach (var l in lamps) reg.Add(l.Origin + l.Basis.X * 1.65f + Vector3.Up * 6.3f);
        }

        // the lamps join the game's night lights, and the lamp heads glow at night
        void ScnLampRegistry()
        {
            if (scnHeadMat != null) scnHeadMat.EmissionEnergyMultiplier = rzReady ? Mathf.Clamp(rzDark * 6f, 0f, 4f) : 0f;
            if (!rzReady || rzSeen == null) return;
            if (!ReferenceEquals(scnLampScenario, rzSeen)) { scnLampScenario = rzSeen; scnAddedSo = 0; scnAddedBs = 0; }
            if (scnAddedSo > scnLampsSo.Count) scnAddedSo = 0;
            if (scnAddedBs > scnLampsBs.Count) scnAddedBs = 0;
            while (scnAddedSo < scnLampsSo.Count) rzLamps.Add(scnLampsSo[scnAddedSo++]);
            while (scnAddedBs < scnLampsBs.Count) rzLamps.Add(scnLampsBs[scnAddedBs++]);
        }

        // ------------------------------------------------------------------ tick
        internal void ScnTick()
        {
            if (sc == null || sc.Graph == null) return;
            if (!scnStreetsBuilding && scnStreetGraph != null && !ReferenceEquals(scnStreetGraph, sc.Graph)) ScnClear();
            try { ScnLampRegistry(); } catch (System.Exception ex) { ScnErr("lamps", ex); }
            if (!sfDone) scnFWait = 0;
            else if (!scnFenceFiltered && ++scnFWait >= 4)
            {
                scnFenceFiltered = true;
                try { ScnFilterFences(); } catch (System.Exception ex) { ScnErr("fence filter", ex); }
            }
            if (scnStreetsDone || scnStreetsBuilding || tsbOff || tsbGraph == null) return;
            if (!secDone || sbmEdgeId != "d0" || !bwlBuilt || !bwlPlanted || !soDone || !sfDone || !(embReady || embGiveUp)) return;
            if (++scnWait < 10) return;
            ScnStreetsRun();
        }

        // scnStreetsDone is set only when the build has ended, so the steps that wait for the streets (the road) still start after them
        async void ScnStreetsRun()
        {
            scnStreetsBuilding = true; scnStreetGraph = sc.Graph;
            var graph = sc.Graph;
            try { await ScnStreetsBuild(); } catch (System.Exception ex) { ScnErr("build", ex); }
            if (!GodotObject.IsInstanceValid(this)) return;
            scnStreetsBuilding = false;
            if (sc != null && ReferenceEquals(graph, sc.Graph)) scnStreetsDone = true;
            else ScnClear();
        }

        void ScnClear()
        {
            foreach (var n in scnNodes) if (n != null && GodotObject.IsInstanceValid(n)) n.QueueFree();
            scnNodes.Clear(); scnLampsBs.Clear();
            scnStreetsDone = false; scnFenceFiltered = false; scnStreetGraph = null; scnWait = 0; scnFWait = 0; scnGrid = null;
        }

        // ------------------------------------------------------------------ the streets
        static Vector3 BsPt(Main m, Vector3 p, Vector3 a, float off, float y)
        {
            float x = p.X + a.X * off, z = p.Z + a.Z * off;
            return new Vector3(x, y - m.EmbDepthAt(new Vector3(x, 0f, z)), z);
        }

        // a flat strip between two lateral offsets along the part t0 to t1 of a segment. o0 and o1 = how far out of the railway the road reference lies at both ends
        void BsStrip(SurfaceTool st, Vector3 p0, Vector3 a0, float r0, Vector3 p1, Vector3 a1, float r1, float oa, float ob, float y, Color col, float t0, float t1)
        {
            Vector3 q0 = p0.Lerp(p1, t0), q1 = p0.Lerp(p1, t1), b0 = a0.Lerp(a1, t0), b1 = a0.Lerp(a1, t1);
            float s0 = Mathf.Lerp(r0, r1, t0), s1 = Mathf.Lerp(r0, r1, t1);
            SoQuad(st, BsPt(this, q0, b0, s0 + oa, y), BsPt(this, q0, b0, s0 + ob, y), BsPt(this, q1, b1, s1 + ob, y), BsPt(this, q1, b1, s1 + oa, y), Vector3.Up, col);
        }

        // v5.163: the same flat strips as SoRoadSeg (MainSecOldWalls.cs): one layer, nothing overlaps, dusty edges, worn wheel tracks, dashed centre line
        void BsRoadSeg(SurfaceTool st, Vector3 p0, Vector3 a0, float r0, Vector3 p1, Vector3 a1, float r1, RandomNumberGenerator rng)
        {
            float g = rng.RandfRange(.125f, .15f);
            Color asp = new Color(g, g, g * 1.03f, 1f), sand = new Color(.36f, .33f, .28f, 1f), line = new Color(.78f, .78f, .72f, 1f);
            bool lineL = rng.Randf() > .2f, lineR = rng.Randf() > .2f, dash1 = rng.Randf() > .15f, dash2 = rng.Randf() > .15f;
            for (int b = 0; b + 1 < SoBandO.Length; b++)
            {
                float oa = SoBandO[b], ob = SoBandO[b + 1], k = SoBandK[b];
                Color c = new Color(asp.R * k, asp.G * k, asp.B * k, 1f);
                if (b == 0 || b == 14) c = asp.Lerp(sand, .55f);
                if (b == 1) c = lineL ? line : asp;
                if (b == 13) c = lineR ? line : asp;
                if (b == 7)
                {
                    BsStrip(st, p0, a0, r0, p1, a1, r1, oa, ob, SoRoadY, asp, 0f, .05f);
                    BsStrip(st, p0, a0, r0, p1, a1, r1, oa, ob, SoRoadY, dash1 ? line : asp, .05f, .35f);
                    BsStrip(st, p0, a0, r0, p1, a1, r1, oa, ob, SoRoadY, asp, .35f, .55f);
                    BsStrip(st, p0, a0, r0, p1, a1, r1, oa, ob, SoRoadY, dash2 ? line : asp, .55f, .85f);
                    BsStrip(st, p0, a0, r0, p1, a1, r1, oa, ob, SoRoadY, asp, .85f, 1f);
                    continue;
                }
                BsStrip(st, p0, a0, r0, p1, a1, r1, oa, ob, SoRoadY, c, 0f, 1f);
            }
            Color kc = SoShade(new Color(.58f, .56f, .52f), rng.RandfRange(.85f, 1.1f));
            Vector3 an = (a0 + a1).Normalized();
            BsStrip(st, p0, a0, r0, p1, a1, r1, 2.95f, 3.2f, SoKerbY, kc, 0f, 1f);
            SoQuad(st, BsPt(this, p0, a0, r0 + 3.2f, SoRoadY), BsPt(this, p0, a0, r0 + 3.2f, SoKerbY), BsPt(this, p1, a1, r1 + 3.2f, SoKerbY), BsPt(this, p1, a1, r1 + 3.2f, SoRoadY), an, kc);
            BsStrip(st, p0, a0, r0, p1, a1, r1, 9.2f, 9.45f, SoKerbY, kc, 0f, 1f);
            SoQuad(st, BsPt(this, p0, a0, r0 + 9.2f, SoRoadY), BsPt(this, p0, a0, r0 + 9.2f, SoKerbY), BsPt(this, p1, a1, r1 + 9.2f, SoKerbY), BsPt(this, p1, a1, r1 + 9.2f, SoRoadY), -an, kc);
        }

        void BsFlush(SurfaceTool st)
        {
            var mi = new MeshInstance3D { Mesh = st.Commit(), MaterialOverride = scnRoadMat, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off };
            AddChild(mi); Far(mi, 900f); scnNodes.Add(mi);
        }

        bool BsBuildingNear(Vector3 c, Vector3 away, float radius)
        {
            float r2 = radius * radius;
            foreach (var z in hrdZones)
            {
                float vx = z.C.X - c.X, vz = z.C.Z - c.Z;
                if (vx * vx + vz * vz > r2) continue;
                if (vx * away.X + vz * away.Z > 0f) return true;
            }
            return false;
        }

        async System.Threading.Tasks.Task ScnStreetsBuild()
        {
            var graph = sc.Graph;
            TStation stn = null;
            foreach (var st in graph.Stations)
                if (st != null && st.Edge != null && !st.Edge.Virtual && RTIsSec(st) && st.Edge.Id == "d0") { stn = st; break; }
            if (stn == null) return;

            ulong t0 = Time.GetTicksUsec();
            // waits for the next frame when this one has had enough work; false = the drive was left, so stop
            async System.Threading.Tasks.Task<bool> Pause()
            {
                if (Time.GetTicksUsec() - t0 < 6000) return true;
                await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
                if (!GodotObject.IsInstanceValid(this) || !IsInsideTree() || sc == null || !ReferenceEquals(graph, sc.Graph)) return false;
                t0 = Time.GetTicksUsec();
                return true;
            }

            float lo, b0, b1; SbmPlan(stn, out lo, out b0, out b1);
            TEdge e = stn.Edge; float sm0 = stn.Side == "L" ? -1f : 1f;
            var rc = new RouteCentre(graph);
            if (!await Pause()) return;
            float sB1 = SfRouteS(rc, e.PosAt(Mathf.Min(b1, e.Length)));
            float len = TsbEndS - sB1 - 20f;                       // up to the km 2.5 post, where the buildings end
            if (len < 100f) return;
            if (!await Pause()) return;
            var path = BwlWalk(e, Mathf.Min(b1 + 20f, e.Length), len, true);
            int n = path.Count; if (n < 4) return;

            if (scnRoadMat == null) scnRoadMat = new StandardMaterial3D { AlbedoColor = Colors.White, VertexColorUseAsAlbedo = true, Roughness = .93f, Metallic = 0f, CullMode = BaseMaterial3D.CullModeEnum.Disabled };
            var rng = new RandomNumberGenerator { Seed = 5154 };
            var xings = BushCrossings();

            // sideways extent of the tracks at every point, smoothed over +-4 points, so the road keeps an even distance from the outermost track
            var rawMax = new float[n]; var rawMin = new float[n]; var maxA = new float[n]; var minA = new float[n];
            for (int k = 0; k < n; k++)
            {
                if (!await Pause()) return;
                Vector3 d = path[k].D; ScnExtent(path[k].P, d, Right(d), out rawMin[k], out rawMax[k]);
            }
            for (int k = 0; k < n; k++)
            {
                float mx = 0f, mn = 0f;
                for (int j = Mathf.Max(0, k - 4); j <= Mathf.Min(n - 1, k + 4); j++) { if (rawMax[j] > mx) mx = rawMax[j]; if (rawMin[j] < mn) mn = rawMin[j]; }
                maxA[k] = mx; minA[k] = mn;
            }

            var lamps = new List<Transform3D>();
            int roadSegs = 0, lanes = 0;
            for (int side = 0; side < 2; side++)
            {
                bool plat = side == 0 ? sm0 > 0f : sm0 < 0f;
                var ok = new bool[n]; var aw = new Vector3[n]; var rf = new float[n];
                for (int k = 0; k < n; k++)
                {
                    if (!await Pause()) return;
                    Vector3 d = path[k].D, r0 = Right(d);
                    aw[k] = side == 0 ? r0 : -r0;
                    rf[k] = (side == 0 ? maxA[k] : -minA[k]) + 8.2f;          // the road lies from rf + 3.2 to rf + 9.2 m out of the outermost track
                    if (k < 30 || (plat && k < 82)) continue;
                    Vector3 c = path[k].P + aw[k] * (rf[k] + 6.2f); c.Y = 0f;
                    if (!BsBuildingNear(c, aw[k], 75f)) continue;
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
                    if (!ok[k]) continue;
                    if (!await Pause()) return;
                    Vector3 ax = aw[k];
                    var bs = new Basis(ax, Vector3.Up, ax.Cross(Vector3.Up).Normalized());
                    if (k % 3 == 0)       // a street lamp every 30 m
                    {
                        Vector3 lp = path[k].P + ax * (rf[k] + 2.6f); lp.Y = -EmbDepthAt(lp);
                        lamps.Add(new Transform3D(bs, lp));
                    }
                    if (k % 9 == 4)       // a lane towards the buildings
                    {
                        var pts = new List<Vector3>(); float start = rf[k] + 9.45f;
                        for (int j = 0; j <= 6; j++)
                        {
                            Vector3 q = path[k].P + ax * (start + j * 8f); q.Y = 0f;
                            if (j > 0 && (HrdInZone(q, 5f) || BushNear(bwlWallPts, q, 6f) || BushNear(xings, q, 25f) || PfFobZone(q))) break;
                            pts.Add(q);
                        }
                        if (pts.Count < 3 || !BsBuildingNear(pts[pts.Count - 1], ax, 30f)) continue;
                        var lst = new SurfaceTool(); lst.Begin(Mesh.PrimitiveType.Triangles);
                        Vector3 pd = path[k].D * 2f; float g = rng.RandfRange(.125f, .15f); Color col = new Color(g, g, g * 1.03f, 1f);
                        for (int j = 0; j + 1 < pts.Count; j++)
                        {
                            Vector3 a = pts[j] + pd, b = pts[j] - pd, c2 = pts[j + 1] - pd, d2 = pts[j + 1] + pd;
                            a.Y = SoRoadY - EmbDepthAt(a); b.Y = SoRoadY - EmbDepthAt(b); c2.Y = SoRoadY - EmbDepthAt(c2); d2.Y = SoRoadY - EmbDepthAt(d2);
                            SoQuad(lst, a, b, c2, d2, Vector3.Up, col);
                        }
                        BsFlush(lst); lanes++;
                    }
                }
            }
            if (!await Pause()) return;
            int before = GetChildCount();
            ScnSpawnLamps(lamps, scnLampsBs);
            for (int i = before; i < GetChildCount(); i++) { var ch = GetChild(i); if (!scnNodes.Contains(ch)) scnNodes.Add(ch); }
            try { RefreshVisibilityAnchors(); } catch (System.Exception ex) { ScnErr("anchors", ex); }
            GD.Print("Streets: " + roadSegs + " road pieces, " + lanes + " lanes, " + lamps.Count + " street lamps in the building areas");
        }
    }
}
