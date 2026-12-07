using Godot;
using System.Collections.Generic;

namespace TNBCY
{
    // v5.109: a new yard ground for Secunderabad (up to 1.5 km), and rusted rails and concrete sleepers lying beside the tracks.
    // v5.111: the yard ground is much lighter. No black or dark colours any more: only mud and dirty granite / cement grey (from the reference photos).
    //  - Ground: a mixture of four materials, patch by patch (patches 10 to 40 m across, soft transitions):
    //      A  muddy gravel: light brown mud with grey granite chips,
    //      B  dirty cement grey dust with mud smears,
    //      C  grey crushed granite gravel (sharp stones, light and mid grey),
    //      D  dried light mud (brown, a little dusty).
    //    Everything is made in the shader from noise and cell patterns, so there is no tile pattern; far away it fades to the mean colour of each material (no shimmer).
    //    A final floor keeps every colour channel at 0.34 or more, so nothing in the yard can go dark or black.
    //  - Rusted rails (piles of 12 m rails on wooden bearers) and concrete sleeper stacks (with rusty fastening bolts) stand in empty gaps beside the tracks:
    //    about 26 + 26 within 1.5 km of Secunderabad and 14 + 14 at random places elsewhere on the route.
    //    A spot is used only when no track is closer than about 4 m, it is not on a platform, wall or the foot-over-bridge stairs, and not within 300 m of another station.
    // Every step is wrapped in try / catch, nothing is loaded from files.
    public partial class Main
    {
        struct BwlItem { public Transform3D T; public int Kind; }      // 0 big rail pile, 1 small rail pile, 2 big sleeper stack, 3 small sleeper stack

        readonly List<Vector3> bwlWallPts = new List<Vector3>();
        ArrayMesh[] bwlClutterMesh;

        const string BwlSoilShader = @"
shader_type spatial;
render_mode blend_mix, depth_draw_opaque, cull_disabled, diffuse_lambert, specular_disabled;
// yard soil v5.111 (light mud and dirty granite / cement grey, nothing dark)
varying vec3 wp;
void vertex() { wp = (MODEL_MATRIX * vec4(VERTEX, 1.0)).xyz; }
float h21(vec2 p) { return fract(sin(dot(p, vec2(127.1, 311.7))) * 43758.5453); }
vec2 h22(vec2 p) { return fract(sin(vec2(dot(p, vec2(127.1, 311.7)), dot(p, vec2(269.5, 183.3)))) * 43758.5453); }
float vn(vec2 p) {
    vec2 i = floor(p); vec2 f = fract(p); f = f * f * (3.0 - 2.0 * f);
    return mix(mix(h21(i), h21(i + vec2(1.0, 0.0)), f.x), mix(h21(i + vec2(0.0, 1.0)), h21(i + vec2(1.0, 1.0)), f.x), f.y);
}
vec2 vor(vec2 p) {
    vec2 i = floor(p); vec2 f = fract(p); float d1 = 8.0; float id = 0.0;
    for (int y = -1; y <= 1; y++) {
        for (int x = -1; x <= 1; x++) {
            vec2 g = vec2(float(x), float(y));
            vec2 o = h22(i + g);
            float d = length(g + o - f);
            if (d < d1) { d1 = d; id = h21(i + g + vec2(7.0, 3.0)); }
        }
    }
    return vec2(d1, id);
}
vec3 matD(vec2 p, float fd) {
    vec3 mean = vec3(0.55, 0.46, 0.35);
    if (fd > 0.999) return mean;
    vec3 c = mix(vec3(0.49, 0.40, 0.30), vec3(0.64, 0.54, 0.42), vn(p * 6.0));
    vec2 v = vor(p * 18.0);
    c *= mix(0.92, 1.10, (1.0 - smoothstep(0.12, 0.55, v.x)) * v.y);
    c *= 0.95 + 0.10 * h21(floor(p * 90.0));
    return mix(c, mean, fd);
}
vec3 matA(vec2 p, float fd) {
    vec3 mean = vec3(0.54, 0.49, 0.42);
    if (fd > 0.999) return mean;
    vec3 c = mix(vec3(0.52, 0.42, 0.32), vec3(0.62, 0.52, 0.40), vn(p * 5.0));
    vec2 v = vor(p * 30.0);
    float s = (1.0 - smoothstep(0.16, 0.30, v.x)) * step(0.35, v.y);
    float g = 0.46 + 0.26 * v.y;
    vec3 stone = vec3(g * 1.00, g * 0.98, g * 0.94);
    c = mix(c, stone, s);
    c *= 0.95 + 0.10 * h21(floor(p * 70.0));
    return mix(c, mean, fd);
}
vec3 matC(vec2 p, float fd) {
    vec3 mean = vec3(0.54, 0.53, 0.51);
    if (fd > 0.999) return mean;
    vec2 v = vor(p * 26.0);
    float g = 0.42 + 0.30 * v.y;
    vec3 c = vec3(g * 1.00, g * 0.99, g * 0.96) * (1.12 - 0.28 * v.x);
    return mix(c, mean, fd);
}
vec3 matB(vec2 p, float fd) {
    vec3 mean = vec3(0.58, 0.55, 0.50);
    if (fd > 0.999) return mean;
    vec2 v = vor(p * 20.0);
    vec3 c = vec3(0.60, 0.58, 0.54);
    if (v.y > 0.45) c = vec3(0.68, 0.65, 0.60);
    if (v.y > 0.75) c = vec3(0.54, 0.51, 0.47);
    if (v.y > 0.90) c = vec3(0.62, 0.55, 0.46);
    float sm = smoothstep(0.50, 0.70, vn(p * 0.8 + vec2(4.0, 8.0)));
    c = mix(c, vec3(0.52, 0.43, 0.33) * (0.92 + 0.16 * v.y), sm * 0.8);
    c *= 1.06 - 0.16 * v.x;
    return mix(c, mean, fd);
}
void fragment() {
    vec2 p = wp.xz;
    float fd = smoothstep(30.0, 120.0, length(VERTEX));
    float t = vn(p * 0.03) * 0.55 + vn(p * 0.09 + vec2(3.1, 5.7)) * 0.35 + vn(p * 0.35 + vec2(9.7, 1.3)) * 0.10;
    float wD = 1.0 - smoothstep(0.34, 0.42, t);
    float wA = smoothstep(0.34, 0.42, t) * (1.0 - smoothstep(0.44, 0.52, t));
    float wC = smoothstep(0.44, 0.52, t) * (1.0 - smoothstep(0.54, 0.62, t));
    float wB = smoothstep(0.54, 0.62, t);
    vec3 col = vec3(0.0); float ws = 0.0;
    if (wD > 0.01) { col += wD * matD(p, fd); ws += wD; }
    if (wA > 0.01) { col += wA * matA(p, fd); ws += wA; }
    if (wC > 0.01) { col += wC * matC(p, fd); ws += wC; }
    if (wB > 0.01) { col += wB * matB(p, fd); ws += wB; }
    col /= max(ws, 0.001);
    col = max(col, vec3(0.34));
    ALBEDO = pow(col, vec3(2.2));
    ROUGHNESS = 1.0;
    ALPHA = smoothstep(0.0, 1.0, clamp(COLOR.r, 0.0, 1.0));
}";

        // ------------------------------------------------------------------ meshes
        static ArrayMesh BwlMakeRails(int layers, int nBase, int seed)
        {
            return BuildMesh(sf =>
            {
                var rng = new RandomNumberGenerator { Seed = (ulong)seed };
                Color[] rust = { new Color(.45f, .22f, .10f), new Color(.38f, .18f, .08f), new Color(.52f, .27f, .12f), new Color(.30f, .15f, .08f), new Color(.42f, .25f, .14f) };
                Color wood = new Color(.34f, .26f, .18f);
                float w = nBase * .165f;
                float[] bz = { -4f, 0f, 4f };
                foreach (float zc in bz) SbmBox(sf, -w * .5f - .15f, w * .5f + .15f, 0f, .12f, zc - .08f, zc + .08f, wood);       // wooden bearers
                for (int k = 0; k < layers; k++)
                {
                    int n = nBase - k; if (n < 1) break;
                    float y0 = .12f + k * .176f;
                    for (int i = 0; i < n; i++)
                    {
                        float x = (i - (n - 1) * .5f) * .165f, zo = rng.RandfRange(-.8f, .8f), za = -6f + zo, zz = 6f + zo;
                        Color c = rust[rng.RandiRange(0, rust.Length - 1)];
                        Color dk = new Color(c.R * .82f, c.G * .82f, c.B * .82f);
                        SbmBox(sf, x - .075f, x + .075f, y0, y0 + .03f, za, zz, dk);                                       // foot
                        SbmBox(sf, x - .009f, x + .009f, y0 + .03f, y0 + .11f, za, zz, c);                                 // web
                        SbmBox(sf, x - .035f, x + .035f, y0 + .11f, y0 + .176f, za, zz, new Color(Mathf.Min(1f, c.R * 1.12f), c.G * 1.05f, c.B));   // head
                    }
                }
            });
        }

        static ArrayMesh BwlMakeSleepers(int layers, int n, int seed)
        {
            return BuildMesh(sf =>
            {
                var rng = new RandomNumberGenerator { Seed = (ulong)seed };
                Color wood = new Color(.34f, .26f, .18f), rustC = new Color(.55f, .28f, .10f);
                float depth = n * .285f;
                float[] battenX = { -.9f, .9f }, boltX = { -.55f, .55f };
                for (int k = 0; k < layers; k++)
                {
                    float yb = k * .26f;
                    foreach (float bx in battenX) SbmBox(sf, bx - .06f, bx + .06f, yb, yb + .06f, -depth * .5f - .04f, depth * .5f + .04f, wood);     // wooden battens
                    for (int i = 0; i < n; i++)
                    {
                        float zc = (i - (n - 1) * .5f) * .285f, xo = rng.RandfRange(-.03f, .03f), g = rng.RandfRange(.60f, .72f);
                        Color c = new Color(g, g * .985f, g * .95f);
                        SbmBox(sf, -1.3f + xo, 1.3f + xo, yb + .06f, yb + .26f, zc - .125f, zc + .125f, c);                                           // concrete sleeper
                        if (k == layers - 1)
                            foreach (float bt in boltX) SbmBox(sf, bt + xo - .035f, bt + xo + .035f, yb + .26f, yb + .31f, zc - .035f, zc + .035f, rustC);   // rusty fastening bolts
                    }
                }
            });
        }

        // ------------------------------------------------------------------ placement
        // Sample points of every track (3 m apart) in 12 m cells, for the "is any track close" test.
        Dictionary<long, List<Vector3>> BwlTrackGrid()
        {
            var g = new Dictionary<long, List<Vector3>>();
            foreach (var ed in sc.Graph.Edges.Values)
            {
                if (ed == null || ed.Length < 1f) continue;
                if (ed.Id != null && ed.Id.StartsWith("r~", System.StringComparison.Ordinal)) continue;
                for (float s = 0f; s <= ed.Length; s += 3f)
                {
                    Vector3 p = ed.PosAt(s); long k = ScKey(p.X, p.Z, 12f);
                    List<Vector3> l; if (!g.TryGetValue(k, out l)) { l = new List<Vector3>(); g[k] = l; }
                    l.Add(p);
                }
            }
            return g;
        }

        static bool BwlGridClear(Dictionary<long, List<Vector3>> g, Vector3 p, float minD)
        {
            int cx = Mathf.FloorToInt(p.X / 12f), cz = Mathf.FloorToInt(p.Z / 12f); float m2 = minD * minD;
            for (int dx = -1; dx <= 1; dx++)
                for (int dz = -1; dz <= 1; dz++)
                {
                    List<Vector3> l; if (!g.TryGetValue(ScKeyI(cx + dx, cz + dz), out l)) continue;
                    foreach (var q in l) { float ex = q.X - p.X, ez = q.Z - p.Z; if (ex * ex + ez * ez < m2) return false; }
                }
            return true;
        }

        void BwlClutterGroup(bool nearGroup, List<TEdge> pool, int nRails, int nSleep, Vector3 pc, Dictionary<long, List<Vector3>> grid, List<Vector3> stn,
            RandomNumberGenerator rng, List<BwlItem> items, List<Vector3> placed)
        {
            if (pool.Count == 0) return;
            int want = nRails + nSleep, made = 0;
            for (int tries = 0; tries < 4000 && made < want; tries++)
            {
                bool rails = made < nRails;
                var e = pool[rng.RandiRange(0, pool.Count - 1)]; if (e.Length < 30f) continue;
                float s = rng.RandfRange(10f, e.Length - 10f);
                Vector3 d = e.DirAt(s); d.Y = 0f; if (d.LengthSquared() < 1e-6f) continue; d = d.Normalized();
                float side = rng.Randf() < .5f ? -1f : 1f, off = rails ? rng.RandfRange(5.6f, 8.2f) : rng.RandfRange(5.4f, 7.6f);
                Vector3 p = e.PosAt(s) + Right(d) * side * off; p.Y = 0f;
                float dx = p.X - pc.X, dz = p.Z - pc.Z, dpc = Mathf.Sqrt(dx * dx + dz * dz);
                if (nearGroup ? dpc > 1500f : dpc < 1500f) continue;
                if (!nearGroup)
                {
                    bool nearStn = false;
                    foreach (var q in stn) { float ex = q.X - p.X, ez = q.Z - p.Z; if (ex * ex + ez * ez < 300f * 300f) { nearStn = true; break; } }
                    if (nearStn) continue;
                }
                float half = rails ? 5.8f : 1.4f, md = rails ? 4.3f : 4.0f;
                if (!BwlGridClear(grid, p, md) || !BwlGridClear(grid, p + d * half, md) || !BwlGridClear(grid, p - d * half, md)) continue;
                bool bad = false;
                foreach (var f in fxPlat) { float ex = f.X - p.X, ez = f.Z - p.Z; if (ex * ex + ez * ez < 81f) { bad = true; break; } }          // platforms
                if (bad) continue;
                foreach (var w in bwlWallPts) { float ex = w.X - p.X, ez = w.Z - p.Z; if (ex * ex + ez * ez < 81f) { bad = true; break; } }       // walls
                if (bad) continue;
                foreach (var o in placed) { float ex = o.X - p.X, ez = o.Z - p.Z; if (ex * ex + ez * ez < 144f) { bad = true; break; } }
                if (bad || PfFobZone(p)) continue;
                Basis bs = Basis.LookingAt(d, Vector3.Up);
                bs = new Basis(Vector3.Up, rng.RandfRange(-.12f, .12f)) * bs;
                if (!rails && rng.Randf() < .5f) bs = new Basis(Vector3.Up, Mathf.Pi * .5f) * bs;
                int kind = rails ? (rng.Randf() < .6f ? 0 : 1) : (rng.Randf() < .6f ? 2 : 3);
                items.Add(new BwlItem { T = new Transform3D(bs, p), Kind = kind }); placed.Add(p); made++;
            }
        }

        void BwlPlaceClutter(Vector3 pc)
        {
            if (bwlClutterMesh == null)
                bwlClutterMesh = new ArrayMesh[] { BwlMakeRails(4, 7, 11), BwlMakeRails(3, 4, 12), BwlMakeSleepers(6, 8, 13), BwlMakeSleepers(3, 6, 14) };
            if (bwlWallMat == null)
                bwlWallMat = new StandardMaterial3D { AlbedoColor = Colors.White, VertexColorUseAsAlbedo = true, Roughness = .95f, Metallic = 0f, CullMode = BaseMaterial3D.CullModeEnum.Disabled };
            var grid = BwlTrackGrid();
            var nearPool = BwlNearEdges(pc, 1500f); var allPool = new List<TEdge>();
            foreach (var ed in sc.Graph.Edges.Values)
                if (ed != null && ed.Length > 30f && !(ed.Id != null && ed.Id.StartsWith("r~", System.StringComparison.Ordinal))) allPool.Add(ed);
            var stn = new List<Vector3>();
            foreach (var st in sc.Graph.Stations)
                if (st != null && st.Edge != null && !st.Edge.Virtual) { Vector3 q = st.Edge.PosAt(Mathf.Clamp(st.Offset, 0f, st.Edge.Length)); q.Y = 0f; stn.Add(q); }
            var rng = new RandomNumberGenerator { Seed = 5109 };
            var items = new List<BwlItem>(); var placed = new List<Vector3>();
            BwlClutterGroup(true, nearPool, 26, 26, pc, grid, stn, rng, items, placed);
            BwlClutterGroup(false, allPool, 14, 14, pc, grid, stn, rng, items, placed);

            var cells = new Dictionary<long, List<Transform3D>[]>();
            foreach (var it in items)
            {
                long ck = ScKey(it.T.Origin.X, it.T.Origin.Z, 450f);
                List<Transform3D>[] cl;
                if (!cells.TryGetValue(ck, out cl)) { cl = new List<Transform3D>[4]; for (int k = 0; k < 4; k++) cl[k] = new List<Transform3D>(); cells[ck] = cl; }
                cl[it.Kind].Add(it.T);
            }
            foreach (var kv in cells)
                for (int k = 0; k < 4; k++)
                {
                    var l = kv.Value[k]; if (l.Count == 0) continue;
                    var mm = MM(bwlClutterMesh[k], bwlWallMat, l.Count, 450f, true);
                    for (int i = 0; i < l.Count; i++) { mm.SetInstanceTransform(i, l[i]); mm.SetInstanceColor(i, Colors.White); }
                }
            RefreshVisibilityAnchors();
        }
    }
}
