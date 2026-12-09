using Godot;
using System.Collections.Generic;

namespace TNBCY
{
    // v5.109: trees, bushes and grass that look like real ones (reference photos: broad oaks with spreading limbs, palms with drooping leaflet fronds,
    // dense leafy shrubs, lush meadow grass). Runs once after MainScenery4.cs has finished (see Sg5Schedule, called from NatureInit) and builds on top of it:
    //   atlas  : a new 1024 x 1024 leaf atlas (same row layout as before, so every UV of MainScenery2 / 3 / 4 still fits): layered pointed leaves with veins,
    //            shaded from dark inside to bright outside; leaf clusters made of about 460 leaves; deep bark with fissures, cracks and lichen
    //   trees  : buttress roots, spreading limbs with leaf clumps at the tips and a ragged outline of small leaf cards on every tree shape
    //   palms  : the palm is rebuilt: ringed curved trunk, crown boss, 15 pinnate fronds made of real drooping leaflets, 3 dead fronds, fruit
    //   bushes : ragged outline of small leaf cards, and fern-like fronds poking out of the round shrubs
    //   grass  : about 12000 extra tall meadow clumps (six crossed cards each) close to the line, with patches of taller grass
    // Every step has its own try / catch, so a failure leaves the scenery of v5.104 as it was.
    public partial class Main
    {
        bool sg5Scheduled, sg5Done; int sg5Tries;
        const int Sg5S = 1024;

        // ------------------------------------------------------------------ scheduling
        void Sg5Schedule() { if (sg5Scheduled) return; sg5Scheduled = true; Sg5Wait(); }

        void Sg5Wait()
        {
            var tree = GetTree(); if (tree == null) return;
            tree.CreateTimer(1.5).Timeout += Sg5Poll;
        }

        void Sg5Poll()
        {
            try
            {
                if (!GodotObject.IsInstanceValid(this) || !IsInsideTree() || sg5Done) return;
                sg5Tries++;
                if (sg4Done && (sg4GrassMat != null || sg5Tries > 20) && scLeafMat != null && scTree != null && scBush != null) { sg5Done = true; Sg5Upgrade(); return; }
                if (sg5Tries < 300) Sg5Wait();
            }
            catch (System.Exception ex) { sg5Done = true; GD.PrintErr("Scenery v5.109: " + ex.Message); }
        }

        void Sg5Upgrade()
        {
            try { scLeafMat.AlbedoTexture = Sg5MakeAtlas(); } catch (System.Exception ex) { GD.PrintErr("Atlas v5.109 kept: " + ex.Message); }
            try { Sg5Trees(); } catch (System.Exception ex) { GD.PrintErr("Trees v5.109: " + ex.Message); }
            try { Sg5Bushes(); } catch (System.Exception ex) { GD.PrintErr("Bushes v5.109: " + ex.Message); }
            try { Sg5Grass(); } catch (System.Exception ex) { GD.PrintErr("Grass v5.109: " + ex.Message); }
            try { RefreshVisibilityAnchors(); } catch (System.Exception ex) { GD.PrintErr("Anchors v5.109: " + ex.Message); }
        }

        // ------------------------------------------------------------------ atlas (1024 x 1024)
        // rows 0-383 leaf tile, 384-703 leaf cluster (alpha), 704-895 dry blades (alpha), 896-1023 bark
        static void Sg5Put(byte[] d, int x, int y, float r, float g, float b, bool solid)
        {
            int i = (y * Sg5S + x) * 4;
            d[i] = (byte)Mathf.Clamp(Mathf.RoundToInt(r * 255f), 0, 255);
            d[i + 1] = (byte)Mathf.Clamp(Mathf.RoundToInt(g * 255f), 0, 255);
            d[i + 2] = (byte)Mathf.Clamp(Mathf.RoundToInt(b * 255f), 0, 255);
            d[i + 3] = (byte)(solid ? 255 : 0);
        }

        // leaf colour by hue 0..1: dark green, mid green, yellow-green
        static void Sg5LeafCol(float hue, out float cr, out float cg, out float cb)
        {
            if (hue < .5f)
            {
                float k = hue * 2f;
                cr = Mathf.Lerp(.08f, .22f, k); cg = Mathf.Lerp(.20f, .42f, k); cb = Mathf.Lerp(.04f, .08f, k);
            }
            else
            {
                float k = (hue - .5f) * 2f;
                cr = Mathf.Lerp(.22f, .48f, k); cg = Mathf.Lerp(.42f, .60f, k); cb = Mathf.Lerp(.08f, .14f, k);
            }
        }

        // leaf tile: layered pointed leaves with midrib, side veins and darker edges; wraps in both directions
        static void Sg5Tile(byte[] d)
        {
            const int cell = 64, cx = 16, cy = 6;
            for (int y = 0; y < 384; y++)
                for (int x = 0; x < Sg5S; x++)
                {
                    int gx = x / cell, gy = y / cell; float best = -1f; float r = .05f, g = .11f, b = .03f;
                    for (int j = -1; j <= 1; j++)
                        for (int i = -1; i <= 1; i++)
                        {
                            int ax = gx + i, ay = gy + j; int wx = ((ax % cx) + cx) % cx, wy = ((ay % cy) + cy) % cy;
                            float layer = ScH(wx, wy, 5);
                            if (layer <= best) continue;
                            float px = ax * cell + (.15f + .7f * ScH(wx, wy, 1)) * cell, py = ay * cell + (.15f + .7f * ScH(wx, wy, 2)) * cell;
                            float dx = x - px, dy = y - py;
                            float ang = ScH(wx, wy, 3) * Mathf.Tau, ca = Mathf.Cos(ang), sa = Mathf.Sin(ang);
                            float u = dx * ca + dy * sa, w = -dx * sa + dy * ca;
                            float half = 38f + 14f * ScH(wx, wy, 6);
                            float t = u / half; if (t <= -1f || t >= 1f) continue;
                            float tp = (t + 1f) * .5f;
                            float wmax = (14f + 6f * ScH(wx, wy, 7)) * Mathf.Sin(Mathf.Pi * Mathf.Pow(tp, .7f));
                            float aw = Mathf.Abs(w); if (aw >= wmax) continue;
                            best = layer;
                            float e = aw / Mathf.Max(wmax, .01f);
                            float cr, cg, cb; Sg5LeafCol(ScH(wx, wy, 4), out cr, out cg, out cb);
                            float sh = (.60f + .40f * (1f - e)) * (.85f + .25f * tp) * (.72f + .38f * layer);
                            if (e < .07f) sh *= 1.3f; else if (Mathf.Abs(Mathf.Sin((u + aw * 1.4f) * .33f)) < .10f) sh *= 1.12f;
                            if (e > .86f) sh *= .82f;
                            r = cr * sh; g = cg * sh; b = cb * sh;
                        }
                    Sg5Put(d, x, y, r, g, b, true);
                }
        }

        // leaf cluster card: about 460 pointed leaves drawn back to front, dark inside, bright on the outside and on top.
        // Painted in card units (1.25 wide, 1 high) so the leaves are not stretched on the card.
        static void Sg5Cluster(byte[] d)
        {
            const int y0 = 392, rows = 304; const float Wc = 1.25f;
            for (int y = 384; y < 704; y++)
                for (int x = 0; x < Sg5S; x++) Sg5Put(d, x, y, .07f, .16f, .04f, false);
            var rng = new RandomNumberGenerator { Seed = 29 };
            const int NL = 460;
            var lx = new float[NL]; var ly = new float[NL]; var ll = new float[NL]; var la = new float[NL]; var ld = new float[NL]; var lh = new float[NL];
            for (int k = 0; k < NL; k++)
            {
                float rr = Mathf.Sqrt(rng.Randf()) * .43f, phi = rng.Randf() * Mathf.Tau;
                lx[k] = Wc * .5f + Mathf.Cos(phi) * rr * 1.3f; ly[k] = .5f + Mathf.Sin(phi) * rr;
                ll[k] = rng.RandfRange(.075f, .135f); la[k] = rng.Randf() * Mathf.Tau;
                ld[k] = Mathf.Clamp(.15f + .55f * (rr / .43f) + .30f * rng.Randf(), 0f, 1f); lh[k] = rng.Randf();
            }
            var key = (float[])ld.Clone(); var idx = new int[NL];
            for (int k = 0; k < NL; k++) idx[k] = k;
            System.Array.Sort(key, idx);
            for (int n = 0; n < NL; n++)
            {
                int kk = idx[n];
                float L = ll[kk], W = L * .36f, ca = Mathf.Cos(la[kk]), sa = Mathf.Sin(la[kk]), R = L * .58f;
                int xa = Mathf.Max(0, Mathf.FloorToInt((lx[kk] - R) / Wc * Sg5S)), xb = Mathf.Min(Sg5S - 1, Mathf.CeilToInt((lx[kk] + R) / Wc * Sg5S));
                int ya = Mathf.Max(y0, y0 + Mathf.FloorToInt((ly[kk] - R) * rows)), yb = Mathf.Min(y0 + rows - 1, y0 + Mathf.CeilToInt((ly[kk] + R) * rows));
                float cr, cg, cb; Sg5LeafCol(lh[kk], out cr, out cg, out cb);
                for (int y = ya; y <= yb; y++)
                    for (int x = xa; x <= xb; x++)
                    {
                        float cu = (x + .5f) / Sg5S * Wc, cv = (y - y0 + .5f) / rows;
                        float dx = cu - lx[kk], dy = cv - ly[kk];
                        float u = dx * ca + dy * sa, w = -dx * sa + dy * ca;
                        float t = u / L + .5f; if (t <= 0f || t >= 1f) continue;
                        float wm = W * Mathf.Sin(Mathf.Pi * Mathf.Pow(t, .75f));
                        float aw = Mathf.Abs(w); if (aw >= wm) continue;
                        float e = aw / Mathf.Max(wm, .0001f);
                        float sh = (.50f + .62f * ld[kk]) * (.80f + .30f * (1f - e)) * (1.10f - .25f * ly[kk]);
                        if (e < .08f) sh *= 1.3f; else if (e > .88f) sh *= .8f;
                        if (t > .7f) sh *= 1.06f;
                        Sg5Put(d, x, y, cr * sh, cg * sh, cb * sh, true);
                    }
            }
        }

        // dry blades (used by the dry scrub bush): tapering, slightly curved, green at the foot and straw coloured at the tip
        static void Sg5Band(byte[] d)
        {
            const int y0 = 704, rows = 192, NB = 42;
            var rng = new RandomNumberGenerator { Seed = 31 };
            var bx = new float[NB]; var bh = new float[NB]; var bl = new float[NB]; var bt = new float[NB];
            for (int k = 0; k < NB; k++) { bx[k] = -.9f + 1.8f * rng.Randf(); bh[k] = .55f + .45f * rng.Randf(); bl[k] = (rng.Randf() - .5f) * .55f; bt[k] = rng.Randf(); }
            for (int y = 0; y < rows; y++)
                for (int x = 0; x < Sg5S; x++)
                {
                    float nx = (x + .5f) / Sg5S * 2f - 1f, t = (rows - .5f - y) / rows;
                    float r = .30f, g = .35f, b = .12f; bool solid = false;
                    for (int k = 0; k < NB; k++)
                    {
                        if (t >= bh[k]) continue;
                        float cxp = bx[k] + bl[k] * t * t, hw = Mathf.Max(.006f, .03f * (1f - t / bh[k]));
                        float off = Mathf.Abs(nx - cxp); if (off >= hw) continue;
                        solid = true;
                        float m = Mathf.Clamp(t / bh[k] * .9f + bt[k] * .3f, 0f, 1f), sh = .85f + .3f * (1f - off / hw);
                        r = Mathf.Lerp(.14f, .62f, m) * sh; g = Mathf.Lerp(.26f, .58f, m) * sh; b = Mathf.Lerp(.06f, .26f, m) * sh;
                    }
                    Sg5Put(d, x, y0 + y, r, g, b, solid);
                }
        }

        // bark: fine vertical ridges, dark fissures, cross cracks, grey-green lichen patches
        static void Sg5Bark(byte[] d)
        {
            const int y0 = 896, rows = 128;
            for (int y = 0; y < rows; y++)
                for (int x = 0; x < Sg5S; x++)
                {
                    float ridge = .5f + .5f * Mathf.Sin(x * (Mathf.Tau * 36f / Sg5S) + Mathf.Sin(y * .06f + x * .007f) * 1.5f + ScNoise(x * .03f, y * .02f, 3) * 3.5f);
                    float n2 = ScNoise(x * .18f, y * .06f, 7), n3 = ScH(x, y, 5);
                    float k = (.50f + .50f * ridge) * (.70f + .55f * n2) * (.92f + .16f * n3);
                    if (ridge < .16f) k *= .5f;
                    if (Mathf.Abs(ScNoise(x * .02f, y * .15f, 13) - .5f) < .02f) k *= .6f;
                    float m = ScNoise(x * .015f, y * .025f, 11);
                    float r = Mathf.Lerp(.38f, .52f, m), g = Mathf.Lerp(.29f, .47f, m), b = Mathf.Lerp(.21f, .40f, m);
                    if (ScNoise(x * .025f, y * .04f, 17) > .80f) { r = Mathf.Lerp(r, .55f, .45f); g = Mathf.Lerp(g, .60f, .45f); b = Mathf.Lerp(b, .42f, .45f); }
                    Sg5Put(d, x, y0 + y, r * k, g * k, b * k, true);
                }
        }

        static ImageTexture Sg5MakeAtlas()
        {
            var d = new byte[Sg5S * Sg5S * 4];
            Sg5Tile(d); Sg5Cluster(d); Sg5Band(d); Sg5Bark(d);
            var img = Image.CreateFromData(Sg5S, Sg5S, false, Image.Format.Rgba8, d);
            img.GenerateMipmaps();
            return ImageTexture.CreateFromImage(img);
        }

        // ------------------------------------------------------------------ trees
        void Sg5Trees()
        {
            for (int v = 0; v < scTree.Length; v++)
            {
                ArrayMesh m = scTree[v]; if (m == null) continue;
                if (v == 3) { Sg5Palm(m); continue; }         // 3 = palm
                Aabb bb = m.GetAabb(); int vv = v; int limbs = (v == 2 || v == 7) ? 0 : (v == 6 ? 3 : 5);   // tall narrow tree and the dense oval one have no visible limbs
                Sg4AddSurface(m, st => Sg5TreeDetail(st, bb, vv * 17 + 3, limbs, vv));
            }
        }

        static void Sg5TreeDetail(SurfaceTool st, Aabb bb, int seed, int limbs, int variant)
        {
            var rng = new RandomNumberGenerator { Seed = (ulong)seed };
            Vector3 size = bb.Size, lo = bb.Position;
            float crownR = Mathf.Max(1f, Mathf.Min(size.X, size.Z) * .5f);
            Color bark = new Color(1f, .96f, .92f);
            for (int k = 0; k < 5; k++)         // buttress roots spreading over the ground
            {
                float a = k * 1.2566f + rng.RandfRange(-.3f, .3f), rl = rng.RandfRange(.55f, .95f);
                Vector3 dir = new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a));
                ScPrism(st, dir * .15f + new Vector3(0f, .7f, 0f), dir * rl + new Vector3(0f, -.05f, 0f), .17f, .05f, 4, bark);
            }
            float h0 = lo.Y + size.Y * .30f;
            for (int k = 0; k < limbs; k++)     // spreading limbs with leaf clumps at the tips
            {
                float a = k * Mathf.Tau / limbs + rng.RandfRange(-.4f, .4f);
                Vector3 dir = new Vector3(Mathf.Cos(a) * .9f, rng.RandfRange(.35f, .7f), Mathf.Sin(a) * .9f).Normalized();
                Sg5Limb(st, rng, new Vector3(0f, h0 + rng.RandfRange(0f, size.Y * .08f), 0f), dir, crownR * rng.RandfRange(.55f, .8f),
                    Mathf.Clamp(crownR * .05f, .09f, .17f), 0, bark, Mathf.Clamp(crownR * .28f, .7f, 1.1f));
            }
            Sg5Shell(st, bb, seed + 7, variant == 2 ? 14 : 26, .5f, .40f);
        }

        // one limb of two bent segments; the first segment of a main limb may fork; a clump of leaf cards sits at the end
        static void Sg5Limb(SurfaceTool st, RandomNumberGenerator rng, Vector3 p0, Vector3 dir, float len, float r0, int depth, Color bark, float clump)
        {
            Vector3 p = p0, d = dir; float r = r0; const int segs = 2;
            for (int s = 0; s < segs; s++)
            {
                d = (d + new Vector3(rng.RandfRange(-.25f, .25f), rng.RandfRange(-.05f, .18f), rng.RandfRange(-.25f, .25f))).Normalized();
                Vector3 p1 = p + d * (len / segs); float r1 = r * .62f;
                ScPrism(st, p, p1, r, r1, depth == 0 ? 5 : 4, bark);
                p = p1; r = r1;
                if (depth == 0 && s == 0 && rng.Randf() < .8f)
                {
                    Vector3 cd = (d + new Vector3(rng.RandfRange(-.9f, .9f), rng.RandfRange(0f, .4f), rng.RandfRange(-.9f, .9f))).Normalized();
                    Sg5Limb(st, rng, p, cd, len * .6f, r * .9f, 1, bark, clump * .85f);
                }
            }
            Sg5Clump(st, rng, p, clump);
        }

        // three crossed leaf-cluster cards
        static void Sg5Clump(SurfaceTool st, RandomNumberGenerator rng, Vector3 p, float s)
        {
            for (int k = 0; k < 3; k++)
            {
                float a = rng.Randf() * Mathf.Tau + k * 1.05f;
                Vector3 ax = new Vector3(Mathf.Cos(a), rng.RandfRange(-.2f, .2f), Mathf.Sin(a)) * (s * 1.25f), ay = Vector3.Up * s;
                float lit = rng.RandfRange(.85f, 1.05f);
                Vector3 n = (Vector3.Up * .7f + new Vector3(-ax.Z, 0f, ax.X).Normalized() * .5f).Normalized();
                ScCard(st, p + new Vector3(0f, s * .2f, 0f), ax, ay, ScVB0, ScVB1, new Color(lit, lit, lit), n);
            }
        }

        // small leaf cards on the outside of the crown: a ragged, leafy outline instead of a smooth one
        static void Sg5Shell(SurfaceTool st, Aabb bb, int seed, int cards, float sizeK, float baseFrac)
        {
            var rng = new RandomNumberGenerator { Seed = (ulong)seed };
            Vector3 size = bb.Size, lo = bb.Position;
            float baseY = lo.Y + size.Y * baseFrac, top = lo.Y + size.Y;
            float cy = (baseY + top) * .5f, hy = (top - baseY) * .5f, cx = lo.X + size.X * .5f, cz = lo.Z + size.Z * .5f, hx = size.X * .5f, hz = size.Z * .5f;
            for (int k = 0; k < cards; k++)
            {
                float yy = rng.RandfRange(-.5f, 1f), ph = rng.Randf() * Mathf.Tau, rr = Mathf.Sqrt(Mathf.Max(0f, 1f - yy * yy));
                Vector3 dd = new Vector3(rr * Mathf.Cos(ph), yy, rr * Mathf.Sin(ph));
                float sh = rng.RandfRange(.98f, 1.1f);
                Vector3 p = new Vector3(cx + dd.X * hx * sh, cy + dd.Y * hy * sh, cz + dd.Z * hz * sh);
                float w = rng.RandfRange(.8f, 1.2f) * sizeK, hg = rng.RandfRange(.65f, .95f) * sizeK;
                float a = ph + 1.5708f + rng.RandfRange(-.6f, .6f);
                Vector3 ax = new Vector3(Mathf.Cos(a), rng.RandfRange(-.2f, .2f), Mathf.Sin(a)) * w;
                Vector3 ay = (Vector3.Up + dd * .5f).Normalized() * hg;
                Vector3 n = (dd * .6f + Vector3.Up * .8f).Normalized();
                float lit = (.70f + .32f * (dd.Y * .5f + .5f)) * rng.RandfRange(.92f, 1.06f);
                ScCard(st, p, ax, ay, ScVB0, ScVB1, new Color(lit, lit, lit), n);
            }
        }

        // ------------------------------------------------------------------ palm
        static void Sg5Palm(ArrayMesh m)
        {
            m.ClearSurfaces();
            Sg4AddSurface(m, st => Sg5PalmBuild(st));
        }

        static void Sg5PalmBuild(SurfaceTool st)
        {
            var rng = new RandomNumberGenerator { Seed = 303 };
            Color bark = new Color(1f, .96f, .92f), pale = new Color(.80f, .76f, .70f);
            Vector3 prev = Vector3.Zero; const int rings = 10; const float H = 8.6f;
            for (int k = 0; k < rings; k++)     // curved trunk with leaf-scar rings
            {
                float y1 = (k + 1) * H / rings;
                Vector3 nx = new Vector3(.0075f * y1 * y1, y1, 0f);
                float ra = k == 0 ? .44f : .30f - .012f * (k - 1), rb = .30f - .012f * k;
                ScPrism(st, prev, nx, ra, rb, 7, k % 2 == 0 ? bark : pale);
                prev = nx;
            }
            Color gtop = new Color(.95f, 1f, .85f), gbot = new Color(.55f, .62f, .45f);
            ScBlob(st, prev + new Vector3(0f, .15f, 0f), new Vector3(.38f, .45f, .38f), 3, 6, .1f, 301, gtop, gbot, ScVA0, ScVA1, 2f, false);
            Color ftop = new Color(1f, .75f, .30f), fbot = new Color(.60f, .38f, .15f);
            for (int k = 0; k < 6; k++)         // fruit under the crown
            {
                float a = k * 1.047f;
                Vector3 c = prev + new Vector3(Mathf.Cos(a) * .3f, -.25f, Mathf.Sin(a) * .3f);
                ScBlob(st, c, new Vector3(.17f, .2f, .17f), 3, 5, .08f, 310 + k, ftop, fbot, ScVA0, ScVA1, 1f, false);
            }
            const int nf = 15;
            for (int k = 0; k < nf; k++)        // green fronds: upper ones steep, lower ones drooping
            {
                float az = k * Mathf.Tau / nf + rng.RandfRange(-.12f, .12f);
                int cls = k % 3;
                float elev = cls == 0 ? rng.RandfRange(.85f, 1.1f) : (cls == 1 ? rng.RandfRange(.4f, .6f) : rng.RandfRange(0f, .2f));
                float len = (cls == 0 ? 3.2f : 3.9f) + rng.RandfRange(-.2f, .3f);
                float droop = cls == 0 ? .5f : (cls == 1 ? .8f : 1.1f);
                Sg5Frond(st, rng, prev, az, elev, len, droop, 13, 1.05f, new Color(.95f, 1f, .9f), false);
            }
            for (int k = 0; k < 3; k++)         // dead brown fronds hanging down
                Sg5Frond(st, rng, prev + new Vector3(0f, -.1f, 0f), k * 2.1f + .5f, -.35f, 2.4f, 1.0f, 9, .9f, new Color(.62f, .46f, .28f), true);
        }

        // pinnate frond: a curved rachis with a drooping leaflet on each side at every step. The leaflets are real geometry (three triangles each).
        static void Sg5Frond(SurfaceTool st, RandomNumberGenerator rng, Vector3 b, float az, float elev, float len, float droop, int steps, float leaf, Color tint, bool dead)
        {
            Vector3 dir = new Vector3(Mathf.Cos(az), 0f, Mathf.Sin(az)), side = new Vector3(-dir.Z, 0f, dir.X);
            Vector3 tan = (dir * Mathf.Cos(elev) + Vector3.Up * Mathf.Sin(elev)).Normalized();
            Vector3 prev = b; float seg = len / steps;
            float v0 = Mathf.Lerp(ScVA0, ScVA1, .1f), v1 = Mathf.Lerp(ScVA0, ScVA1, .9f), vm = Mathf.Lerp(v0, v1, .5f);
            Color rach = dead ? new Color(.7f, .55f, .35f) : new Color(1f, 1f, .82f);
            for (int i = 1; i <= steps; i++)
            {
                float t = (float)i / steps;
                tan = (tan + Vector3.Down * droop * t * .35f).Normalized();
                Vector3 cur = prev + tan * seg;
                ScStrip(st, prev, .05f * (1f - .5f * t), cur, .05f * (1f - .5f * t), side, ScVA0, ScVA1, rach, Vector3.Up);
                float prof = Mathf.Sin(Mathf.Pi * Mathf.Clamp(t * .92f + .04f, 0f, 1f));
                float L = leaf * (.25f + .85f * prof); if (dead) L *= .8f;
                Vector3 c = (prev + cur) * .5f;
                float w0 = .085f * (.6f + .4f * prof);
                for (int sgn = -1; sgn <= 1; sgn += 2)
                {
                    Vector3 sd = side * sgn;
                    Vector3 ld = (sd * .85f + tan * .5f + Vector3.Down * (.45f + .35f * t + (dead ? .5f : 0f))).Normalized();
                    Vector3 pa = c - tan * w0, pb = c + tan * w0;
                    Vector3 mid = c + ld * (L * .5f) + Vector3.Down * (L * .06f);
                    Vector3 pam = mid - tan * (w0 * .8f), pbm = mid + tan * (w0 * .8f);
                    Vector3 tip = c + ld * L + Vector3.Down * (L * .22f);
                    float jit = rng.RandfRange(.9f, 1.05f);
                    Color kb = new Color(tint.R * .55f * jit, tint.G * .55f * jit, tint.B * .55f * jit);
                    Color km = new Color(tint.R * .8f * jit, tint.G * .8f * jit, tint.B * .8f * jit);
                    Color kt = new Color(tint.R * jit, tint.G * jit, tint.B * jit);
                    var va = new ScVx { P = pa, N = Vector3.Up, K = kb, U = 0f, V = v0 };
                    var vb = new ScVx { P = pb, N = Vector3.Up, K = kb, U = .12f, V = v0 };
                    var vam = new ScVx { P = pam, N = Vector3.Up, K = km, U = .02f, V = vm };
                    var vbm = new ScVx { P = pbm, N = Vector3.Up, K = km, U = .10f, V = vm };
                    var vt = new ScVx { P = tip, N = Vector3.Up, K = kt, U = .06f, V = v1 };
                    ScTri(st, va, vb, vbm, false, Vector3.Zero); ScTri(st, va, vbm, vam, false, Vector3.Zero); ScTri(st, vam, vbm, vt, false, Vector3.Zero);
                }
                prev = cur;
            }
        }

        // ------------------------------------------------------------------ bushes
        void Sg5Bushes()
        {
            for (int v = 0; v < scBush.Length; v++)
            {
                ArrayMesh m = scBush[v]; if (m == null || v == 2 || v == 4) continue;      // the dry scrub and the hedge keep their shape
                Aabb bb = m.GetAabb(); int vv = v;
                Sg4AddSurface(m, st => Sg5BushDetail(st, bb, vv * 11 + 211, vv));
            }
        }

        static void Sg5BushDetail(SurfaceTool st, Aabb bb, int seed, int variant)
        {
            var rng = new RandomNumberGenerator { Seed = (ulong)seed };
            Vector3 size = bb.Size, lo = bb.Position;
            Sg5Shell(st, bb, seed, 16, .42f, .15f);
            if (variant == 0 || variant == 5)       // round shrubs get fern-like fronds poking out, like the tropical bush of the reference
            {
                float cx = lo.X + size.X * .5f, cz = lo.Z + size.Z * .5f, r = Mathf.Max(.5f, Mathf.Min(size.X, size.Z) * .5f);
                for (int k = 0; k < 6; k++)
                {
                    float az = k * Mathf.Tau / 6f + rng.RandfRange(-.3f, .3f);
                    Sg5Frond(st, rng, new Vector3(cx, lo.Y + size.Y * .35f, cz), az, rng.RandfRange(.45f, .9f), r * 1.1f + .3f, .7f, 8, .3f + r * .12f, new Color(.95f, 1f, .9f), false);
                }
            }
        }

        // ------------------------------------------------------------------ grass
        static ArrayMesh Sg5MeadowMesh(int a, int b, int c, int d2, int e, int f)
        {
            return BuildMesh(st =>
            {
                Sg4Card(st, a, 0f, .85f, 1.0f, .16f, .03f); Sg4Card(st, b, .52f, .85f, 1.05f, -.14f, -.03f);
                Sg4Card(st, c, 1.05f, .85f, .95f, .12f, .02f); Sg4Card(st, d2, 1.57f, .85f, 1.1f, -.12f, -.02f);
                Sg4Card(st, e, 2.1f, .85f, 1.0f, .14f, 0f); Sg4Card(st, f, 2.62f, .85f, 1.05f, -.10f, .02f);
            });
        }

        void Sg5Grass()
        {
            if (sg4GrassMat == null) return;
            var meadow = new ArrayMesh[] { Sg5MeadowMesh(0, 1, 2, 3, 1, 0), Sg5MeadowMesh(2, 3, 0, 1, 3, 2), Sg5MeadowMesh(1, 0, 3, 2, 7, 1) };
            var pts = ScScatterPoints(61UL, 12000, 70000, 5.0f, 90f, 4.5f, 70f, 1.1f, .5f);
            if (pts.Count == 0) return;
            var rng = new RandomNumberGenerator { Seed = 62 };
            var cells = new Dictionary<long, List<ScInst>[]>();
            foreach (var p in pts)
            {
                int kind = rng.RandiRange(0, 2);
                float s = rng.RandfRange(.85f, 1.45f);
                float hk = (.80f + .90f * ScNoise(p.X * .03f, p.Z * .03f, 5)) * rng.RandfRange(.85f, 1.2f);      // patches of taller grass
                var basis = new Basis(Vector3.Up, rng.RandfRange(0f, Mathf.Tau)) * Basis.FromScale(new Vector3(s, s * hk, s));
                Color col = new Color(rng.RandfRange(.80f, 1f), rng.RandfRange(.84f, 1f), rng.RandfRange(.62f, .95f));
                long ck = ScKey(p.X, p.Z, 450f);
                List<ScInst>[] cl; if (!cells.TryGetValue(ck, out cl)) { cl = ScLists(3); cells[ck] = cl; }
                cl[kind].Add(new ScInst { T = new Transform3D(basis, p), C = col });
            }
            foreach (var kv in cells)
                for (int kd = 0; kd < 3; kd++) ScSpawn(meadow[kd], sg4GrassMat, kv.Value[kd], 280f, true);
            if (scLeafReg.Count > 0) { scLeafDone = false; ScRegisterLeaves(); }      // the new clumps follow the season colours too
        }
    }
}
