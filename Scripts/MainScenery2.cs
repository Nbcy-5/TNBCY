using Godot;
using System.Collections.Generic;

namespace TNBCY
{
    // v5.91 scenery upgrade for the Hyderabad area. The old trees, bushes and rocks (spheres and cylinders) are rebuilt in place from the same
    // positions, sizes and colours:
    //   trees  : 5 shapes (neem round, babul umbrella, tall eucalyptus, coconut palm, tamarind) with a bark trunk and a leafy crown that has an
    //            irregular outline (lumpy crown plus alpha-cut leaf-cluster cards)
    //   bushes : 3 shapes (leafy mound, tall shrub, dry scrub with grass blades)
    //   rocks  : 3 shapes (rounded granite boulder, faceted rock, flat slab) with a granite texture and pink / grey tones
    //   grass  : new clumps of dry and green blades beside the line (alpha-cut blades), 9 m or more from any track and away from the stations
    // The leaf, cluster, grass and bark textures are made in code (one 256 x 256 atlas). Nothing is loaded from files, so nothing can be missing.
    // The season colours of MainRealism keep working: the new trees, bushes and grass are handed to its season list once it is ready.
    // If anything fails, the old scenery stays.
    // v5.101: 9 tree shapes and 6 bush shapes (the extra shapes and the extra scattered trees and bushes are in MainScenery3.cs).
    public partial class Main
    {
        const int ScW = 256;
        const float ScVA0 = 3f / 256f, ScVA1 = 93f / 256f;       // atlas rows 0-95: leaf tile
        const float ScVB0 = 98f / 256f, ScVB1 = 174f / 256f;     // rows 96-175: leaf cluster (alpha)
        const float ScVD0 = 178f / 256f, ScVD1 = 221f / 256f;    // rows 176-223: grass blades (alpha)
        const float ScVC0 = 226f / 256f, ScVC1 = 254f / 256f;    // rows 224-255: bark

        struct ScVx { public Vector3 P, N; public Color K; public float U, V; }
        struct ScInst { public Transform3D T; public Color C; }
        struct ScLeaf { public float X, Y, Ca, Sa, A, B, T; }
        struct ScBlade { public float X0, H, Lean, T; }

        StandardMaterial3D scLeafMat, scRockMat;
        ArrayMesh[] scTree, scBush, scRock; ArrayMesh scGrass;
        readonly List<KeyValuePair<MultiMesh, Color[]>> scLeafReg = new List<KeyValuePair<MultiMesh, Color[]>>();
        bool scLeafDone;

        // ------------------------------------------------------------------ small helpers
        static float ScH(int x, int y, int seed)
        {
            unchecked
            {
                uint h = (uint)(x * 374761393 + y * 668265263 + seed * 1442695041);
                h = (h ^ (h >> 13)) * 1274126177u; h ^= h >> 16;
                return (h & 0xFFFFFF) / 16777215f;
            }
        }
        static float ScNoise(float x, float y, int seed)
        {
            int xi = Mathf.FloorToInt(x), yi = Mathf.FloorToInt(y); float fx = x - xi, fy = y - yi;
            fx = fx * fx * (3f - 2f * fx); fy = fy * fy * (3f - 2f * fy);
            float a = ScH(xi, yi, seed), b = ScH(xi + 1, yi, seed), c = ScH(xi, yi + 1, seed), d = ScH(xi + 1, yi + 1, seed);
            return Mathf.Lerp(Mathf.Lerp(a, b, fx), Mathf.Lerp(c, d, fx), fy);
        }
        static long ScKeyI(int a, int b) { return ((long)a << 32) ^ (uint)b; }
        static long ScKey(float x, float z, float cell) { return ScKeyI(Mathf.FloorToInt(x / cell), Mathf.FloorToInt(z / cell)); }

        // the old tree colours (dark greens) become a multiplier 0.75 - 1.0 for the leaf texture
        static Color ScTint(Color c)
        {
            float k = .80f + .20f * Mathf.Clamp((c.G - .30f) / .16f, 0f, 1f);
            return new Color(k * (.90f + .10f * Mathf.Clamp((c.R - .10f) / .14f, 0f, 1f)), k, k * .90f);
        }
        static int ScTreeVariant(Vector3 p) { float h = ScH((int)(p.X * 2.3f), (int)(p.Z * 2.3f), 77); return h < .17f ? 0 : (h < .28f ? 1 : (h < .38f ? 2 : (h < .45f ? 3 : (h < .55f ? 4 : (h < .70f ? 5 : (h < .82f ? 6 : (h < .91f ? 7 : 8))))))); }
        static int ScBushVariant(Vector3 p) { float h = ScH((int)(p.X * 2.3f), (int)(p.Z * 2.3f), 79); return h < .24f ? 0 : (h < .44f ? 1 : (h < .58f ? 2 : (h < .80f ? 3 : 5))); }   // no hedge (4) here: the old bushes can stand close to the line
        static int ScRockVariant(Vector3 p) { float h = ScH((int)(p.X * 2.3f), (int)(p.Z * 2.3f), 83); return h < .40f ? 0 : (h < .75f ? 1 : 2); }
        static Color ScRockCol(Vector3 p)
        {
            float h = ScH((int)(p.X * 1.7f), (int)(p.Z * 1.7f), 91);
            if (h < .30f) return new Color(.86f, .82f, .80f);
            if (h < .55f) return new Color(.96f, .84f, .78f);
            if (h < .80f) return new Color(.72f, .70f, .69f);
            return new Color(.92f, .76f, .66f);
        }

        // ------------------------------------------------------------------ textures (made in code)
        static Color ScLeafTile(int x, int y)
        {
            const int cell = 16, cx = 16, cy = 6;
            int gx = x / cell, gy = y / cell; float bestK = 0f; Color col = new Color(.05f, .12f, .04f);
            for (int j = -1; j <= 1; j++)
                for (int i = -1; i <= 1; i++)
                {
                    int ax = gx + i, ay = gy + j; int wx = ((ax % cx) + cx) % cx, wy = ((ay % cy) + cy) % cy;
                    float px = ax * cell + (.2f + .6f * ScH(wx, wy, 1)) * cell, py = ay * cell + (.2f + .6f * ScH(wx, wy, 2)) * cell;
                    float dx = x - px, dy = y - py;
                    float ang = ScH(wx, wy, 3) * Mathf.Pi, ca = Mathf.Cos(ang), sa = Mathf.Sin(ang);
                    float u = dx * ca + dy * sa, w = -dx * sa + dy * ca;
                    float e = (u * u) / (11f * 11f) + (w * w) / (4.6f * 4.6f);
                    if (e >= 1f) continue;
                    float k = 1f - e;
                    if (k > bestK)
                    {
                        bestK = k;
                        Color bc = new Color(.14f, .30f, .07f).Lerp(new Color(.36f, .52f, .15f), ScH(wx, wy, 4));
                        float sh = (.62f + .5f * k) * (Mathf.Abs(w) < .8f ? 1.25f : 1f);
                        col = new Color(bc.R * sh, bc.G * sh, bc.B * sh);
                    }
                }
            return col;
        }

        static ImageTexture ScMakeAtlas()
        {
            var rng = new RandomNumberGenerator { Seed = 5 };
            var leaves = new ScLeaf[44];
            for (int k = 0; k < leaves.Length; k++)
            {
                float r = Mathf.Sqrt(rng.Randf()) * .8f, phi = rng.Randf() * Mathf.Tau, ang = phi + (rng.Randf() - .5f) * 1.4f;
                leaves[k] = new ScLeaf { X = r * Mathf.Cos(phi), Y = r * Mathf.Sin(phi), Ca = Mathf.Cos(ang), Sa = Mathf.Sin(ang), A = .2f + .12f * rng.Randf(), B = .07f + .04f * rng.Randf(), T = rng.Randf() };
            }
            var blades = new ScBlade[16];
            for (int k = 0; k < blades.Length; k++)
                blades[k] = new ScBlade { X0 = -.85f + 1.7f * rng.Randf(), H = .55f + .45f * rng.Randf(), Lean = (rng.Randf() - .5f) * .6f, T = rng.Randf() };

            var data = new byte[ScW * ScW * 4];
            for (int y = 0; y < ScW; y++)
                for (int x = 0; x < ScW; x++)
                {
                    Color col; float alpha = 1f;
                    if (y < 96) col = ScLeafTile(x, y);
                    else if (y < 176)
                    {
                        float nx = (x + .5f) / ScW * 2f - 1f, ny = (y - 96 + .5f) / 80f * 2f - 1f;
                        col = new Color(.10f, .22f, .06f); alpha = 0f;
                        for (int k = 0; k < leaves.Length; k++)
                        {
                            var lf = leaves[k]; float dx = nx - lf.X, dy = ny - lf.Y;
                            float u = dx * lf.Ca + dy * lf.Sa, w = -dx * lf.Sa + dy * lf.Ca;
                            float e = (u * u) / (lf.A * lf.A) + (w * w) / (lf.B * lf.B);
                            if (e >= 1f) continue;
                            alpha = 1f;
                            Color bc = new Color(.12f, .28f, .07f).Lerp(new Color(.40f, .56f, .17f), lf.T);
                            float sh = (.65f + .45f * (1f - e)) * (Mathf.Abs(w) < .012f ? 1.3f : 1f);
                            col = new Color(bc.R * sh, bc.G * sh, bc.B * sh);
                        }
                    }
                    else if (y < 224)
                    {
                        float nx = (x + .5f) / ScW * 2f - 1f, t = (223.5f - y) / 48f;
                        col = new Color(.30f, .35f, .12f); alpha = 0f;
                        for (int k = 0; k < blades.Length; k++)
                        {
                            var bl = blades[k];
                            if (t >= bl.H) continue;
                            float cxp = bl.X0 + bl.Lean * t * t, hw = Mathf.Max(.014f, .05f * (1f - t / bl.H));
                            if (Mathf.Abs(nx - cxp) >= hw) continue;
                            alpha = 1f;
                            col = new Color(.16f, .26f, .07f).Lerp(new Color(.66f, .62f, .28f), Mathf.Clamp(t / bl.H * .9f + bl.T * .3f, 0f, 1f));
                        }
                    }
                    else
                    {
                        float n1 = ScNoise(x * .22f, y * .3f, 3), n2 = ScNoise(x * .9f, y * .15f, 7);
                        float k = (.62f + .38f * Mathf.Sin(x * .45f + n1 * 5f)) * (.65f + .6f * n2);
                        col = new Color(.40f * k, .30f * k, .21f * k);
                    }
                    int i = (y * ScW + x) * 4;
                    data[i] = (byte)Mathf.Clamp(Mathf.RoundToInt(col.R * 255f), 0, 255);
                    data[i + 1] = (byte)Mathf.Clamp(Mathf.RoundToInt(col.G * 255f), 0, 255);
                    data[i + 2] = (byte)Mathf.Clamp(Mathf.RoundToInt(col.B * 255f), 0, 255);
                    data[i + 3] = (byte)(alpha > .5f ? 255 : 0);
                }
            var img = Image.CreateFromData(ScW, ScW, false, Image.Format.Rgba8, data);
            img.GenerateMipmaps();
            return ImageTexture.CreateFromImage(img);
        }

        static ImageTexture ScMakeGranite()
        {
            const int S = 128; var data = new byte[S * S * 3];
            for (int y = 0; y < S; y++)
                for (int x = 0; x < S; x++)
                {
                    float n = ScNoise(x * .06f, y * .06f, 11) * .5f + ScNoise(x * .25f, y * .25f, 13) * .35f + ScH(x, y, 17) * .15f;
                    Color c = new Color(.50f, .44f, .41f).Lerp(new Color(.62f, .47f, .42f), ScNoise(x * .04f, y * .04f, 19));
                    float k = .72f + .55f * n, sp = ScH(x, y, 23);
                    if (sp > .955f) k *= .35f; else if (sp < .03f) k *= 1.5f;
                    int i = (y * S + x) * 3;
                    data[i] = (byte)Mathf.Clamp(Mathf.RoundToInt(c.R * k * 255f), 0, 255);
                    data[i + 1] = (byte)Mathf.Clamp(Mathf.RoundToInt(c.G * k * 255f), 0, 255);
                    data[i + 2] = (byte)Mathf.Clamp(Mathf.RoundToInt(c.B * k * 255f), 0, 255);
                }
            var img = Image.CreateFromData(S, S, false, Image.Format.Rgb8, data);
            img.GenerateMipmaps();
            return ImageTexture.CreateFromImage(img);
        }

        // ------------------------------------------------------------------ mesh pieces
        static void ScEmit(SurfaceTool st, ScVx v) { st.SetColor(v.K); st.SetNormal(v.N); st.SetUV(new Vector2(v.U, v.V)); st.AddVertex(v.P); }

        static void ScTri(SurfaceTool st, ScVx a, ScVx b, ScVx c, bool flat, Vector3 center)
        {
            if (flat)
            {
                Vector3 n = (b.P - a.P).Cross(c.P - a.P);
                if (n.LengthSquared() < 1e-10f) return;
                n = n.Normalized();
                if (n.Dot((a.P + b.P + c.P) / 3f - center) < 0f) n = -n;
                a.N = n; b.N = n; c.N = n;
            }
            ScEmit(st, a); ScEmit(st, b); ScEmit(st, c);
        }

        // lumpy ellipsoid: rings x segs, radii r, outline noise "lump", leaf-tile texture rows v0..v1 repeated uRep times round the crown
        static void ScBlob(SurfaceTool st, Vector3 c, Vector3 r, int rings, int segs, float lump, int seed, Color top, Color bot, float v0, float v1, float uRep, bool flat)
        {
            var P = new Vector3[rings + 1, segs]; var N = new Vector3[rings + 1, segs]; var K = new Color[rings + 1, segs];
            for (int i = 0; i <= rings; i++)
            {
                float a = Mathf.Pi * i / rings, y = Mathf.Cos(a), rr = Mathf.Sin(a);
                for (int j = 0; j < segs; j++)
                {
                    float b = Mathf.Tau * j / segs;
                    Vector3 d = new Vector3(rr * Mathf.Cos(b), y, rr * Mathf.Sin(b));
                    float nz = (i == 0 || i == rings) ? 1f : 1f + lump * (ScH(i + seed, j + seed * 3, seed) * 2f - 1f);
                    P[i, j] = c + new Vector3(d.X * r.X, d.Y * r.Y, d.Z * r.Z) * nz;
                    N[i, j] = new Vector3(d.X / r.X, d.Y / r.Y, d.Z / r.Z).Normalized();
                    float sh = .86f + .22f * ScH(i * 5 + seed, j * 7, seed + 9);
                    Color m = bot.Lerp(top, d.Y * .5f + .5f);
                    K[i, j] = new Color(m.R * sh, m.G * sh, m.B * sh);
                }
            }
            ScVx Vx(int i, int j, float u) { return new ScVx { P = P[i, j], N = N[i, j], K = K[i, j], U = u, V = Mathf.Lerp(v0, v1, (float)i / rings) }; }
            for (int i = 0; i < rings; i++)
                for (int j = 0; j < segs; j++)
                {
                    int j2 = (j + 1) % segs; float u0 = uRep * j / segs, u1 = uRep * (j + 1) / segs;
                    if (i == 0) ScTri(st, Vx(0, j, u0), Vx(1, j2, u1), Vx(1, j, u0), flat, c);
                    else if (i == rings - 1) ScTri(st, Vx(i, j, u0), Vx(i, j2, u1), Vx(rings, j, u0), flat, c);
                    else
                    {
                        ScTri(st, Vx(i, j, u0), Vx(i, j2, u1), Vx(i + 1, j2, u1), flat, c);
                        ScTri(st, Vx(i, j, u0), Vx(i + 1, j2, u1), Vx(i + 1, j, u0), flat, c);
                    }
                }
        }

        static void ScPrism(SurfaceTool st, Vector3 p0, Vector3 p1, float r0, float r1, int sides, Color col)
        {
            Vector3 d = p1 - p0; if (d.LengthSquared() < 1e-6f) return; d = d.Normalized();
            Vector3 h = Mathf.Abs(d.Y) > .95f ? Vector3.Right : Vector3.Up;
            Vector3 s1 = d.Cross(h).Normalized(), s2 = d.Cross(s1).Normalized();
            for (int k = 0; k < sides; k++)
            {
                float a0 = Mathf.Tau * k / sides, a1 = Mathf.Tau * (k + 1) / sides;
                Vector3 n0 = s1 * Mathf.Cos(a0) + s2 * Mathf.Sin(a0), n1 = s1 * Mathf.Cos(a1) + s2 * Mathf.Sin(a1);
                float u0 = (float)k / sides, u1 = (float)(k + 1) / sides;
                var A = new ScVx { P = p0 + n0 * r0, N = n0, K = col, U = u0, V = ScVC0 };
                var B = new ScVx { P = p0 + n1 * r0, N = n1, K = col, U = u1, V = ScVC0 };
                var C = new ScVx { P = p1 + n1 * r1, N = n1, K = col, U = u1, V = ScVC1 };
                var D = new ScVx { P = p1 + n0 * r1, N = n0, K = col, U = u0, V = ScVC1 };
                ScTri(st, A, B, C, false, Vector3.Zero); ScTri(st, A, C, D, false, Vector3.Zero);
            }
        }

        // flat card centred on c with half-axes ax (across) and ay (up); atlas rows v0 (top) .. v1 (bottom)
        static void ScCard(SurfaceTool st, Vector3 c, Vector3 ax, Vector3 ay, float v0, float v1, Color col, Vector3 n)
        {
            var A = new ScVx { P = c - ax - ay, N = n, K = col, U = 0f, V = v1 };
            var B = new ScVx { P = c + ax - ay, N = n, K = col, U = 1f, V = v1 };
            var C = new ScVx { P = c + ax + ay, N = n, K = col, U = 1f, V = v0 };
            var D = new ScVx { P = c - ax + ay, N = n, K = col, U = 0f, V = v0 };
            ScTri(st, A, B, C, false, Vector3.Zero); ScTri(st, A, C, D, false, Vector3.Zero);
        }

        static void ScStrip(SurfaceTool st, Vector3 a, float wa, Vector3 b, float wb, Vector3 side, float va, float vb, Color col, Vector3 n)
        {
            var A = new ScVx { P = a - side * wa, N = n, K = col, U = 0f, V = va };
            var B = new ScVx { P = a + side * wa, N = n, K = col, U = 1f, V = va };
            var C = new ScVx { P = b + side * wb, N = n, K = col, U = 1f, V = vb };
            var D = new ScVx { P = b - side * wb, N = n, K = col, U = 0f, V = vb };
            ScTri(st, A, B, C, false, Vector3.Zero); ScTri(st, A, C, D, false, Vector3.Zero);
        }

        // leaf-cluster cards standing round a crown
        static void ScRing(SurfaceTool st, Vector3 c, float radius, int n, float half, float halfH, float rot, Color col)
        {
            for (int k = 0; k < n; k++)
            {
                float a = rot + Mathf.Tau * k / n; Vector3 dir = new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a)), tang = new Vector3(-dir.Z, 0f, dir.X);
                Vector3 nrm = (dir * .6f + Vector3.Up * .8f).Normalized();
                ScCard(st, c + dir * radius + new Vector3(0f, k % 2 == 0 ? .35f : -.35f, 0f), tang * half, Vector3.Up * halfH, ScVB0, ScVB1, col, nrm);
            }
        }

        static ArrayMesh ScTreeMesh(int v)
        {
            return BuildMesh(st =>
            {
                Color top = new Color(1f, 1f, .97f), bot = new Color(.58f, .66f, .58f), wh = Colors.White, bark = new Color(1f, .96f, .92f);
                switch (v)
                {
                    case 0:     // neem / mango: round dense crown
                        ScPrism(st, new Vector3(0f, 0f, 0f), new Vector3(.1f, 2.7f, 0f), .34f, .24f, 6, bark);
                        ScPrism(st, new Vector3(.1f, 2.4f, 0f), new Vector3(-1.0f, 3.8f, .4f), .17f, .09f, 5, bark);
                        ScPrism(st, new Vector3(.1f, 2.4f, 0f), new Vector3(1.0f, 3.9f, -.5f), .17f, .09f, 5, bark);
                        ScBlob(st, new Vector3(0f, 4.8f, 0f), new Vector3(2.5f, 2.1f, 2.5f), 4, 8, .16f, 11, top, bot, ScVA0, ScVA1, 3f, false);
                        ScBlob(st, new Vector3(-1.5f, 4.0f, .6f), new Vector3(1.5f, 1.2f, 1.5f), 3, 6, .2f, 12, top, bot, ScVA0, ScVA1, 2f, false);
                        ScBlob(st, new Vector3(1.5f, 4.3f, -.5f), new Vector3(1.5f, 1.3f, 1.5f), 3, 6, .2f, 13, top, bot, ScVA0, ScVA1, 2f, false);
                        ScRing(st, new Vector3(0f, 4.5f, 0f), 2.4f, 6, 1.1f, .9f, .3f, wh);
                        break;
                    case 1:     // babul / acacia: flat umbrella crown on a leaning trunk
                        ScPrism(st, new Vector3(0f, 0f, 0f), new Vector3(.5f, 1.8f, .1f), .26f, .17f, 5, bark);
                        ScPrism(st, new Vector3(.5f, 1.8f, .1f), new Vector3(.95f, 3.4f, .3f), .17f, .11f, 5, bark);
                        ScPrism(st, new Vector3(.9f, 3.0f, .3f), new Vector3(-1.3f, 4.0f, .2f), .10f, .06f, 4, bark);
                        ScPrism(st, new Vector3(.9f, 3.0f, .3f), new Vector3(2.4f, 3.9f, -.6f), .10f, .06f, 4, bark);
                        ScBlob(st, new Vector3(.95f, 4.2f, .3f), new Vector3(3.4f, .95f, 3.2f), 3, 8, .18f, 21, top, bot, ScVA0, ScVA1, 3f, false);
                        ScBlob(st, new Vector3(-.9f, 4.4f, -.4f), new Vector3(2.3f, .8f, 2.2f), 3, 6, .2f, 22, top, bot, ScVA0, ScVA1, 2f, false);
                        ScRing(st, new Vector3(.9f, 4.2f, .2f), 3.0f, 6, 1.2f, .7f, .5f, wh);
                        break;
                    case 2:     // tall eucalyptus / subabul
                        ScPrism(st, new Vector3(0f, 0f, 0f), new Vector3(.2f, 6.8f, .1f), .27f, .10f, 5, bark);
                        ScBlob(st, new Vector3(.2f, 7.4f, .1f), new Vector3(1.4f, 3.0f, 1.4f), 4, 7, .2f, 31, top, bot, ScVA0, ScVA1, 3f, false);
                        ScBlob(st, new Vector3(.6f, 4.9f, .3f), new Vector3(1.05f, 1.5f, 1.05f), 3, 6, .25f, 32, top, bot, ScVA0, ScVA1, 2f, false);
                        ScRing(st, new Vector3(.3f, 6.2f, .1f), 1.2f, 5, .9f, 1.4f, .2f, wh);
                        break;
                    case 3:     // coconut / date palm: curved ringed trunk and a fan of drooping fronds
                        {
                            Vector3 prev = Vector3.Zero;
                            for (int k = 0; k < 7; k++)
                            {
                                float y1 = (k + 1) * 1.2f;
                                Vector3 nx = new Vector3(.0075f * y1 * y1, y1, 0f);
                                ScPrism(st, prev, nx, .28f - .015f * k, .28f - .015f * (k + 1), 6, k % 2 == 0 ? bark : new Color(.78f, .74f, .70f));
                                prev = nx;
                            }
                            for (int k = 0; k < 9; k++)
                            {
                                float a = k * Mathf.Tau / 9f + .3f; Vector3 dir = new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a)), side = new Vector3(-dir.Z, 0f, dir.X);
                                Vector3 p0 = prev, p1 = prev + dir * 1.3f + Vector3.Up * .55f, p2 = prev + dir * 2.5f + Vector3.Up * .35f, p3 = prev + dir * 3.4f - Vector3.Up * .55f;
                                Vector3 nrm = (dir * .4f + Vector3.Up * .9f).Normalized();
                                ScStrip(st, p0, .12f, p1, .55f, side, ScVB1, Mathf.Lerp(ScVB1, ScVB0, .35f), wh, nrm);
                                ScStrip(st, p1, .55f, p2, .55f, side, Mathf.Lerp(ScVB1, ScVB0, .35f), Mathf.Lerp(ScVB1, ScVB0, .7f), wh, nrm);
                                ScStrip(st, p2, .55f, p3, .18f, side, Mathf.Lerp(ScVB1, ScVB0, .7f), ScVB0, wh, nrm);
                            }
                        }
                        break;
                    case 4:     // tamarind: thick trunk, wide dark dome
                        ScPrism(st, new Vector3(0f, 0f, 0f), new Vector3(0f, 2.3f, 0f), .50f, .36f, 7, bark);
                        ScPrism(st, new Vector3(0f, 2.1f, 0f), new Vector3(-1.3f, 3.6f, .6f), .24f, .14f, 5, bark);
                        ScPrism(st, new Vector3(0f, 2.1f, 0f), new Vector3(1.3f, 3.7f, -.6f), .24f, .14f, 5, bark);
                        ScPrism(st, new Vector3(0f, 2.1f, 0f), new Vector3(.2f, 3.8f, 1.3f), .24f, .14f, 5, bark);
                        Color dbot = new Color(bot.R * .9f, bot.G * .9f, bot.B * .9f);
                        ScBlob(st, new Vector3(0f, 4.9f, 0f), new Vector3(3.0f, 2.3f, 3.0f), 4, 8, .14f, 41, top, dbot, ScVA0, ScVA1, 3f, false);
                        ScBlob(st, new Vector3(-1.9f, 4.1f, .8f), new Vector3(1.9f, 1.5f, 1.9f), 3, 7, .2f, 42, top, dbot, ScVA0, ScVA1, 2f, false);
                        ScBlob(st, new Vector3(1.9f, 4.3f, -.8f), new Vector3(1.9f, 1.6f, 1.9f), 3, 7, .2f, 43, top, dbot, ScVA0, ScVA1, 2f, false);
                        ScRing(st, new Vector3(0f, 4.6f, 0f), 3.0f, 6, 1.2f, 1.0f, .1f, wh);
                        break;
                    default:    // 5 oak, 6 airy open-crown tree, 7 dense oval tree, 8 linden / rain tree (v5.101, MainScenery3.cs)
                        ScTreeExtra(st, v);
                        break;
                }
            });
        }

        static ArrayMesh ScBushMesh(int v)
        {
            return BuildMesh(st =>
            {
                Color top = new Color(1f, 1f, .97f), bot = new Color(.58f, .66f, .58f), wh = Colors.White;
                if (v == 0)
                {
                    ScBlob(st, new Vector3(0f, .55f, 0f), new Vector3(1.05f, .75f, 1.05f), 3, 7, .22f, 51, top, bot, ScVA0, ScVA1, 2f, false);
                    ScRing(st, new Vector3(0f, .7f, 0f), .9f, 3, .6f, .45f, .4f, wh);
                }
                else if (v == 1)
                {
                    ScBlob(st, new Vector3(0f, .95f, 0f), new Vector3(.75f, 1.0f, .75f), 3, 6, .2f, 52, top, bot, ScVA0, ScVA1, 2f, false);
                    ScBlob(st, new Vector3(.45f, .55f, .3f), new Vector3(.5f, .5f, .5f), 3, 5, .2f, 53, top, bot, ScVA0, ScVA1, 1f, false);
                    ScRing(st, new Vector3(0f, .9f, 0f), .7f, 4, .55f, .7f, .2f, wh);
                }
                else if (v == 2)
                {
                    ScBlob(st, new Vector3(0f, .5f, 0f), new Vector3(1.2f, .5f, 1.2f), 3, 7, .3f, 54, new Color(.95f, .90f, .60f), new Color(.55f, .50f, .35f), ScVA0, ScVA1, 2f, false);
                    for (int k = 0; k < 4; k++)
                    {
                        float a = k * Mathf.Pi / 4f;
                        ScCard(st, new Vector3(0f, .5f, 0f), new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a)) * .7f, new Vector3(0f, .5f, 0f), ScVD0, ScVD1, wh, Vector3.Up);
                    }
                }
                else ScBushExtra(st, v);      // 3 light flowering shrub, 4 hedge row, 5 tall dense round shrub (v5.101, MainScenery3.cs)
            });
        }

        static ArrayMesh ScRockMesh(int v)
        {
            return BuildMesh(st =>
            {
                Color top = Colors.White, bot = new Color(.70f, .70f, .72f);
                if (v == 0) ScBlob(st, new Vector3(0f, .30f, 0f), new Vector3(.78f, .55f, .70f), 4, 8, .22f, 31, top, bot, 0f, 1f, 1f, false);
                else if (v == 1) ScBlob(st, new Vector3(0f, .32f, 0f), new Vector3(.85f, .60f, .75f), 3, 6, .30f, 32, top, bot, 0f, 1f, 1f, true);
                else ScBlob(st, new Vector3(0f, .18f, 0f), new Vector3(1.1f, .28f, .80f), 3, 7, .20f, 33, top, bot, 0f, 1f, 1f, true);
            });
        }

        static ArrayMesh ScGrassMesh()
        {
            return BuildMesh(st =>
            {
                for (int k = 0; k < 3; k++)
                {
                    float a = k * Mathf.Pi / 3f;
                    ScCard(st, new Vector3(0f, .5f, 0f), new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a)) * .5f, new Vector3(0f, .5f, 0f), ScVD0, ScVD1, Colors.White, Vector3.Up);
                }
            });
        }

        void ScMakeAssets()
        {
            if (scLeafMat != null) return;
            var atlas = ScMakeAtlas(); var granite = ScMakeGranite();
            var leaf = new StandardMaterial3D
            {
                AlbedoTexture = atlas, VertexColorUseAsAlbedo = true, Roughness = 1f, Metallic = 0f,
                Transparency = BaseMaterial3D.TransparencyEnum.AlphaScissor, AlphaScissorThreshold = .45f, CullMode = BaseMaterial3D.CullModeEnum.Disabled,
                TextureFilter = BaseMaterial3D.TextureFilterEnum.LinearWithMipmapsAnisotropic
            };
            var rock = new StandardMaterial3D
            {
                AlbedoTexture = granite, VertexColorUseAsAlbedo = true, Roughness = .95f, Metallic = 0f, Uv1Triplanar = true, Uv1Scale = new Vector3(.6f, .6f, .6f),
                TextureFilter = BaseMaterial3D.TextureFilterEnum.LinearWithMipmapsAnisotropic
            };
            var tree = new ArrayMesh[ScTreeKinds]; for (int v = 0; v < ScTreeKinds; v++) tree[v] = ScTreeMesh(v);
            var bush = new ArrayMesh[ScBushKinds]; for (int v = 0; v < ScBushKinds; v++) bush[v] = ScBushMesh(v);
            var rocks = new ArrayMesh[3]; for (int v = 0; v < 3; v++) rocks[v] = ScRockMesh(v);
            scGrass = ScGrassMesh(); scTree = tree; scBush = bush; scRock = rocks; scRockMat = rock;
            scLeafMat = leaf;      // set last: it marks that everything above was made
        }

        // ------------------------------------------------------------------ replacing the old scenery
        float ScRange(GeometryInstance3D n, float dflt) { int i = farNodes.IndexOf(n); return i >= 0 ? farBase[i] : dflt; }

        // the old node and its distance anchor are removed from the lists that ApplyQuality and RefreshVisibilityAnchors walk
        void ScDrop(GeometryInstance3D n)
        {
            int i = farNodes.IndexOf(n);
            if (i >= 0) { farNodes.RemoveAt(i); farBase.RemoveAt(i); }
            Node3D anchor;
            if (visibilityAnchors.TryGetValue(n, out anchor)) { visibilityAnchors.Remove(n); if (GodotObject.IsInstanceValid(anchor)) anchor.QueueFree(); }
            n.QueueFree();
        }

        void ScSpawn(ArrayMesh mesh, Material mat, List<ScInst> list, float range, bool leaf)
        {
            if (list.Count == 0) return;
            var mm = MM(mesh, mat, list.Count, range, true);
            var cols = new Color[list.Count];
            for (int i = 0; i < list.Count; i++) { mm.SetInstanceTransform(i, list[i].T); mm.SetInstanceColor(i, list[i].C); cols[i] = list[i].C; }
            if (leaf) scLeafReg.Add(new KeyValuePair<MultiMesh, Color[]>(mm, cols));
        }

        static List<ScInst>[] ScLists(int n) { var a = new List<ScInst>[n]; for (int k = 0; k < n; k++) a[k] = new List<ScInst>(); return a; }
        static float ScYaw(Transform3D t) { return Mathf.Atan2(t.Basis.Z.X, t.Basis.Z.Z); }

        void ScReplaceTrees(MultiMeshInstance3D crown, MultiMeshInstance3D trunk)
        {
            var mm = crown.Multimesh; int n = mm.InstanceCount; if (n == 0 || !mm.UseColors) return;
            float range = ScRange(crown, 1500f); var groups = ScLists(ScTreeKinds); float[] vs = { 1f, 1.05f, .78f, .8f, .95f, 1.1f, 1.05f, .95f, 1f };
            for (int i = 0; i < n; i++)
            {
                var t = mm.GetInstanceTransform(i); Color c = mm.GetInstanceColor(i);
                float s = t.Basis.Z.Length(); Vector3 p = t.Origin - new Vector3(0f, 4.4f * s, 0f); int v = ScTreeVariant(p);
                groups[v].Add(new ScInst { T = new Transform3D(new Basis(Vector3.Up, ScYaw(t)) * Basis.FromScale(Vector3.One * s * vs[v]), p), C = ScTint(c) });
            }
            for (int v = 0; v < ScTreeKinds; v++) ScSpawn(scTree[v], scLeafMat, groups[v], range, true);
            ScDrop(crown); ScDrop(trunk);
        }

        void ScReplaceBushes(MultiMeshInstance3D old)
        {
            var mm = old.Multimesh; int n = mm.InstanceCount; if (n == 0) return;
            float range = ScRange(old, 800f); var groups = ScLists(ScBushKinds);
            for (int i = 0; i < n; i++)
            {
                var t = mm.GetInstanceTransform(i); Color c = mm.UseColors ? mm.GetInstanceColor(i) : new Color(.15f, .38f, .15f);
                float s = t.Basis.Z.Length(); Vector3 p = t.Origin - new Vector3(0f, .45f * s, 0f); int v = ScBushVariant(p);
                float grow = .95f + .2f * ScH((int)(p.X * 5f), (int)(p.Z * 5f), 5);
                groups[v].Add(new ScInst { T = new Transform3D(new Basis(Vector3.Up, ScYaw(t)) * Basis.FromScale(Vector3.One * s * grow), p), C = ScTint(c) });
            }
            for (int v = 0; v < ScBushKinds; v++) ScSpawn(scBush[v], scLeafMat, groups[v], range, true);
            ScDrop(old);
        }

        void ScReplaceRocks(MultiMeshInstance3D old)
        {
            var mm = old.Multimesh; int n = mm.InstanceCount; if (n == 0) return;
            float range = ScRange(old, 600f); var groups = ScLists(3);
            for (int i = 0; i < n; i++)
            {
                var t = mm.GetInstanceTransform(i);
                float s = t.Basis.Z.Length(); Vector3 p = t.Origin - new Vector3(0f, .15f * s, 0f); int v = ScRockVariant(p);
                float squash = .9f + .3f * ScH((int)(p.X * 4f), (int)(p.Z * 4f), 6);
                groups[v].Add(new ScInst { T = new Transform3D(new Basis(Vector3.Up, ScYaw(t)) * Basis.FromScale(new Vector3(s * 1.15f, s * squash, s * 1.15f)), p), C = ScRockCol(p) });
            }
            for (int v = 0; v < 3; v++) ScSpawn(scRock[v], scRockMat, groups[v], range, false);
            ScDrop(old);
        }

        void ScUpgradeScenery()
        {
            ScMakeAssets();
            if (scLeafMat == null) return;
            var kids = GetChildren();
            for (int i = 0; i < kids.Count; i++)
            {
                var m = kids[i] as MultiMeshInstance3D;
                if (m == null || !GodotObject.IsInstanceValid(m) || m.Multimesh == null) continue;
                try
                {
                    var sm = m.Multimesh.Mesh as SphereMesh; if (sm == null) continue;
                    if (Mathf.Abs(sm.Radius - 2.1f) < .01f && Mathf.Abs(sm.Height - 4.6f) < .01f)
                    {
                        MultiMeshInstance3D tr = null;      // the trunk MultiMesh is made just before the crown (its distance anchor sits between them)
                        for (int j = i - 1; j >= 0 && j >= i - 3; j--) if (kids[j] is MultiMeshInstance3D t2) { tr = t2; break; }
                        if (tr == null || tr.Multimesh == null || !(tr.Multimesh.Mesh is CylinderMesh) || tr.Multimesh.InstanceCount != m.Multimesh.InstanceCount) continue;
                        ScReplaceTrees(m, tr);
                    }
                    else if (Mathf.Abs(sm.Radius - .9f) < .01f && Mathf.Abs(sm.Height - 1.3f) < .01f) ScReplaceBushes(m);
                    else if (Mathf.Abs(sm.Radius - .6f) < .01f && Mathf.Abs(sm.Height - .8f) < .01f) ScReplaceRocks(m);
                }
                catch (System.Exception ex) { GD.PrintErr("Scenery piece kept: " + ex.Message); }
            }
            try { ScBuildGrass(); } catch (System.Exception ex) { GD.PrintErr("Grass: " + ex.Message); }
            try { ScBuildExtraTrees(); } catch (System.Exception ex) { GD.PrintErr("Extra trees: " + ex.Message); }      // v5.101
            try { ScBuildExtraBushes(); } catch (System.Exception ex) { GD.PrintErr("Extra bushes: " + ex.Message); }    // v5.101
            RefreshVisibilityAnchors();
        }

        // ------------------------------------------------------------------ grass clumps beside the line
        void ScBuildGrass()
        {
            if (trackPts.Count == 0 || sc == null) return;
            var samples = new Dictionary<long, List<Vector3>>();
            foreach (var e in sc.Graph.Edges.Values)
                for (float s = 0f; s <= e.Length; s += 6f)
                {
                    Vector3 p = e.PosAt(s); long key = ScKey(p.X, p.Z, 12f);
                    List<Vector3> l; if (!samples.TryGetValue(key, out l)) { l = new List<Vector3>(); samples[key] = l; }
                    l.Add(p);
                }
            var stp = new List<Vector3>();
            foreach (var st in sc.Graph.Stations) if (st != null && st.Edge != null) stp.Add(st.Edge.PosAt(Mathf.Clamp(st.Offset, 0f, st.Edge.Length)));
            var rng = new RandomNumberGenerator { Seed = 11 };
            var cells = new Dictionary<long, List<ScInst>>(); int made = 0;
            for (int tries = 0; tries < 40000 && made < 4500; tries++)
            {
                var tp = trackPts[rng.RandiRange(0, trackPts.Count - 1)];
                float ang = rng.RandfRange(0f, Mathf.Tau), r = 9f + 60f * rng.Randf() * rng.Randf();
                var p = new Vector3(tp.X + Mathf.Cos(ang) * r, 0f, tp.Z + Mathf.Sin(ang) * r);
                int cx = Mathf.FloorToInt(p.X / 12f), cz = Mathf.FloorToInt(p.Z / 12f); bool bad = false;
                for (int dx = -1; dx <= 1 && !bad; dx++)
                    for (int dz = -1; dz <= 1 && !bad; dz++)
                    {
                        List<Vector3> l; if (!samples.TryGetValue(ScKeyI(cx + dx, cz + dz), out l)) continue;
                        foreach (var q in l) if (StrmDist(p, q) < 9f) { bad = true; break; }
                    }
                if (bad) continue;
                foreach (var q in stp) if (StrmDist(p, q) < 200f) { bad = true; break; }
                if (bad) continue;
                float sx = rng.RandfRange(.9f, 1.5f);
                var basis = new Basis(Vector3.Up, rng.RandfRange(0f, Mathf.Tau)) * Basis.FromScale(new Vector3(sx, sx * rng.RandfRange(.7f, 1.5f), sx));
                var inst = new ScInst { T = new Transform3D(basis, p), C = new Color(rng.RandfRange(.80f, 1f), rng.RandfRange(.82f, 1f), rng.RandfRange(.55f, .90f)) };
                long ck = ScKey(p.X, p.Z, 450f);
                List<ScInst> cl; if (!cells.TryGetValue(ck, out cl)) { cl = new List<ScInst>(); cells[ck] = cl; }
                cl.Add(inst); made++;
            }
            foreach (var kv in cells) ScSpawn(scGrass, scLeafMat, kv.Value, 260f, true);
        }

        // hands the new trees, bushes and grass to the season colours of MainRealism once that is ready (it makes its own list when the drive starts)
        void ScRegisterLeaves()
        {
            if (scLeafDone || !rzReady) return;
            scLeafDone = true;
            foreach (var kv in scLeafReg) rzLeaves.Add(new RzLeaf { MM = kv.Key, Orig = kv.Value });
            scLeafReg.Clear();
            RzApplyLeaves();
        }
    }
}
