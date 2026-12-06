using Godot;
using System.Collections.Generic;

namespace TNBCY
{
    // v5.106: Secunderabad boundary walls, a tree backdrop behind them, and a dark soil ground in the yard.
    //  - Walls: the Indian Railway boundary wall (footing, oxide-red lower band, cream plaster, 5 piers per 10 m, panel reveals, coping, steel railing; 3.13 m high,
    //    modelled after indian_railway_wall_assets.zip) continues the station wall of Platform 1 past both ends of the platform, and a second wall closes the far side of the yard.
    //    A 10 m piece is skipped wherever any track passes closer than about 6 m, so a wall never cuts across the throat of the yard.
    //  - Trees and shrubs: stand in staggered rows behind the old wall, behind the extensions, behind the far wall and behind the wings of the station building
    //    (not in front of the porch and forecourt). They reuse the tree and bush shapes of MainScenery2.cs / MainScenery3.cs, so they follow the season colours too.
    //  - Yard soil: a soft-edged ribbon of dark brown-grey soil with pale clods and a rusty patch (colours taken from the reference photo, painted in code) lies under and beside the yard tracks.
    // Nothing is loaded from files, and every step is wrapped in try / catch: if anything fails, the earlier scene simply stays.
    // It starts a second after the station build (see BwlSchedule, called from NatureInit).
    public partial class Main
    {
        struct BwlPt { public Vector3 P, D; }
        struct BwlSpot { public Vector3 P; public int Kind; }      // Kind 0 = tree, 1 = shrub

        readonly List<BwlSpot> bwlSpots = new List<BwlSpot>();
        bool bwlScheduled, bwlBuilt, bwlPlanted; int bwlTries;
        ArrayMesh bwlWallMesh; Material bwlWallMat;

        static readonly Color BwlConcrete = new Color(.52f, .50f, .46f), BwlPlaster = new Color(.84f, .76f, .60f), BwlPier = new Color(.88f, .81f, .66f),
            BwlOxide = new Color(.55f, .26f, .20f), BwlReveal = new Color(.74f, .66f, .52f), BwlCoping = new Color(.62f, .60f, .56f), BwlSteel = new Color(.10f, .11f, .12f);

        // Soil like the reference photo: mean colour about (0.21, 0.18, 0.16), darker crevices, paler clods, a faint reddish patch.
        const string BwlSoilShader = @"
shader_type spatial;
render_mode blend_mix, depth_draw_opaque, cull_disabled, diffuse_lambert, specular_disabled;
// yard soil v5.106
varying vec3 wp;
void vertex() { wp = (MODEL_MATRIX * vec4(VERTEX, 1.0)).xyz; }
float h21(vec2 p) { return fract(sin(dot(p, vec2(127.1, 311.7))) * 43758.5453); }
float vn(vec2 p) {
    vec2 i = floor(p); vec2 f = fract(p); f = f * f * (3.0 - 2.0 * f);
    return mix(mix(h21(i), h21(i + vec2(1.0, 0.0)), f.x), mix(h21(i + vec2(0.0, 1.0)), h21(i + vec2(1.0, 1.0)), f.x), f.y);
}
void fragment() {
    vec2 p = wp.xz;
    float n1 = vn(p * 0.18);
    float n2 = vn(p * 0.9 + vec2(7.3, 1.7));
    float n3 = vn(p * 3.7 + vec2(2.1, 9.4));
    float n4 = vn(p * 13.0 + vec2(5.0, 3.3));
    float tone = 0.55 * n2 + 0.30 * n3 + 0.15 * n4;
    vec3 dark = vec3(0.115, 0.098, 0.090);
    vec3 mid = vec3(0.215, 0.182, 0.163);
    vec3 pale = vec3(0.300, 0.268, 0.245);
    vec3 col = mix(dark, mid, smoothstep(0.25, 0.70, tone));
    col = mix(col, pale, smoothstep(0.62, 0.90, n3 * 0.6 + n4 * 0.4) * 0.55);
    col = mix(col, vec3(0.30, 0.20, 0.15), smoothstep(0.55, 0.85, n1) * 0.28);
    float speck = step(0.93, h21(floor(p * 55.0)));
    col *= (1.0 + 0.35 * speck) * (0.92 + 0.16 * n4);
    ALBEDO = pow(col, vec3(2.2));
    ROUGHNESS = 1.0;
    ALPHA = smoothstep(0.0, 1.0, clamp(COLOR.r, 0.0, 1.0));
}";

        // ------------------------------------------------------------------ scheduling
        void BwlSchedule() { if (bwlScheduled) return; bwlScheduled = true; BwlWait(); }

        void BwlWait()
        {
            var tree = GetTree(); if (tree == null) return;
            tree.CreateTimer(1.0).Timeout += BwlPoll;
        }

        void BwlPoll()
        {
            try
            {
                if (!GodotObject.IsInstanceValid(this) || !IsInsideTree() || bwlPlanted) return;
                bwlTries++;
                if (!bwlBuilt && sc != null && sc.Graph != null && secDone && sbmEdgeId == "d0") { bwlBuilt = true; BwlFromStation(); }
                if (bwlBuilt && scLeafMat != null && scTree != null && scBush != null) { bwlPlanted = true; BwlPlant(); return; }
                if (bwlTries < 300) BwlWait();
            }
            catch (System.Exception ex) { bwlPlanted = true; GD.PrintErr("Boundary walls: " + ex.Message); }
        }

        void BwlFromStation()
        {
            try
            {
                TStation stn = null;
                foreach (var st in sc.Graph.Stations)
                    if (st != null && st.Edge != null && !st.Edge.Virtual && RTIsSec(st) && st.Edge.Id == "d0") { stn = st; break; }
                if (stn == null) return;
                float lo, b0, b1; SbmPlan(stn, out lo, out b0, out b1);
                BwlBuild(stn.Edge, (b0 + b1) * .5f, stn.Side == "L" ? -1f : 1f, SecEdge + SecW, lo, b0, b1);
            }
            catch (System.Exception ex) { GD.PrintErr("Boundary walls: " + ex.Message); }
        }

        // ------------------------------------------------------------------ helpers
        TEdge BwlNext(TEdge e)
        {
            if (e == null || e.To == null) return null;
            var o = e.To.Outs;
            return (o != null && o.Count > 0) ? o[0] : null;
        }

        // Centre points of 10 m pieces along the main line, forward or backward from distance s on edge e, crossing from edge to edge.
        List<BwlPt> BwlWalk(TEdge e, float s, float len, bool forward)
        {
            var res = new List<BwlPt>(); float remain = len; TEdge cur = e; float pos = s;
            for (int guard = 0; guard < 400 && cur != null && remain >= 9.5f; guard++)
            {
                float avail = forward ? cur.Length - pos : pos;
                if (avail < 10f)
                {
                    cur = forward ? BwlNext(cur) : PredOf(cur);
                    if (cur == null) break;
                    pos = forward ? 0f : cur.Length;
                    continue;
                }
                float mid = forward ? pos + 5f : pos - 5f;
                Vector3 d = cur.DirAt(mid); d.Y = 0f;
                if (d.LengthSquared() < 1e-6f) break;
                res.Add(new BwlPt { P = cur.PosAt(mid), D = d.Normalized() });
                pos += forward ? 10f : -10f; remain -= 10f;
            }
            return res;
        }

        // The edges that have a point within radius of c (hidden reverse twins left out).
        List<TEdge> BwlNearEdges(Vector3 c, float radius)
        {
            var l = new List<TEdge>(); float r2 = radius * radius;
            foreach (var ed in sc.Graph.Edges.Values)
            {
                if (ed == null || ed.Pts == null || ed.Pts.Count < 2) continue;
                if (ed.Id != null && ed.Id.StartsWith("r~", System.StringComparison.Ordinal)) continue;
                bool near = false;
                foreach (var q in ed.Pts) { float dx = q.X - c.X, dz = q.Z - c.Z; if (dx * dx + dz * dz < r2) { near = true; break; } }
                if (near) l.Add(ed);
            }
            return l;
        }

        // True when p is at least minD metres from every track in the list.
        bool BwlClear(Vector3 p, float minD, List<TEdge> near)
        {
            p.Y = 0f;
            foreach (var ed in near)
            {
                Vector3 c = PfClosest(p, ed.Pts); c.Y = 0f;
                if ((c - p).Length() < minD) return false;
            }
            return true;
        }

        // ------------------------------------------------------------------ the wall piece (10 m, local x = away from the track, front face at x = 0, z = along the wall)
        static ArrayMesh BwlMakeWall()
        {
            return BuildMesh(sf =>
            {
                SbmBox(sf, -.12f, .57f, 0f, .25f, -5.02f, 5.02f, BwlConcrete);                       // concrete footing
                SbmBox(sf, 0f, .45f, .25f, 1.15f, -5.02f, 5.02f, BwlOxide);                           // oxide-red lower band
                SbmBox(sf, 0f, .45f, 1.15f, 2.40f, -5.02f, 5.02f, BwlPlaster);                        // aged cream plaster
                SbmBox(sf, -.08f, .53f, 2.40f, 2.55f, -5.02f, 5.02f, BwlCoping);                      // coping
                for (int k = -2; k <= 2; k++)                                                           // 5 piers
                {
                    float zc = k * 2f;
                    SbmBox(sf, -.12f, .57f, .25f, 1.15f, zc - .25f, zc + .25f, BwlOxide);
                    SbmBox(sf, -.12f, .57f, 1.15f, 2.45f, zc - .25f, zc + .25f, BwlPier);
                    SbmBox(sf, -.16f, .61f, 2.45f, 2.60f, zc - .33f, zc + .33f, BwlCoping);          // pier cap
                }
                for (int k = -2; k <= 1; k++)                                                           // 4 panel reveals between the piers
                {
                    float zc = k * 2f + 1f;
                    SbmBox(sf, -.02f, 0f, 1.35f, 2.20f, zc - .60f, zc + .60f, BwlReveal);
                }
                for (int i = 0; i <= 40; i++)                                                           // 41 steel uprights
                {
                    float z = -5f + i * .25f;
                    SbmBox(sf, .20f, .25f, 2.55f, 3.13f, z - .015f, z + .015f, BwlSteel);
                }
                float[] ry = { 2.66f, 2.89f, 3.10f };                                                   // 3 horizontal rails
                foreach (float y in ry) SbmBox(sf, .195f, .255f, y - .015f, y + .015f, -5.02f, 5.02f, BwlSteel);
            });
        }

        // ------------------------------------------------------------------ build
        void BwlBuild(TEdge e, float cs, float sm0, float xb, float lo, float b0, float b1)
        {
            bwlSpots.Clear();
            Vector3 pc = e.PosAt(cs); pc.Y = 0f;
            var near = BwlNearEdges(pc, 900f);
            try { BwlGround(near, pc); } catch (System.Exception ex) { GD.PrintErr("Yard soil: " + ex.Message); }

            if (bwlWallMesh == null)
            {
                bwlWallMesh = BwlMakeWall();
                var wm = new StandardMaterial3D { AlbedoColor = Colors.White, VertexColorUseAsAlbedo = true, Roughness = .95f, Metallic = 0f, CullMode = BaseMaterial3D.CullModeEnum.Disabled };
                bwlWallMat = wm;
            }
            var rng = new RandomNumberGenerator { Seed = 5106 };
            var wall = new List<Transform3D>();

            // 1. platform side: the wall carries on past both ends of Platform 1 (the old wall and the building stay as they are)
            try
            {
                var path = BwlWalk(e, b1, 240f, true); path.AddRange(BwlWalk(e, lo, 220f, false));
                foreach (var q in path)
                {
                    Basis bs = Basis.LookingAt(sm0 > 0f ? q.D : -q.D, Vector3.Up);
                    Vector3 org = q.P + bs.X * xb; org.Y = 0f;
                    if (!BwlClear(org + bs.X * .25f, 6.2f, near)) continue;
                    wall.Add(new Transform3D(bs, org));
                    BwlAddSpots(org, bs.X, bs.Z, 3.0f, rng, near);
                }
            }
            catch (System.Exception ex) { GD.PrintErr("Wall extension: " + ex.Message); }

            // 2. trees behind the old wall (up to the building) and behind the wings of the building (not in front of the porch and forecourt)
            try
            {
                float sEnd = Mathf.Min(b1, e.Length) - 5f;
                for (float s = Mathf.Max(lo, 0f) + 5f; s < sEnd; s += 10f)
                {
                    bool bld = s >= b0;
                    if (bld && Mathf.Abs(s - cs) < 70f) continue;
                    Vector3 d = e.DirAt(s); d.Y = 0f; if (d.LengthSquared() < 1e-6f) continue; d = d.Normalized();
                    Vector3 away = Right(d) * sm0; Vector3 org = e.PosAt(s) + away * xb; org.Y = 0f;
                    BwlAddSpots(org, away, d, bld ? 16.5f : 3.0f, rng, near);
                }
            }
            catch (System.Exception ex) { GD.PrintErr("Trees behind the building: " + ex.Message); }

            // 3. far side of the yard: a wall (and trees behind it) along the middle of the platforms, 11.5 m beyond the farthest yard track
            try
            {
                float fLo = Mathf.Max(0f, lo + 40f), fHi = Mathf.Min(e.Length, b1 - 40f), farL = 0f;
                Vector3 dc = e.DirAt(cs); dc.Y = 0f; dc = dc.Normalized(); Vector3 rc = Right(dc) * sm0;      // rc points away from the track on the platform side
                foreach (var ed in near)
                {
                    if (PfNo(ed.Id) == 0) continue;
                    for (float t = 0f; t <= ed.Length; t += 6f)
                    {
                        Vector3 q = ed.PosAt(t) - pc; q.Y = 0f;
                        float along = q.Dot(dc), lat = q.Dot(rc);
                        if (along < fLo - cs || along > fHi - cs || lat > 1f || lat < -95f) continue;
                        if (-lat > farL) farL = -lat;
                    }
                }
                if (farL > 8f && fHi - fLo > 30f)
                    for (float s = fLo + 5f; s < fHi - 4f; s += 10f)
                    {
                        Vector3 d = e.DirAt(s); d.Y = 0f; if (d.LengthSquared() < 1e-6f) continue; d = d.Normalized();
                        Basis bs = Basis.LookingAt(sm0 > 0f ? -d : d, Vector3.Up);                       // local +x points away from the yard, the front face looks at the tracks
                        Vector3 org = e.PosAt(s) + bs.X * (farL + 11.5f); org.Y = 0f;
                        if (!BwlClear(org + bs.X * .25f, 6f, near)) continue;
                        wall.Add(new Transform3D(bs, org));
                        BwlAddSpots(org, bs.X, bs.Z, 3.0f, rng, near);
                    }
            }
            catch (System.Exception ex) { GD.PrintErr("Far wall: " + ex.Message); }

            for (int c0 = 0; c0 < wall.Count; c0 += 20)
            {
                int cn = Mathf.Min(20, wall.Count - c0);
                var mm = MM(bwlWallMesh, bwlWallMat, cn, 700f, true);
                for (int i = 0; i < cn; i++) { mm.SetInstanceTransform(i, wall[c0 + i]); mm.SetInstanceColor(i, Colors.White); }
            }
            try { RefreshVisibilityAnchors(); } catch (System.Exception ex) { GD.PrintErr("Anchors: " + ex.Message); }
        }

        // Tree and shrub positions behind a wall piece: org = point on the wall's front face, baseOff = distance from the front face to the first row.
        void BwlAddSpots(Vector3 org, Vector3 away, Vector3 along, float baseOff, RandomNumberGenerator rng, List<TEdge> near)
        {
            Vector3 p1 = org + away * (baseOff + rng.RandfRange(0f, 3f)) + along * rng.RandfRange(-4f, 4f);
            if (BwlClear(p1, 9f, near)) bwlSpots.Add(new BwlSpot { P = p1, Kind = 0 });
            if (rng.Randf() < .55f)
            {
                Vector3 p2 = org + away * (baseOff + rng.RandfRange(6f, 10f)) + along * rng.RandfRange(-4f, 4f);
                if (BwlClear(p2, 9f, near)) bwlSpots.Add(new BwlSpot { P = p2, Kind = 0 });
            }
            if (baseOff < 5f && rng.Randf() < .35f)
            {
                Vector3 p3 = org + away * (baseOff - 1.7f + rng.RandfRange(0f, .6f)) + along * rng.RandfRange(-3f, 3f);
                if (BwlClear(p3, 9f, near)) bwlSpots.Add(new BwlSpot { P = p3, Kind = 1 });
            }
        }

        // ------------------------------------------------------------------ planting (needs the tree shapes of MainScenery2.cs)
        void BwlPlant()
        {
            if (bwlSpots.Count == 0) return;
            var rng = new RandomNumberGenerator { Seed = 5107 };
            int[] pick = { 0, 1, 2, 4, 5, 6, 7, 8, 0, 5, 6, 7, 4, 8 };
            int[] bpick = { 0, 1, 3, 5 };
            int kinds = ScTreeKinds + ScBushKinds;
            var cells = new Dictionary<long, List<ScInst>[]>();
            foreach (var sp in bwlSpots)
            {
                int idx; float sz;
                if (sp.Kind == 0)
                {
                    int v = rng.Randf() < .06f ? 3 : pick[rng.RandiRange(0, pick.Length - 1)];
                    if (v >= ScTreeKinds) v = 0;
                    idx = v; sz = rng.RandfRange(1.0f, 1.6f);
                }
                else
                {
                    int v = bpick[rng.RandiRange(0, bpick.Length - 1)];
                    if (v >= ScBushKinds) v = 0;
                    idx = ScTreeKinds + v; sz = rng.RandfRange(1.0f, 1.5f);
                }
                var basis = new Basis(Vector3.Up, rng.RandfRange(0f, Mathf.Tau)) * Basis.FromScale(Vector3.One * sz);
                Color col = ScTint(new Color(rng.RandfRange(.10f, .24f), rng.RandfRange(.30f, .46f), rng.RandfRange(.10f, .20f)));
                long ck = ScKey(sp.P.X, sp.P.Z, 450f);
                List<ScInst>[] cl; if (!cells.TryGetValue(ck, out cl)) { cl = ScLists(kinds); cells[ck] = cl; }
                cl[idx].Add(new ScInst { T = new Transform3D(basis, new Vector3(sp.P.X, 0f, sp.P.Z)), C = col });
            }
            foreach (var kv in cells)
                for (int k = 0; k < kinds; k++)
                {
                    if (kv.Value[k].Count == 0) continue;
                    if (k < ScTreeKinds) { if (scTree[k] != null) ScSpawn(scTree[k], scLeafMat, kv.Value[k], 650f, true); }
                    else { var bm = scBush[k - ScTreeKinds]; if (bm != null) ScSpawn(bm, scLeafMat, kv.Value[k], 400f, true); }
                }
            if (scLeafReg.Count > 0) { scLeafDone = false; ScRegisterLeaves(); }      // the new trees follow the season colours too
            RefreshVisibilityAnchors();
        }

        // ------------------------------------------------------------------ yard soil ribbon
        static Vector3 BwlV(Vector3 p, Vector3 r, float o) { return new Vector3(p.X + r.X * o, .035f, p.Z + r.Z * o); }

        static void BwlTri(SurfaceTool st, Vector3 a, float aa, Vector3 b, float ab, Vector3 c, float ac)
        {
            st.SetNormal(Vector3.Up); st.SetColor(new Color(aa, 0f, 0f, 1f)); st.AddVertex(a);
            st.SetNormal(Vector3.Up); st.SetColor(new Color(ab, 0f, 0f, 1f)); st.AddVertex(b);
            st.SetNormal(Vector3.Up); st.SetColor(new Color(ac, 0f, 0f, 1f)); st.AddVertex(c);
        }

        // 28 m wide strip along a run of track points: full soil across the middle 20 m, fading out over the last 4 m on each side.
        void BwlRibbon(List<Vector3> pts, List<Vector3> rts, Material mat)
        {
            if (pts.Count < 2) return;
            float[] off = { -14f, -10f, 10f, 14f }; float[] al = { 0f, 1f, 1f, 0f };
            var st = new SurfaceTool(); st.Begin(Mesh.PrimitiveType.Triangles);
            for (int i = 0; i + 1 < pts.Count; i++)
                for (int k = 0; k < 3; k++)
                {
                    Vector3 a = BwlV(pts[i], rts[i], off[k]), b = BwlV(pts[i], rts[i], off[k + 1]), c = BwlV(pts[i + 1], rts[i + 1], off[k + 1]), d = BwlV(pts[i + 1], rts[i + 1], off[k]);
                    BwlTri(st, a, al[k], b, al[k + 1], c, al[k + 1]);
                    BwlTri(st, a, al[k], c, al[k + 1], d, al[k]);
                }
            var mi = new MeshInstance3D { Mesh = st.Commit(), MaterialOverride = mat };
            AddChild(mi); Far(mi, 700f);
        }

        void BwlGround(List<TEdge> near, Vector3 pc)
        {
            var mat = new ShaderMaterial { Shader = new Shader { Code = BwlSoilShader } };
            const float step = 4f, radius = 900f; const int chunk = 30;
            foreach (var ed in near)
            {
                if (PfNo(ed.Id) == 0 || ed.Length < 8f) continue;       // the station tracks only: d0, u17 and the yard tracks A to H
                var pts = new List<Vector3>(); var rts = new List<Vector3>();
                int n = Mathf.Max(2, Mathf.CeilToInt(ed.Length / step));
                for (int i = 0; i <= n; i++)
                {
                    float s = Mathf.Min(ed.Length, i * (ed.Length / n));
                    Vector3 p = ed.PosAt(s); Vector3 d = ed.DirAt(s); d.Y = 0f;
                    float dx = p.X - pc.X, dz = p.Z - pc.Z;
                    if (dx * dx + dz * dz > radius * radius || d.LengthSquared() < 1e-6f)
                    {
                        BwlRibbon(pts, rts, mat); pts = new List<Vector3>(); rts = new List<Vector3>();
                        continue;
                    }
                    pts.Add(p); rts.Add(Right(d.Normalized()));
                    if (pts.Count > chunk)
                    {
                        BwlRibbon(pts, rts, mat);
                        Vector3 lp = pts[pts.Count - 1], lr = rts[rts.Count - 1];
                        pts = new List<Vector3> { lp }; rts = new List<Vector3> { lr };
                    }
                }
                BwlRibbon(pts, rts, mat);
            }
        }
    }
}
