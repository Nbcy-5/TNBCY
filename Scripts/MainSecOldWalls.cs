using Godot;
using System.Collections.Generic;

namespace TNBCY
{
    // v5.148 / APK 192: old brick walls with weeds, a service road and street lamps at Secunderabad.
    // SCENERY RULE (also in SCENERY_RULES.txt): scenery stands only BESIDE the tracks and the station, never over the whole ground (that would be wasted work).
    // Everything here is placed along the main line, past the ends of the cream boundary walls of MainBoundaryWall.cs, and every spot is tested with SoFree:
    //   - it must lie within SoBesideTrack (60 m) of a track, and the wall must keep 6.2 m from every track (the road 7 m);
    //   - it keeps away from the cream walls, level crossings, platforms, the foot-over-bridge stairs and the embankment;
    //   - v5.154: it never stands BETWEEN tracks (ScnBetweenTracks in MainScnRules.cs): no track may lie on its outer side.
    //  - Brick wall: 10 m pieces, red-brown brick courses in many shades, damp green base, soot on top, patches of old lime plaster, moss and stains, piers and a worn coping.
    //    About 1 piece in 6 is a broken wall (jagged top), and some pieces are missing. Wall grass: tufts of weeds on top of the wall, in cracks on the face and along the foot.
    //  - Road: a 6 m asphalt service road with kerbs and worn white lines runs outside the wall, with a street lamp every 30 m (v5.154: the lamps glow at night, see ScnSpawnLamps).
    //  - All of it is instanced (MultiMesh) with a visibility range, so it costs very little. Every step is inside try / catch: if something fails, the earlier scene stays.
    // Started by BushAuto (SecOldTick, twice a second) once the boundary walls and their trees exist.
    //
    // v5.163 / APK 207: the road no longer shimmers. Before, the white lines lay 1.2 cm above the asphalt and the asphalt 4 cm above the ground; far away the depth buffer cannot tell such layers apart
    // and they flickered. Now the road is ONE layer of flat strips that never overlap (the asphalt is cut round every line and dash), 7 cm above the ground, and the strips also give it a real look:
    // dusty sandy edges, darker worn wheel tracks in both lanes, lighter between them. The positions of the walls and of the road are kept in soWallPts / soRoadPts, so that the fences
    // of MainSecFences.cs do not stand inside them.
    public partial class Main
    {
        const float SoBesideTrack = 60f;
        const float SoRoadY = .07f, SoKerbY = .16f;
        static readonly float[] SoBrokenH = { 2.30f, 2.30f, 2.02f, 1.34f, .72f, .95f, 1.58f, 2.12f, 2.30f, 2.30f };
        // lateral edges of the 14 strips of the road, from the wall side (metres from the wall foot line xb) and how dark each one is (wheel tracks .80)
        static readonly float[] SoBandO = { 3.20f, 3.55f, 3.70f, 3.90f, 4.50f, 5.00f, 5.60f, 6.12f, 6.28f, 6.90f, 7.50f, 7.90f, 8.50f, 8.70f, 8.85f, 9.20f };
        static readonly float[] SoBandK = { 1f, 1f, 1f, .80f, 1f, .80f, 1f, 1f, 1f, .80f, 1f, .80f, 1f, 1f, 1f };
        bool soDone; object soGraph; int soWait;
        ArrayMesh soWallMesh, soBrokenMesh, soTuftMesh;
        StandardMaterial3D soWallMat, soRoadMat, soGrassMat;
        readonly List<Node> soNodes = new List<Node>();
        readonly List<Vector3> soWallPts = new List<Vector3>(), soRoadPts = new List<Vector3>();

        internal void SecOldTick()
        {
            if (sc == null || sc.Graph == null) return;
            if (soDone && soGraph != null && !ReferenceEquals(soGraph, sc.Graph)) { SoClear(); soDone = false; soWait = 0; }
            if (soDone) return;
            if (!secDone || sbmEdgeId != "d0" || !bwlBuilt || !bwlPlanted) return;
            if (++soWait < 4) return;
            soDone = true; soGraph = sc.Graph;
            try { SecOldBuild(); } catch (System.Exception ex) { GD.PrintErr("Old brick walls and road: " + ex.Message); }
        }

        void SoClear()
        {
            foreach (var n in soNodes) if (n != null && GodotObject.IsInstanceValid(n)) n.QueueFree();
            soNodes.Clear(); scnLampsSo.Clear(); soWallPts.Clear(); soRoadPts.Clear();
        }

        // ------------------------------------------------------------------ meshes
        static void SoBox(SurfaceTool sf, float x0, float x1, float y0, float y1, float z0, float z1, Color c) { SbmBox(sf, x0, x1, y0, y1, z0, z1, c); }

        static Color SoShade(Color c, float k) { return new Color(Mathf.Min(1f, c.R * k), Mathf.Min(1f, c.G * k), Mathf.Min(1f, c.B * k), 1f); }

        // 10 m of old brick wall. Local x = away from the track (front face at x = 0), z = along the wall, y = up.
        static ArrayMesh SoMakeWall(bool broken)
        {
            return BuildMesh(sf =>
            {
                var rng = new RandomNumberGenerator { Seed = broken ? 8812UL : 8811UL };
                Color body = new Color(.52f, .42f, .35f), moss = new Color(.13f, .22f, .08f), stain = new Color(.17f, .14f, .13f);
                Color[] bricks = { new Color(.50f, .23f, .16f), new Color(.44f, .20f, .14f), new Color(.55f, .27f, .19f), new Color(.38f, .18f, .13f), new Color(.31f, .22f, .20f), new Color(.60f, .37f, .27f) };
                const int segs = 10, courses = 15; const float ch = .153f;
                for (int j = 0; j < segs; j++)
                {
                    float z0 = -5f + j, z1 = z0 + 1f;
                    float hj = broken ? SoBrokenH[j] : 2.30f;
                    SoBox(sf, .012f, .36f, 0f, hj, z0 - .01f, z1 + .01f, body);
                    for (int c = 0; c < courses; c++)
                    {
                        float y0 = c * ch, y1 = y0 + ch - .012f;
                        if (y0 >= hj) break;
                        if (y1 > hj) y1 = hj;
                        Color bc = bricks[rng.RandiRange(0, bricks.Length - 1)];
                        float damp = Mathf.Clamp(1f - y0 / .9f, 0f, 1f) * rng.RandfRange(0f, .6f);
                        bc = bc.Lerp(new Color(.18f, .24f, .12f), damp * .5f);
                        float soot = Mathf.Clamp((y0 - 1.6f) / 1.2f, 0f, 1f) * rng.RandfRange(0f, .5f);
                        bc = bc.Lerp(new Color(.20f, .17f, .16f), soot);
                        if (rng.Randf() < .06f) bc = bc.Lerp(new Color(.74f, .66f, .54f), .75f);       // old lime plaster left on the wall
                        bc = SoShade(bc, rng.RandfRange(.85f, 1.1f));
                        SoBox(sf, 0f, .30f, y0 + .006f, y1, z0 + .006f, z1 - .006f, bc);
                    }
                    Color st = SoShade(new Color(.30f, .28f, .27f), rng.RandfRange(.85f, 1.15f));          // stone plinth
                    SoBox(sf, -.05f, .40f, 0f, Mathf.Min(.24f, hj), z0, z1, st);
                    if (!broken || hj > 2.29f)
                    {
                        Color cp = SoShade(new Color(.46f, .44f, .40f), rng.RandfRange(.8f, 1.15f));        // worn coping
                        SoBox(sf, -.05f, .41f, 2.30f, 2.42f, z0, z1, cp);
                    }
                }
                Color pier = new Color(.40f, .19f, .14f), cap = new Color(.50f, .48f, .44f);
                float[] pz0 = { -5.02f, -.24f, 4.78f }, pz1 = { -4.78f, .24f, 5.02f };
                for (int k = 0; k < 3; k++)
                {
                    float hp = broken && k == 1 ? 1.4f : 2.5f;
                    SoBox(sf, -.10f, .46f, 0f, hp, pz0[k], pz1[k], pier);
                    SoBox(sf, -.14f, .50f, hp, hp + .12f, pz0[k] - (k == 1 ? .06f : 0f), pz1[k] + (k == 1 ? .06f : 0f), cap);
                }
                for (int m = 0; m < 5; m++)                                                                  // moss at the foot
                {
                    float zc = rng.RandfRange(-4.2f, 4.2f), w = rng.RandfRange(.5f, 1.3f), y0 = rng.RandfRange(.24f, .6f);
                    SoBox(sf, -.008f, .02f, y0, y0 + rng.RandfRange(.2f, .5f), zc - w * .5f, zc + w * .5f, moss);
                }
                if (!broken)
                    for (int m = 0; m < 3; m++)                                                              // rain stains under the coping
                    {
                        float zc = rng.RandfRange(-4.2f, 4.2f), w = rng.RandfRange(.2f, .5f), y0 = rng.RandfRange(1.2f, 1.8f);
                        SoBox(sf, -.008f, .02f, y0, 2.30f, zc - w * .5f, zc + w * .5f, stain);
                    }
            });
        }

        // ------------------------------------------------------------------ road
        static Vector3 SoPt(Vector3 p, Vector3 a, float off, float y) { return new Vector3(p.X + a.X * off, y, p.Z + a.Z * off); }

        static void SoQuad(SurfaceTool st, Vector3 a, Vector3 b, Vector3 c, Vector3 d, Vector3 n, Color col)
        {
            st.SetColor(col); st.SetNormal(n); st.AddVertex(a);
            st.SetColor(col); st.SetNormal(n); st.AddVertex(b);
            st.SetColor(col); st.SetNormal(n); st.AddVertex(c);
            st.SetColor(col); st.SetNormal(n); st.AddVertex(a);
            st.SetColor(col); st.SetNormal(n); st.AddVertex(c);
            st.SetColor(col); st.SetNormal(n); st.AddVertex(d);
        }

        // a flat strip between two lateral offsets, along the part t0 to t1 of the segment
        static void SoStrip(SurfaceTool st, Vector3 p0, Vector3 a0, Vector3 p1, Vector3 a1, float o0, float o1, float y, Color col, float t0, float t1)
        {
            Vector3 q0 = p0.Lerp(p1, t0), q1 = p0.Lerp(p1, t1), b0 = a0.Lerp(a1, t0), b1 = a0.Lerp(a1, t1);
            SoQuad(st, SoPt(q0, b0, o0, y), SoPt(q0, b0, o1, y), SoPt(q1, b1, o1, y), SoPt(q1, b1, o0, y), Vector3.Up, col);
        }

        // one piece of road. Every strip lies in the same plane (SoRoadY) and none overlaps another, so nothing can flicker. Band 1 and 13 are the edge lines, band 7 the dashed centre line.
        void SoRoadSeg(SurfaceTool st, Vector3 p0, Vector3 a0, Vector3 p1, Vector3 a1, float xb, RandomNumberGenerator rng)
        {
            float g = rng.RandfRange(.125f, .15f);
            Color asp = new Color(g, g, g * 1.03f, 1f), sand = new Color(.36f, .33f, .28f, 1f), line = new Color(.78f, .78f, .72f, 1f);
            bool lineL = rng.Randf() > .2f, lineR = rng.Randf() > .2f, dash1 = rng.Randf() > .15f, dash2 = rng.Randf() > .15f;
            for (int b = 0; b + 1 < SoBandO.Length; b++)
            {
                float o0 = xb + SoBandO[b], o1 = xb + SoBandO[b + 1], k = SoBandK[b];
                Color c = new Color(asp.R * k, asp.G * k, asp.B * k, 1f);
                if (b == 0 || b == 14) c = asp.Lerp(sand, .55f);                                              // dusty edges
                if (b == 1) c = lineL ? line : asp;
                if (b == 13) c = lineR ? line : asp;
                if (b == 7)
                {
                    SoStrip(st, p0, a0, p1, a1, o0, o1, SoRoadY, asp, 0f, .05f);
                    SoStrip(st, p0, a0, p1, a1, o0, o1, SoRoadY, dash1 ? line : asp, .05f, .35f);
                    SoStrip(st, p0, a0, p1, a1, o0, o1, SoRoadY, asp, .35f, .55f);
                    SoStrip(st, p0, a0, p1, a1, o0, o1, SoRoadY, dash2 ? line : asp, .55f, .85f);
                    SoStrip(st, p0, a0, p1, a1, o0, o1, SoRoadY, asp, .85f, 1f);
                    continue;
                }
                SoStrip(st, p0, a0, p1, a1, o0, o1, SoRoadY, c, 0f, 1f);
            }
            Color kc = SoShade(new Color(.58f, .56f, .52f), rng.RandfRange(.85f, 1.1f));
            Vector3 an = (a0 + a1).Normalized();
            SoStrip(st, p0, a0, p1, a1, xb + 2.95f, xb + 3.2f, SoKerbY, kc, 0f, 1f);                                                 // kerbs
            SoQuad(st, SoPt(p0, a0, xb + 3.2f, SoRoadY), SoPt(p0, a0, xb + 3.2f, SoKerbY), SoPt(p1, a1, xb + 3.2f, SoKerbY), SoPt(p1, a1, xb + 3.2f, SoRoadY), an, kc);
            SoStrip(st, p0, a0, p1, a1, xb + 9.2f, xb + 9.45f, SoKerbY, kc, 0f, 1f);
            SoQuad(st, SoPt(p0, a0, xb + 9.2f, SoRoadY), SoPt(p0, a0, xb + 9.2f, SoKerbY), SoPt(p1, a1, xb + 9.2f, SoKerbY), SoPt(p1, a1, xb + 9.2f, SoRoadY), -an, kc);
        }

        void SoFlushRoad(SurfaceTool st)
        {
            var mi = new MeshInstance3D { Mesh = st.Commit(), MaterialOverride = soRoadMat, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off };
            AddChild(mi); Far(mi, 900f); soNodes.Add(mi);
        }

        // ------------------------------------------------------------------ placing
        // the one test every spot goes through: beside a track (within SoBesideTrack), but clear of tracks, walls, crossings, platforms, the footbridge and the embankment,
        // and never between tracks (away = out of the railway, along = along the piece)
        bool SoFree(Vector3 p, float trackMin, float wallMin, float xingR, List<TEdge> near, List<Vector3> xings, Vector3 away, Vector3 along)
        {
            p.Y = 0f;
            if (!BwlClear(p, trackMin, near)) return false;
            if (BwlClear(p, SoBesideTrack, near)) return false;
            if (BushNear(bwlWallPts, p, wallMin) || BushNear(xings, p, xingR)) return false;
            if (PfFobZone(p)) return false;
            foreach (var f in fxPlat) { float ex = f.X - p.X, ez = f.Z - p.Z; if (ex * ex + ez * ez < 64f) return false; }
            if (EmbDepthAt(p) > .003f) return false;
            if (ScnBetweenTracks(p, away, along, 60f)) return false;
            return true;
        }

        void SoAddTuft(Dictionary<long, List<ScInst>> cells, Vector3 p, RandomNumberGenerator rng, float s0, float s1)
        {
            float sz = rng.RandfRange(s0, s1);
            var bs = new Basis(Vector3.Up, rng.RandfRange(0f, Mathf.Tau)) * Basis.FromScale(new Vector3(sz, sz * rng.RandfRange(.8f, 1.5f), sz));
            float tt = rng.Randf();
            Color col = rng.Randf() < .15f ? new Color(1.05f, .92f, .55f, 1f) : new Color(.6f + .45f * tt, .85f + .25f * tt, .55f + .1f * tt, 1f);
            long ck = ScKey(p.X, p.Z, 300f);
            List<ScInst> l; if (!cells.TryGetValue(ck, out l)) { l = new List<ScInst>(); cells[ck] = l; }
            l.Add(new ScInst { T = new Transform3D(bs, p), C = col });
        }

        // weeds and wall grass on one wall piece: on top, in cracks on the face, along the foot
        void SoWallTufts(Dictionary<long, List<ScInst>> cells, Basis bs, Vector3 org, bool broken, RandomNumberGenerator rng)
        {
            for (int i = 0; i < 5; i++)
            {
                float z = rng.RandfRange(-4.8f, 4.8f); float y = 2.42f;
                if (broken) { int j = Mathf.Clamp((int)(z + 5f), 0, 9); y = SoBrokenH[j]; }
                SoAddTuft(cells, org + bs.X * rng.RandfRange(.05f, .3f) + bs.Z * z + Vector3.Up * y, rng, .9f, 2.0f);
            }
            for (int i = 0; i < 3; i++)
            {
                float z = rng.RandfRange(-4.5f, 4.5f); float top = broken ? SoBrokenH[Mathf.Clamp((int)(z + 5f), 0, 9)] : 2.3f;
                SoAddTuft(cells, org - bs.X * .02f + bs.Z * z + Vector3.Up * rng.RandfRange(.4f, Mathf.Max(.5f, top - .2f)), rng, .5f, 1.1f);
            }
            for (int i = 0; i < 6; i++)
                SoAddTuft(cells, org - bs.X * rng.RandfRange(.05f, .5f) + bs.Z * rng.RandfRange(-4.9f, 4.9f) + Vector3.Up * .02f, rng, 1.0f, 2.2f);
            for (int i = 0; i < 2; i++)
                SoAddTuft(cells, org + bs.X * rng.RandfRange(.45f, .9f) + bs.Z * rng.RandfRange(-4.9f, 4.9f) + Vector3.Up * .02f, rng, 1.2f, 2.4f);
        }

        void SoSpawn(ArrayMesh mesh, List<Transform3D> tr, List<Color> col)
        {
            for (int c0 = 0; c0 < tr.Count; c0 += 20)
            {
                int cn = Mathf.Min(20, tr.Count - c0);
                var mm = MM(mesh, soWallMat, cn, 700f, true);
                for (int i = 0; i < cn; i++) { mm.SetInstanceTransform(i, tr[c0 + i]); mm.SetInstanceColor(i, col[c0 + i]); }
            }
        }

        void SecOldBuild()
        {
            TStation stn = null;
            foreach (var st in sc.Graph.Stations)
                if (st != null && st.Edge != null && !st.Edge.Virtual && RTIsSec(st) && st.Edge.Id == "d0") { stn = st; break; }
            if (stn == null) return;
            float lo, b0, b1; SbmPlan(stn, out lo, out b0, out b1);
            TEdge e = stn.Edge; float cs = (b0 + b1) * .5f, sm0 = stn.Side == "L" ? -1f : 1f, xb = SecEdge + SecW;
            Vector3 pc = e.PosAt(cs); pc.Y = 0f;
            var near = BwlNearEdges(pc, 2200f);
            var runs = new List<List<BwlPt>> { BwlWalk(e, b1 + 240f, 560f, true), BwlWalk(e, lo - 220f, 560f, false) };

            if (soWallMesh == null)
            {
                soWallMesh = SoMakeWall(false); soBrokenMesh = SoMakeWall(true); soTuftMesh = RTTuftMesh();
                soWallMat = new StandardMaterial3D { AlbedoColor = Colors.White, VertexColorUseAsAlbedo = true, Roughness = 1f, Metallic = 0f, CullMode = BaseMaterial3D.CullModeEnum.Disabled };
                soRoadMat = new StandardMaterial3D { AlbedoColor = Colors.White, VertexColorUseAsAlbedo = true, Roughness = .93f, Metallic = 0f, CullMode = BaseMaterial3D.CullModeEnum.Disabled };
                soGrassMat = new StandardMaterial3D { VertexColorUseAsAlbedo = true, Roughness = 1f, CullMode = BaseMaterial3D.CullModeEnum.Disabled };
            }
            var rng = new RandomNumberGenerator { Seed = 5147 };
            var xings = BushCrossings();
            var full = new List<Transform3D>(); var fullC = new List<Color>(); var brk = new List<Transform3D>(); var brkC = new List<Color>(); var lamps = new List<Transform3D>();
            var tufts = new Dictionary<long, List<ScInst>>();
            int walls = 0, roadSegs = 0, before = GetChildCount();
            soWallPts.Clear(); soRoadPts.Clear();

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
                }
                SurfaceTool rst = null; int rseg = 0;
                for (int i = 0; i + 1 < n; i++)
                {
                    if (!rOk[i] || !rOk[i + 1]) continue;
                    if ((run[i].P - run[i + 1].P).Length() > 12.5f) continue;
                    if (rst == null) { rst = new SurfaceTool(); rst.Begin(Mesh.PrimitiveType.Triangles); rseg = 0; }
                    SoRoadSeg(rst, run[i].P, aw[i], run[i + 1].P, aw[i + 1], xb, rng); roadSegs++;
                    if (++rseg >= 40) { SoFlushRoad(rst); rst = null; }
                }
                if (rst != null) SoFlushRoad(rst);
            }

            SoSpawn(soWallMesh, full, fullC);
            SoSpawn(soBrokenMesh, brk, brkC);
            foreach (var kv in tufts)
            {
                var l = kv.Value; if (l.Count == 0) continue;
                var mm = MM(soTuftMesh, soGrassMat, l.Count, 160f, true);
                for (int i = 0; i < l.Count; i++) { mm.SetInstanceTransform(i, l[i].T); mm.SetInstanceColor(i, l[i].C); }
            }
            ScnSpawnLamps(lamps, scnLampsSo);
            for (int i = before; i < GetChildCount(); i++) { var ch = GetChild(i); if (!soNodes.Contains(ch)) soNodes.Add(ch); }
            try { RefreshVisibilityAnchors(); } catch (System.Exception ex) { GD.PrintErr("Old walls anchors: " + ex.Message); }
            GD.Print("Secunderabad: " + walls + " old brick wall pieces, " + roadSegs + " road pieces, " + lamps.Count + " street lamps");
        }
    }
}
