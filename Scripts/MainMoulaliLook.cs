using Godot;
using System.Collections.Generic;

namespace TNBCY
{
    // v5.152: the Moula Ali look.
    //  - weathered cement (rain streaks, damp stains, moss and grass) on the platform walls, the sheds and the water tank,
    //  - an old water tank with rain stains, green growth under the rim and grass tufts on it,
    //  - two foot over bridges between platform 1 and platform 2, each with a gabled roof and real steps (treads, risers, side walls, hand rails, a stair roof).
    //  - v5.155: the stair flights are solid now: thick parapet walls with a cap, a centre hand rail, three portal frames under the slab and a roof on posts
    //    that stand outside the parapet (the old thin low side walls and the lone dark posts looked like loose strips on the platform).
    // Everything is built once from MlyBuild (MainMoulali.cs), inside try / catch there.
    public partial class Main
    {
        const string MlyWeatherShader = @"
shader_type spatial;
render_mode diffuse_lambert, specular_disabled;
uniform vec4 base_col : source_color = vec4(.6, .59, .56, 1.0);
uniform float moss_h = 1.2;
uniform float top_y = -1000.0;
uniform float streak_amt = 0.6;
uniform float dirty_amt = 0.5;
varying vec3 wp;
varying vec3 wn;
void vertex() { wp = (MODEL_MATRIX * vec4(VERTEX, 1.0)).xyz; wn = normalize((MODEL_MATRIX * vec4(NORMAL, 0.0)).xyz); }
float hs(vec2 p) { vec3 p3 = fract(vec3(p.xyx) * 0.1031); p3 += dot(p3, p3.yzx + 33.33); return fract((p3.x + p3.y) * p3.z); }
float vn(vec2 p) { vec2 i = floor(p); vec2 f = fract(p); f = f * f * (3.0 - 2.0 * f);
    return mix(mix(hs(i), hs(i + vec2(1.0, 0.0)), f.x), mix(hs(i + vec2(0.0, 1.0)), hs(i + vec2(1.0, 1.0)), f.x), f.y); }
void fragment() {
    bool top = wn.y > 0.7;
    vec2 q = wp.xz - vec2(-245.0, -7350.0);      // near the origin, so the noise stays clean at long distances
    float u = top ? q.x : dot(q, vec2(-wn.z, wn.x));
    float v = top ? q.y : wp.y;
    float y = wp.y;
    float n2 = vn(vec2(u * 4.0, v * 4.0));
    vec3 c = base_col.rgb * (0.88 + 0.22 * n2);
    // rain streaks run down from the top
    float st = vn(vec2(u * 3.0, v * 0.15)) * 0.55 + vn(vec2(u * 11.0, v * 0.35)) * 0.45;
    float streak = smoothstep(0.52, 0.8, st) * streak_amt * (0.55 + 0.45 * clamp(y / 5.0, 0.0, 1.0));
    c = mix(c, c * vec3(0.50, 0.48, 0.44), streak);
    // dirty blotches
    float blot = smoothstep(0.55, 0.9, vn(vec2(u * 0.6, v * 0.6))) * dirty_amt;
    c = mix(c, c * vec3(0.62, 0.60, 0.52), blot);
    // damp at the foot
    float dh = moss_h * 1.6 * (0.6 + 0.8 * vn(vec2(u * 0.7, 0.5)));
    float damp = 1.0 - smoothstep(0.0, dh, y);
    c = mix(c, c * vec3(0.55, 0.56, 0.50), damp * 0.6);
    // moss and algae growing from the ground
    float mh = moss_h * (0.5 + 0.9 * vn(vec2(u * 1.3, 3.7)));
    float moss = (1.0 - smoothstep(mh * 0.5, mh, y)) * smoothstep(0.30, 0.55, vn(vec2(u * 5.0, y * 5.0)));
    vec3 green = vec3(0.16, 0.30, 0.10) * (0.7 + 0.6 * vn(vec2(u * 9.0, y * 9.0)));
    c = mix(c, green, clamp(moss, 0.0, 1.0) * 0.9);
    // green and black growth running down from a rim (the tank)
    if (top_y > -999.0) {
        float dd = top_y - y;
        float g = (1.0 - smoothstep(0.0, 1.8 * (0.4 + vn(vec2(u * 1.1, 9.1))), dd)) * step(-0.05, dd);
        g *= smoothstep(0.25, 0.5, vn(vec2(u * 6.0, y * 1.5)));
        c = mix(c, vec3(0.12, 0.20, 0.09) * (0.7 + 0.5 * n2), clamp(g, 0.0, 1.0) * 0.85);
    }
    // flat tops: patches of moss
    if (top) c = mix(c, green * 1.15, smoothstep(0.40, 0.70, vn(vec2(u * 0.8, v * 0.8))) * 0.75);
    ALBEDO = c;
    ROUGHNESS = 0.95;
}";
        static Shader mlyShader;

        ShaderMaterial MlyWeather(Color baseC, float mossH, float topY = -1000f, float streak = .6f, float dirty = .5f)
        {
            if (mlyShader == null) mlyShader = new Shader { Code = MlyWeatherShader };
            var m = new ShaderMaterial { Shader = mlyShader };
            m.SetShaderParameter("base_col", baseC);
            m.SetShaderParameter("moss_h", mossH);
            m.SetShaderParameter("top_y", topY);
            m.SetShaderParameter("streak_amt", streak);
            m.SetShaderParameter("dirty_amt", dirty);
            return m;
        }

        void MlyBoxM(Vector3 c, Vector3 size, Material m, float vis = 1000f)
        {
            var mi = Box(this, c, Basis.Identity, size, m);
            mi.VisibilityRangeEnd = vis;
        }

        // one box with any orientation, added to a vertex-coloured mesh (b must be orthonormal and right-handed)
        static void MlyFace(SurfaceTool st, Vector3 c, Vector3 u, Vector3 v, Vector3 n)
        {
            Vector3 a = c - u - v, b = c + u - v, cc = c + u + v, d = c - u + v;
            if ((b - a).Cross(cc - a).Dot(n) > 0f) { var t = b; b = d; d = t; }
            st.SetNormal(n);
            st.AddVertex(a); st.AddVertex(b); st.AddVertex(cc);
            st.AddVertex(a); st.AddVertex(cc); st.AddVertex(d);
        }

        static void MlyAddBox(SurfaceTool st, Vector3 c, Vector3 size, Basis b, Color col)
        {
            Vector3 hx = b.X * (size.X * .5f), hy = b.Y * (size.Y * .5f), hz = b.Z * (size.Z * .5f);
            st.SetColor(col);
            MlyFace(st, c + hx, hy, hz, b.X.Normalized()); MlyFace(st, c - hx, hy, hz, -b.X.Normalized());
            MlyFace(st, c + hy, hx, hz, b.Y.Normalized()); MlyFace(st, c - hy, hx, hz, -b.Y.Normalized());
            MlyFace(st, c + hz, hx, hy, b.Z.Normalized()); MlyFace(st, c - hz, hx, hy, -b.Z.Normalized());
        }

        static void MlyAddBox(SurfaceTool st, Vector3 c, Vector3 size, Color col) { MlyAddBox(st, c, size, Basis.Identity, col); }

        static SurfaceTool MlyStart() { var st = new SurfaceTool(); st.Begin(Mesh.PrimitiveType.Triangles); return st; }

        void MlyCommit(SurfaceTool st, Material m, float vis = 1000f)
        {
            var mi = new MeshInstance3D { Mesh = st.Commit(), MaterialOverride = m };
            AddChild(mi); mi.VisibilityRangeEnd = vis; AnchorVisibility(mi);
        }

        static StandardMaterial3D MlyVcMat() { return new StandardMaterial3D { VertexColorUseAsAlbedo = true, Roughness = .95f }; }

        // a small clump of grass blades (a few thin tilted boxes), standing at p
        static void MlyTuft(SurfaceTool st, System.Random r, Vector3 p, float sc)
        {
            int n = 5 + r.Next(4);
            for (int i = 0; i < n; i++)
            {
                float hgt = sc * (.25f + .35f * (float)r.NextDouble());
                float ax = ((float)r.NextDouble() - .5f) * .9f, az = ((float)r.NextDouble() - .5f) * .9f;
                var b = new Basis(Vector3.Right, ax) * new Basis(Vector3.Back, az);
                float g = .55f + .45f * (float)r.NextDouble();
                Color col = r.NextDouble() < .22 ? new Color(.52f * g, .48f * g, .22f * g) : new Color(.18f * g, .38f * g, .10f * g);
                Vector3 off = new Vector3(((float)r.NextDouble() - .5f) * .35f * sc, 0f, ((float)r.NextDouble() - .5f) * .35f * sc);
                MlyAddBox(st, p + off + b.Y * (hgt * .5f), new Vector3(.05f * sc + .03f, hgt, .05f * sc + .03f), b, col);
            }
        }

        // ------------------------------------------------------------------------------------------------ platform walls
        void MlyWalls()
        {
            float wz0 = MlyZ0 + 150f, wz1 = MlyZ1 - 120f, len = wz0 - wz1, cz = (wz0 + wz1) * .5f;
            MlyWall(-268.5f, 3.0f, wz0, wz1, cz, len, 1f, 11);      // behind platform 1 (west): the platform lies east of it
            MlyWall(-221.2f, 3.6f, wz0, wz1, cz, len, -1f, 23);     // behind platform 2 (east): the platform lies west of it
        }

        // SCENERY_RULES.txt: cut into small groups with a visibility range (walls 700 m, tufts 250 m)
        void MlyWall(float x, float h, float wz0, float wz1, float cz, float len, float face, int seed)
        {
            var wm = MlyWeather(MlyCement, 1.4f, -1000f, .75f, .6f);
            var cm = MlyWeather(new Color(.66f, .65f, .62f), .3f, -1000f, .4f, .8f);
            var rnd = new System.Random(seed);
            const float Chunk = 100f;
            int nCh = Mathf.CeilToInt(len / Chunk);
            for (int ci = 0; ci < nCh; ci++)
            {
                float za = wz0 - ci * Chunk, zb = Mathf.Max(wz1, za - Chunk), cl = za - zb, zc = (za + zb) * .5f;
                MlyBoxM(new Vector3(x, h * .5f, zc), new Vector3(.3f, h, cl), wm, 700f);                                  // the wall
                MlyBoxM(new Vector3(x, h + .09f, zc), new Vector3(.62f, .18f, cl), cm, 700f);                             // coping on top
                var st = MlyStart();
                for (float z = zb + 3f; z < za - 2f; z += 6f)                                                              // a pilaster every 6 m, on the platform side
                    MlyAddBox(st, new Vector3(x + face * .2f, (h + .1f) * .5f, z), new Vector3(.4f, h + .1f, .55f), new Color(.6f, .59f, .56f));
                MlyCommit(st, wm, 700f);
                var gt = MlyStart();                                                                                       // grass at the foot of the wall
                for (float z = zb + 1f; z < za - 1f; z += 3.2f)
                    if (rnd.NextDouble() < .7) MlyTuft(gt, rnd, new Vector3(x + face * (.3f + .5f * (float)rnd.NextDouble()), 0f, z + (float)rnd.NextDouble() * 2f), .9f + (float)rnd.NextDouble() * .8f);
                for (float z = zb + 5f; z < za - 1f; z += 14f)                                                              // some grass growing out along the top of the wall
                    MlyTuft(gt, rnd, new Vector3(x + ((float)rnd.NextDouble() - .5f) * .3f, h + .18f, z), .7f);
                MlyCommit(gt, MlyVcMat(), 250f);
            }
        }

        // ------------------------------------------------------------------------------------------------ water tank
        void MlyTank()
        {
            float x = -262f, z = -7735f;
            var rnd = new System.Random(5);
            var legM = MlyWeather(new Color(.40f, .27f, .20f), 3.2f, -1000f, .5f, .8f);          // old rusty legs, green at the foot
            var slabM = MlyWeather(new Color(.58f, .56f, .52f), .4f, 9.4f, .8f, .8f);
            var bodyM = MlyWeather(new Color(.62f, .63f, .62f), 9.8f, 14.4f, .95f, .85f);        // tank wall: dark rain streaks, green under the rim
            var capM = MlyWeather(new Color(.45f, .47f, .46f), .5f, -1000f, .5f, .9f);
            foreach (float dx in new[] { -2.6f, 2.6f })
                foreach (float dz in new[] { -2.6f, 2.6f })
                    MlyBoxM(new Vector3(x + dx, 4.5f, z + dz), new Vector3(.45f, 9f, .45f), legM);
            // cross bracing between the legs
            MlyBoxM(new Vector3(x, 3.2f, z - 2.6f), new Vector3(5.2f, .12f, .12f), legM); MlyBoxM(new Vector3(x, 3.2f, z + 2.6f), new Vector3(5.2f, .12f, .12f), legM);
            MlyBoxM(new Vector3(x - 2.6f, 6.2f, z), new Vector3(.12f, .12f, 5.2f), legM); MlyBoxM(new Vector3(x + 2.6f, 6.2f, z), new Vector3(.12f, .12f, 5.2f), legM);
            MlyBoxM(new Vector3(x, 9.2f, z), new Vector3(6.6f, .45f, 6.6f), slabM);
            var body = new MeshInstance3D { Mesh = new CylinderMesh { TopRadius = 3.2f, BottomRadius = 3.2f, Height = 5f, RadialSegments = 32 }, MaterialOverride = bodyM };
            AddChild(body); body.Position = new Vector3(x, 11.9f, z); body.VisibilityRangeEnd = 2000f;
            var cap = new MeshInstance3D { Mesh = new CylinderMesh { TopRadius = 0.1f, BottomRadius = 3.4f, Height = 1.2f, RadialSegments = 32 }, MaterialOverride = capM };
            AddChild(cap); cap.Position = new Vector3(x, 15.0f, z); cap.VisibilityRangeEnd = 2000f;
            var ring = new MeshInstance3D { Mesh = new CylinderMesh { TopRadius = 3.35f, BottomRadius = 3.35f, Height = .25f, RadialSegments = 32 }, MaterialOverride = slabM };    // rim band
            AddChild(ring); ring.Position = new Vector3(x, 14.45f, z); ring.VisibilityRangeEnd = 2000f;
            MlyBoxM(new Vector3(x + 3.55f, 5.5f, z), new Vector3(.12f, 11f, .8f), legM);                    // ladder
            for (float ly = 1f; ly < 11f; ly += .45f) MlyBoxM(new Vector3(x + 3.62f, ly, z), new Vector3(.1f, .06f, .8f), legM);
            // grass: at the feet of the legs, on the slab edge and on the rim of the tank cap
            var gt = MlyStart();
            foreach (float dx in new[] { -2.6f, 2.6f })
                foreach (float dz in new[] { -2.6f, 2.6f })
                    for (int i = 0; i < 4; i++) MlyTuft(gt, rnd, new Vector3(x + dx + ((float)rnd.NextDouble() - .5f) * 1.4f, 0f, z + dz + ((float)rnd.NextDouble() - .5f) * 1.4f), 1.4f);
            for (int i = 0; i < 12; i++)
            {
                float a = i * Mathf.Pi * 2f / 12f + (float)rnd.NextDouble() * .3f;
                MlyTuft(gt, rnd, new Vector3(x + Mathf.Cos(a) * 3.2f, 14.55f, z + Mathf.Sin(a) * 3.2f), .9f);          // on the rim band
            }
            for (int i = 0; i < 8; i++)
                MlyTuft(gt, rnd, new Vector3(x + ((float)rnd.NextDouble() - .5f) * 6.2f, 9.43f, z + ((float)rnd.NextDouble() - .5f) * 6.2f), .8f);   // on the slab under the tank
            MlyCommit(gt, MlyVcMat(), 400f);
        }

        // ------------------------------------------------------------------------------------------------ foot over bridges
        void MlyFootbridge()
        {
            float zMid = (MlyZ0 + MlyZ1) * .5f;
            MlyBridge(zMid, 3);              // the old one, now with real steps
            MlyBridge(zMid + 170f, 7);       // the new one, towards Secunderabad
        }

        void MlyBridge(float zf, int seed)
        {
            float xW = -261.5f, xE = -228.2f, deckY = 6.6f, platTop = 1.44f;
            float cx = (xW + xE) * .5f, span = xE - xW + 3.6f;
            var rnd = new System.Random(seed);
            Color conc = new Color(.58f, .57f, .54f), concDk = new Color(.48f, .47f, .44f), steel = new Color(.27f, .29f, .31f), rust = new Color(.38f, .26f, .20f);
            Color roofC = new Color(.22f, .36f, .54f), ribC = new Color(.16f, .26f, .40f), rail = new Color(.62f, .60f, .20f), moss = new Color(.28f, .36f, .20f);
            var st = MlyStart();
            // deck, girders under it, columns and cross beams
            MlyAddBox(st, new Vector3(cx, deckY, zf), new Vector3(span, .35f, 3.2f), conc);
            foreach (float dz in new[] { -1.2f, 1.2f }) MlyAddBox(st, new Vector3(cx, deckY - .42f, zf + dz), new Vector3(span, .5f, .16f), steel);
            for (float x = xW - 1.5f; x <= xE + 1.6f; x += 3f) MlyAddBox(st, new Vector3(x, deckY - .42f, zf), new Vector3(.12f, .4f, 2.6f), steel);
            foreach (float px in new[] { xW, xE })
                foreach (float dz in new[] { -1.3f, 1.3f })
                {
                    MlyAddBox(st, new Vector3(px, deckY * .5f, zf + dz), new Vector3(.55f, deckY, .55f), conc);
                    MlyAddBox(st, new Vector3(px, .5f, zf + dz), new Vector3(.75f, 1.0f, .75f), concDk);      // footing
                    MlyAddBox(st, new Vector3(px, 1.2f, zf + dz), new Vector3(.58f, 1.6f, .58f), moss);       // damp, green foot of the column
                }
            // side rails of the bridge: low panel, mid rail, top rail and posts
            foreach (float dz in new[] { -1.55f, 1.55f })
            {
                MlyAddBox(st, new Vector3(cx, deckY + .45f, zf + dz), new Vector3(span, .55f, .06f), steel);
                MlyAddBox(st, new Vector3(cx, deckY + .82f, zf + dz), new Vector3(span, .05f, .06f), rail);
                MlyAddBox(st, new Vector3(cx, deckY + 1.1f, zf + dz), new Vector3(span, .07f, .09f), rail);
                for (float x = xW - 1.7f; x <= xE + 1.8f; x += 1.5f) MlyAddBox(st, new Vector3(x, deckY + .65f, zf + dz), new Vector3(.07f, 1.0f, .07f), rail);
            }
            // gabled roof of corrugated sheets on steel trusses
            float half = 2.5f, rise = .9f, ang = Mathf.Atan2(rise, half), L = Mathf.Sqrt(half * half + rise * rise), roofSpan = span + 1.2f;
            float eaveY = deckY + 3.0f, ridgeY = eaveY + rise;
            foreach (float sg in new[] { 1f, -1f })
            {
                Basis b = new Basis(Vector3.Right, sg * ang);
                Vector3 mid = new Vector3(cx, (eaveY + ridgeY) * .5f + .04f, zf + sg * half * .5f);
                MlyAddBox(st, mid, new Vector3(roofSpan, .05f, L), b, roofC);
                for (float x = cx - roofSpan * .5f + .3f; x < cx + roofSpan * .5f; x += .6f)                  // corrugation ribs
                    MlyAddBox(st, mid + b.Y * .045f, new Vector3(.07f, .05f, L), b, ribC);
                for (float x = xW - 1.5f; x <= xE + 1.6f; x += 4.5f)                                          // rafters under the sheets
                    MlyAddBox(st, mid - b.Y * .07f, new Vector3(.1f, .1f, L), b, steel);
            }
            MlyAddBox(st, new Vector3(cx, ridgeY + .09f, zf), new Vector3(roofSpan, .1f, .3f), ribC);          // ridge cap
            for (float x = xW - 1.5f; x <= xE + 1.6f; x += 4.5f)
                foreach (float dz in new[] { -1.7f, 1.7f })
                {
                    float roofAt = ridgeY - rise * (Mathf.Abs(dz) / half), hh = roofAt - .1f - (deckY + .175f);
                    MlyAddBox(st, new Vector3(x, deckY + .175f + hh * .5f, zf + dz), new Vector3(.13f, hh, .13f), steel);     // roof posts
                }
            // two flights of real steps from each column pair down to the platform
            foreach (float px in new[] { xW, xE })
                foreach (float sg in new[] { 1f, -1f })
                    MlyStairs(st, rnd, px, zf, sg, deckY, platTop, conc, concDk, steel, rail, roofC, moss);
            MlyCommit(st, MlyVcMat());
        }

        // one flight (v5.155): treads and risers, a sloping slab under them, three portal frames, solid parapet walls with a cap and newel posts,
        // a centre hand rail, and a roof over the stairs on posts that stand outside the parapet
        void MlyStairs(SurfaceTool st, System.Random rnd, float px, float zf, float sg, float deckY, float platTop, Color conc, Color concDk, Color steel, Color rail, Color roofC, Color moss)
        {
            const int N = 30; const float tread = .30f, W = 2.4f;
            float deckTop = deckY + .175f;                                                  // the top step meets the deck surface
            float dh = deckTop - platTop, rise = dh / N, run = N * tread, z0 = zf + sg * 1.6f;      // z0: where the flight leaves the deck
            float phi = Mathf.Atan2(dh, run), cp = Mathf.Cos(phi), sp = Mathf.Sin(phi), Ls = Mathf.Sqrt(run * run + dh * dh);
            Basis b = new Basis(Vector3.Right, sg * phi);                                   // z axis along the slope
            Vector3 n = new Vector3(0f, cp, sg * sp);                                       // normal of the slope, pointing up
            Vector3 hiPt = new Vector3(px, deckTop, z0), loPt = new Vector3(px, platTop, z0 + sg * run), axis = (hiPt + loPt) * .5f;
            Color par = new Color(conc.R * .92f, conc.G * .92f, conc.B * .92f);
            for (int k = 0; k < N; k++)
            {
                float top = platTop + rise * (k + 1), zc = z0 + sg * (run - (k + .5f) * tread);
                float tone = .74f + .14f * (float)rnd.NextDouble();                          // darker, worn concrete steps
                Color c = k < 4 ? concDk.Lerp(moss, .5f - k * .1f) : new Color(conc.R * tone, conc.G * tone, conc.B * tone);
                MlyAddBox(st, new Vector3(px, top - .03f, zc), new Vector3(W, .06f, tread + .04f), c);                                  // tread
                MlyAddBox(st, new Vector3(px, top - rise * .5f, zc + sg * tread * .5f), new Vector3(W, rise, .05f), new Color(c.R * .85f, c.G * .85f, c.B * .85f));   // riser
                MlyAddBox(st, new Vector3(px, top - .004f, zc + sg * (tread * .5f - .03f)), new Vector3(W, .012f, .05f), new Color(.80f, .78f, .62f));          // pale nosing at the front edge
            }
            MlyAddBox(st, axis - n * (.11f + rise * .6f), new Vector3(W, .22f, Ls), b, concDk);                                          // waist slab under the steps
            foreach (float f in new[] { .25f, .5f, .75f })                                   // portal frames under the slab
            {
                Vector3 q = hiPt.Lerp(loPt, f); float ph = q.Y - .35f;
                foreach (float sx in new[] { -1.0f, 1.0f }) MlyAddBox(st, new Vector3(px + sx, ph * .5f, q.Z), new Vector3(.34f, ph, .34f), conc);
                MlyAddBox(st, new Vector3(px, ph - .1f, q.Z), new Vector3(2.34f, .24f, .34f), concDk);
            }
            foreach (float sx in new[] { -1f, 1f })
            {
                float ox = sx * (W * .5f + .13f);
                MlyAddBox(st, axis + n * .40f + new Vector3(ox, 0f, 0f), new Vector3(.26f, 1.5f, Ls), b, par);                            // solid parapet wall
                MlyAddBox(st, axis + n * 1.19f + new Vector3(ox, 0f, 0f), new Vector3(.44f, .08f, Ls + .1f), b, concDk);                  // cap on top of it
                MlyAddBox(st, new Vector3(px + ox, deckTop + .7f, z0 + sg * .12f), new Vector3(.40f, 1.4f, .40f), concDk);                // newel post at the deck
                MlyAddBox(st, new Vector3(px + ox, platTop + .65f, z0 + sg * (run - .05f)), new Vector3(.40f, 1.3f, .40f), concDk);       // newel post at the bottom
            }
            MlyAddBox(st, axis + n * 1.0f, new Vector3(.07f, .07f, Ls), b, rail);                                                        // centre hand rail
            for (int k = 1; k < N; k += 3)
            {
                float zc = z0 + sg * (run - (k + .5f) * tread), top = platTop + rise * (k + 1);
                MlyAddBox(st, new Vector3(px, top + .5f, zc), new Vector3(.06f, 1.0f, .06f), rail);                                       // posts of the centre rail
            }
            // a roof over the stairs
            Vector3 rc = axis + n * 3.1f;
            MlyAddBox(st, rc, new Vector3(W + .9f, .05f, Ls + .6f), b, roofC);
            for (float f = 0f; f <= 1.001f; f += .25f)
            {
                Vector3 q = hiPt.Lerp(loPt, f) + n * 3.1f;                                   // a point under the roof
                float fl = Mathf.Clamp((q.Z - hiPt.Z) / (loPt.Z - hiPt.Z), 0f, 1f), yLine = hiPt.Y + (loPt.Y - hiPt.Y) * fl + .4f, ph = q.Y - .03f - yLine;
                if (ph < .5f) continue;
                foreach (float sx in new[] { -1f, 1f })
                    MlyAddBox(st, new Vector3(px + sx * (W * .5f + .4f), yLine + ph * .5f, q.Z), new Vector3(.14f, ph, .14f), steel);      // roof posts, outside the parapet
            }
        }
    }
}
