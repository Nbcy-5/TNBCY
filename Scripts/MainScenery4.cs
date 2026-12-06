using Godot;
using System.Collections.Generic;

namespace TNBCY
{
    // v5.104: more realistic trees, bushes, grass and stones. Everything is done on top of the scenery of MainScenery2.cs / MainScenery3.cs, which stays as it is:
    //   leaves : a new 512 x 512 leaf atlas (pointed leaves with veins and depth shading, a denser leaf-cluster card, bark with ridges and lichen) replaces the old one
    //   trees  : every tree shape gets a root flare and about 30 extra leaf cards spread over the crown (palm excluded); bushes get about 12
    //   grass  : new tuft / weed / wild-flower cards from a 1024 x 1024 atlas. If Assets/Nature/grass_atlas.png exists (photo atlas made from the reference
    //            models) it is used, otherwise the same layout is painted in code, so nothing can be missing. The old grass clumps get the new cards too,
    //            and about 6500 more tufts, weeds and flowers stand close to the line (5.2 m or more from any track, away from the stations)
    //   stones : granite texture with strata, cracks and lichen, plus about 800 small stones and boulders beside the line
    // It runs once, about a second after the scenery exists (see Sg4Schedule, called from NatureInit). Any failure leaves the old scenery as it was.
    public partial class Main
    {
        bool sg4Scheduled, sg4Done; int sg4Tries; StandardMaterial3D sg4GrassMat;
        ArrayMesh[] sg4Tuft, sg4Weed, sg4Flower;

        // ------------------------------------------------------------------ scheduling
        void Sg4Schedule() { if (sg4Scheduled) return; sg4Scheduled = true; Sg4Wait(); }

        void Sg4Wait()
        {
            var tree = GetTree(); if (tree == null) return;
            tree.CreateTimer(1.0).Timeout += Sg4Poll;
        }

        void Sg4Poll()
        {
            try
            {
                if (!GodotObject.IsInstanceValid(this) || !IsInsideTree() || sg4Done) return;
                sg4Tries++;
                if (scLeafMat != null && scTree != null && scBush != null && scRock != null && scGrass != null) { sg4Done = true; Sg4Upgrade(); return; }
                if (sg4Tries < 240) Sg4Wait();
            }
            catch (System.Exception ex) { sg4Done = true; GD.PrintErr("Scenery v5.104: " + ex.Message); }
        }

        void Sg4Upgrade()
        {
            try { scLeafMat.AlbedoTexture = Sg4MakeLeafAtlas(); } catch (System.Exception ex) { GD.PrintErr("Leaf atlas kept: " + ex.Message); }
            try { if (scRockMat != null) scRockMat.AlbedoTexture = Sg4MakeRock(); } catch (System.Exception ex) { GD.PrintErr("Rock texture kept: " + ex.Message); }
            try { Sg4TreeBush(); } catch (System.Exception ex) { GD.PrintErr("Tree detail: " + ex.Message); }
            try { Sg4Grass(); } catch (System.Exception ex) { GD.PrintErr("Grass v5.104: " + ex.Message); }
            try { Sg4Stones(); } catch (System.Exception ex) { GD.PrintErr("Stones: " + ex.Message); }
            try { RefreshVisibilityAnchors(); } catch (System.Exception ex) { GD.PrintErr("Anchors: " + ex.Message); }
        }

        // ------------------------------------------------------------------ mesh helpers
        // adds one more surface to an existing mesh (every MultiMesh that uses the mesh shows it at once)
        static void Sg4AddSurface(ArrayMesh m, System.Action<SurfaceTool> build)
        {
            if (m == null) return;
            var st = new SurfaceTool(); st.Begin(Mesh.PrimitiveType.Triangles);
            build(st);
            st.Commit(m);
        }

        // extra leaf cards spread over the crown (an ellipsoid inside the mesh bounds) and, for trees, a root flare
        static void Sg4Crown(SurfaceTool st, Aabb bb, int seed, int cards, float sizeK, bool tree)
        {
            var rng = new RandomNumberGenerator { Seed = (ulong)seed };
            Vector3 size = bb.Size, lo = bb.Position;
            float baseY = tree ? lo.Y + size.Y * .38f : lo.Y + size.Y * .12f;
            float top = lo.Y + size.Y;
            float cy = (baseY + top) * .5f, hy = (top - baseY) * .5f;
            float cx = lo.X + size.X * .5f, cz = lo.Z + size.Z * .5f, hx = size.X * .5f, hz = size.Z * .5f;
            if (tree) ScPrism(st, new Vector3(0f, -.1f, 0f), new Vector3(0f, .75f, 0f), .62f, .36f, 7, new Color(1f, .96f, .92f));
            for (int k = 0; k < cards; k++)
            {
                float yy = rng.RandfRange(tree ? -.55f : -.25f, 1f);
                float ph = rng.Randf() * Mathf.Tau, rr = Mathf.Sqrt(Mathf.Max(0f, 1f - yy * yy));
                Vector3 d = new Vector3(rr * Mathf.Cos(ph), yy, rr * Mathf.Sin(ph));
                float sh = rng.RandfRange(.80f, 1.0f);
                Vector3 p = new Vector3(cx + d.X * hx * sh, cy + d.Y * hy * sh, cz + d.Z * hz * sh);
                float w = rng.RandfRange(.75f, 1.2f) * sizeK, hg = rng.RandfRange(.6f, .95f) * sizeK;
                float a = ph + 1.5708f + rng.RandfRange(-.5f, .5f);
                Vector3 ax = new Vector3(Mathf.Cos(a), rng.RandfRange(-.15f, .15f), Mathf.Sin(a)) * w;
                Vector3 ay = (Vector3.Up + d * .45f).Normalized() * hg;
                Vector3 n = (d * .6f + Vector3.Up * .8f).Normalized();
                float lit = (.66f + .34f * (d.Y * .5f + .5f)) * rng.RandfRange(.9f, 1.05f);
                ScCard(st, p, ax, ay, ScVB0, ScVB1, new Color(lit, lit, lit), n);
            }
        }

        void Sg4TreeBush()
        {
            for (int v = 0; v < scTree.Length; v++)
            {
                ArrayMesh m = scTree[v]; if (m == null || v == 3) continue;       // 3 = palm: its fronds stay as they are
                Aabb bb = m.GetAabb(); int vv = v; float k = v == 2 ? .75f : 1f; int n = v == 2 ? 20 : 30;
                Sg4AddSurface(m, st => Sg4Crown(st, bb, vv * 13 + 5, n, k, true));
            }
            for (int v = 0; v < scBush.Length; v++)
            {
                ArrayMesh m = scBush[v]; if (m == null) continue;
                Aabb bb = m.GetAabb(); int vv = v;
                Sg4AddSurface(m, st => Sg4Crown(st, bb, vv * 7 + 101, 12, .55f, false));
            }
        }

        // ------------------------------------------------------------------ grass, weeds and flowers
        // atlas cell i: column i / 4, row i % 4 (each 512 x 256). 0-3 grass, 4-6 wild flowers, 7 dry weeds. The base of the plant is at the bottom of the cell.
        static void Sg4Card(SurfaceTool st, int cell, float yaw, float halfW, float h, float bend, float off)
        {
            float u0 = (cell / 4) * .5f + .004f, u1 = (cell / 4) * .5f + .496f;
            float v0 = (cell % 4) * .25f + .003f, v1 = (cell % 4) * .25f + .247f;
            Vector3 dir = new Vector3(Mathf.Cos(yaw), 0f, Mathf.Sin(yaw)), nrm = new Vector3(-dir.Z, 0f, dir.X);
            Vector3 c0 = nrm * off;
            for (int s = 0; s < 2; s++)         // two segments: the top leans over a little
            {
                float ta = s * .5f, tb = (s + 1) * .5f;
                Vector3 pa = c0 + Vector3.Up * (h * ta) + nrm * (bend * ta * ta), pb = c0 + Vector3.Up * (h * tb) + nrm * (bend * tb * tb);
                float ka = Mathf.Lerp(.55f, 1f, ta), kb = Mathf.Lerp(.55f, 1f, tb);
                var A = new ScVx { P = pa - dir * halfW, N = Vector3.Up, K = new Color(ka, ka, ka), U = u0, V = Mathf.Lerp(v1, v0, ta) };
                var B = new ScVx { P = pa + dir * halfW, N = Vector3.Up, K = new Color(ka, ka, ka), U = u1, V = Mathf.Lerp(v1, v0, ta) };
                var C = new ScVx { P = pb + dir * halfW, N = Vector3.Up, K = new Color(kb, kb, kb), U = u1, V = Mathf.Lerp(v1, v0, tb) };
                var D = new ScVx { P = pb - dir * halfW, N = Vector3.Up, K = new Color(kb, kb, kb), U = u0, V = Mathf.Lerp(v1, v0, tb) };
                ScTri(st, A, B, C, false, Vector3.Zero); ScTri(st, A, C, D, false, Vector3.Zero);
            }
        }

        static ArrayMesh Sg4TuftMesh(int a, int b, int c)
        {
            return BuildMesh(st => { Sg4Card(st, a, 0f, .75f, .8f, .14f, .03f); Sg4Card(st, b, 1.05f, .75f, .8f, -.12f, -.03f); Sg4Card(st, c, 2.1f, .75f, .8f, .10f, 0f); });
        }
        static ArrayMesh Sg4WeedMesh(int a, int b, int c)
        {
            return BuildMesh(st => { Sg4Card(st, a, 0f, .55f, .55f, .10f, .02f); Sg4Card(st, b, 1.05f, .55f, .55f, -.10f, -.02f); Sg4Card(st, c, 2.1f, .55f, .55f, .08f, 0f); });
        }
        static ArrayMesh Sg4FlowerMesh(int a)
        {
            return BuildMesh(st => { Sg4Card(st, a, 0f, .6f, .8f, .10f, .02f); Sg4Card(st, a, 1.05f, .6f, .8f, -.10f, -.02f); Sg4Card(st, a, 2.1f, .6f, .8f, .08f, 0f); });
        }

        void Sg4Grass()
        {
            Texture2D tex = null;
            try { if (ResourceLoader.Exists("res://Assets/Nature/grass_atlas.png")) tex = GD.Load<Texture2D>("res://Assets/Nature/grass_atlas.png"); } catch { }
            if (tex == null) tex = Sg4MakeGrassAtlas();
            sg4GrassMat = new StandardMaterial3D
            {
                AlbedoTexture = tex, VertexColorUseAsAlbedo = true, Roughness = 1f, Metallic = 0f,
                Transparency = BaseMaterial3D.TransparencyEnum.AlphaScissor, AlphaScissorThreshold = .38f, CullMode = BaseMaterial3D.CullModeEnum.Disabled,
                TextureFilter = BaseMaterial3D.TextureFilterEnum.LinearWithMipmapsAnisotropic
            };
            sg4Tuft = new ArrayMesh[] { Sg4TuftMesh(0, 1, 2), Sg4TuftMesh(1, 3, 0), Sg4TuftMesh(2, 0, 3), Sg4TuftMesh(3, 2, 1) };
            sg4Weed = new ArrayMesh[] { Sg4WeedMesh(7, 2, 7), Sg4WeedMesh(3, 7, 2) };
            sg4Flower = new ArrayMesh[] { Sg4FlowerMesh(4), Sg4FlowerMesh(5), Sg4FlowerMesh(6) };

            // the old grass clumps of MainScenery2 get the new cards and the new material
            scGrass.ClearSurfaces();
            Sg4AddSurface(scGrass, st => { Sg4Card(st, 0, 0f, .75f, .8f, .14f, .03f); Sg4Card(st, 1, 1.05f, .75f, .8f, -.12f, -.03f); Sg4Card(st, 3, 2.1f, .75f, .8f, .10f, 0f); });
            var kids = GetChildren();
            for (int i = 0; i < kids.Count; i++)
            {
                var mi = kids[i] as MultiMeshInstance3D;
                if (mi == null || !GodotObject.IsInstanceValid(mi) || mi.Multimesh == null) continue;
                if (mi.Multimesh.Mesh == scGrass) mi.MaterialOverride = sg4GrassMat;
            }

            // new tufts, weeds and flowers close to the line
            var pts = ScScatterPoints(51UL, 6500, 60000, 5.2f, 90f, 5f, 85f, 1.5f, .35f);
            if (pts.Count == 0) return;
            var rng = new RandomNumberGenerator { Seed = 52 };
            var cells = new Dictionary<long, List<ScInst>[]>();
            foreach (var p in pts)
            {
                float h = rng.Randf(); int kind;
                if (h < .66f) kind = rng.RandiRange(0, 3);
                else if (h < .80f) kind = 4 + rng.RandiRange(0, 1);
                else kind = 6 + rng.RandiRange(0, 2);
                float s = kind >= 6 ? rng.RandfRange(.6f, 1.0f) : rng.RandfRange(.6f, 1.1f);
                var basis = new Basis(Vector3.Up, rng.RandfRange(0f, Mathf.Tau)) * Basis.FromScale(new Vector3(s, s * rng.RandfRange(.75f, 1.35f), s));
                Color col = kind >= 6 ? new Color(1f, 1f, 1f) : new Color(rng.RandfRange(.82f, 1f), rng.RandfRange(.84f, 1f), rng.RandfRange(.62f, .95f));
                long ck = ScKey(p.X, p.Z, 450f);
                List<ScInst>[] cl; if (!cells.TryGetValue(ck, out cl)) { cl = ScLists(9); cells[ck] = cl; }
                cl[kind].Add(new ScInst { T = new Transform3D(basis, p), C = col });
            }
            foreach (var kv in cells)
                for (int kd = 0; kd < 9; kd++)
                {
                    ArrayMesh mesh = kd < 4 ? sg4Tuft[kd] : (kd < 6 ? sg4Weed[kd - 4] : sg4Flower[kd - 6]);
                    ScSpawn(mesh, sg4GrassMat, kv.Value[kd], kd >= 6 ? 150f : 230f, kd < 6);      // flowers keep their own colours in every season
                }
            if (scLeafReg.Count > 0) { scLeafDone = false; ScRegisterLeaves(); }      // the new tufts follow the season colours too
        }

        void Sg4Stones()
        {
            if (scRock == null || scRockMat == null) return;
            var pts = ScScatterPoints(41UL, 800, 40000, 6f, 90f, 6f, 70f, 2.0f, .3f);
            if (pts.Count == 0) return;
            var rng = new RandomNumberGenerator { Seed = 42 };
            var cells = new Dictionary<long, List<ScInst>[]>();
            foreach (var p in pts)
            {
                int rv = rng.RandiRange(0, 2);
                float s = rng.Randf() < .12f ? rng.RandfRange(.8f, 1.5f) : rng.RandfRange(.22f, .65f);
                var basis = new Basis(Vector3.Up, rng.RandfRange(0f, Mathf.Tau)) * Basis.FromScale(new Vector3(s * rng.RandfRange(1f, 1.4f), s * rng.RandfRange(.7f, 1.1f), s * rng.RandfRange(1f, 1.4f)));
                long ck = ScKey(p.X, p.Z, 450f);
                List<ScInst>[] cl; if (!cells.TryGetValue(ck, out cl)) { cl = ScLists(3); cells[ck] = cl; }
                cl[rv].Add(new ScInst { T = new Transform3D(basis, p), C = ScRockCol(p) });
            }
            foreach (var kv in cells)
                for (int rk = 0; rk < 3; rk++) ScSpawn(scRock[rk], scRockMat, kv.Value[rk], 380f, false);
        }

        // ------------------------------------------------------------------ painting (all in code)
        static void Sg4Set(byte[] d, int S, int x, int y, Color c, float a)
        {
            int i = (y * S + x) * 4;
            d[i] = (byte)Mathf.Clamp(Mathf.RoundToInt(c.R * 255f), 0, 255);
            d[i + 1] = (byte)Mathf.Clamp(Mathf.RoundToInt(c.G * 255f), 0, 255);
            d[i + 2] = (byte)Mathf.Clamp(Mathf.RoundToInt(c.B * 255f), 0, 255);
            d[i + 3] = (byte)(a > .5f ? 255 : 0);
        }
        static Color Sg4Shade(Color c, float k) { return new Color(c.R * k, c.G * k, c.B * k); }

        // leaf tile (rows 0-191): pointed leaves with a midrib and side veins, tiles seamlessly
        static Color Sg4LeafTile(int x, int y)
        {
            const int cell = 32, cx = 16, cy = 6;
            int gx = x / cell, gy = y / cell; float bestK = 0f; Color col = new Color(.04f, .10f, .03f);
            for (int j = -1; j <= 1; j++)
                for (int i = -1; i <= 1; i++)
                {
                    int ax = gx + i, ay = gy + j; int wx = ((ax % cx) + cx) % cx, wy = ((ay % cy) + cy) % cy;
                    float px = ax * cell + (.2f + .6f * ScH(wx, wy, 1)) * cell, py = ay * cell + (.2f + .6f * ScH(wx, wy, 2)) * cell;
                    float dx = x - px, dy = y - py;
                    float ang = ScH(wx, wy, 3) * Mathf.Pi, ca = Mathf.Cos(ang), sa = Mathf.Sin(ang);
                    float u = dx * ca + dy * sa, w = -dx * sa + dy * ca;
                    float r = u / 24f; if (r * r >= 1f) continue;
                    float wmax = 8.5f * (1f - r * r), aw = Mathf.Abs(w); if (aw >= wmax) continue;
                    float k = 1f - aw / wmax;
                    if (k > bestK)
                    {
                        bestK = k;
                        Color bc = new Color(.12f, .28f, .06f).Lerp(new Color(.40f, .56f, .16f), ScH(wx, wy, 4));
                        float sh = .58f + .55f * k;
                        if (aw < 1.0f) sh *= 1.3f; else if (Mathf.Abs(Mathf.Sin((u + aw * 1.3f) * .62f)) < .07f) sh *= 1.14f;
                        col = Sg4Shade(bc, sh);
                    }
                }
            return col;
        }

        // leaf cluster card (alpha): about 96 pointed leaves, brighter on top and on the outside, darker inside and underneath
        static void Sg4Cluster(byte[] d, int S, int y0, int rows)
        {
            var rng = new RandomNumberGenerator { Seed = 17 };
            const int NL = 96;
            var lx = new float[NL]; var ly = new float[NL]; var la = new float[NL]; var lb = new float[NL]; var lc = new float[NL]; var ls = new float[NL]; var lt = new float[NL];
            for (int k = 0; k < NL; k++)
            {
                float r = Mathf.Sqrt(rng.Randf()) * .82f, phi = rng.Randf() * Mathf.Tau, ang = phi + (rng.Randf() - .5f) * 1.5f;
                lx[k] = r * Mathf.Cos(phi); ly[k] = r * Mathf.Sin(phi) * .95f; lc[k] = Mathf.Cos(ang); ls[k] = Mathf.Sin(ang);
                la[k] = .15f + .09f * rng.Randf(); lb[k] = .05f + .03f * rng.Randf(); lt[k] = rng.Randf();
            }
            for (int y = 0; y < rows; y++)
                for (int x = 0; x < S; x++)
                {
                    float nx = (x + .5f) / S * 2f - 1f, ny = (y + .5f) / rows * 2f - 1f;
                    Color col = new Color(.10f, .22f, .06f); float alpha = 0f;
                    for (int k = 0; k < NL; k++)
                    {
                        float dx = nx - lx[k], dy = ny - ly[k];
                        if (dx * dx + dy * dy > la[k] * la[k] * 1.05f) continue;
                        float u = dx * lc[k] + dy * ls[k], w = -dx * ls[k] + dy * lc[k];
                        float r = u / la[k]; if (r * r >= 1f) continue;
                        float wmax = lb[k] * (1f - r * r), aw = Mathf.Abs(w); if (aw >= wmax) continue;
                        float e = aw / wmax;
                        alpha = 1f;
                        Color bc = new Color(.10f, .26f, .06f).Lerp(new Color(.44f, .60f, .16f), lt[k]);
                        float sh = (.62f + .5f * (1f - e)) * (.74f + .36f * k / NL) * (1f - .14f * ny);
                        if (aw < wmax * .12f) sh *= 1.25f;
                        col = Sg4Shade(bc, sh);
                    }
                    Sg4Set(d, S, x, y0 + y, col, alpha);
                }
        }

        // simple dry blades (rows 352-447), used by the dry scrub bush
        static void Sg4GrassBand(byte[] d, int S, int y0, int rows)
        {
            var rng = new RandomNumberGenerator { Seed = 23 };
            const int NB = 26;
            var bx = new float[NB]; var bh = new float[NB]; var bl = new float[NB]; var bt = new float[NB];
            for (int k = 0; k < NB; k++) { bx[k] = -.9f + 1.8f * rng.Randf(); bh[k] = .55f + .45f * rng.Randf(); bl[k] = (rng.Randf() - .5f) * .5f; bt[k] = rng.Randf(); }
            for (int y = 0; y < rows; y++)
                for (int x = 0; x < S; x++)
                {
                    float nx = (x + .5f) / S * 2f - 1f, t = (rows - .5f - y) / rows;
                    Color col = new Color(.30f, .35f, .12f); float alpha = 0f;
                    for (int k = 0; k < NB; k++)
                    {
                        if (t >= bh[k]) continue;
                        float cxp = bx[k] + bl[k] * t * t, hw = Mathf.Max(.008f, .035f * (1f - t / bh[k]));
                        if (Mathf.Abs(nx - cxp) >= hw) continue;
                        alpha = 1f;
                        col = new Color(.16f, .26f, .07f).Lerp(new Color(.66f, .62f, .28f), Mathf.Clamp(t / bh[k] * .9f + bt[k] * .3f, 0f, 1f));
                    }
                    Sg4Set(d, S, x, y0 + y, col, alpha);
                }
        }

        // bark (rows 448-511): vertical ridges, dark crevices, grey-green lichen patches
        static void Sg4Bark(byte[] d, int S, int y0, int rows)
        {
            for (int y = 0; y < rows; y++)
                for (int x = 0; x < S; x++)
                {
                    float ridge = .5f + .5f * Mathf.Sin(x * (Mathf.Tau * 18f / S) + Mathf.Sin(y * .11f + x * .013f) * 1.4f + ScNoise(x * .06f, y * .04f, 3) * 3f);
                    float n2 = ScNoise(x * .35f, y * .12f, 7), n3 = ScH(x, y, 5);
                    float k = (.50f + .50f * ridge) * (.72f + .5f * n2) * (.93f + .14f * n3);
                    if (ridge < .14f) k *= .55f;
                    Color c = new Color(.40f, .31f, .23f).Lerp(new Color(.52f, .47f, .40f), ScNoise(x * .03f, y * .05f, 11));
                    if (ScNoise(x * .05f, y * .08f, 17) > .80f) c = c.Lerp(new Color(.55f, .60f, .42f), .45f);
                    Sg4Set(d, S, x, y0 + y, Sg4Shade(c, k), 1f);
                }
        }

        // same row layout as the old 256 x 256 atlas (leaf tile / cluster / grass / bark), doubled in size, so every UV of MainScenery2 / 3 still fits
        static ImageTexture Sg4MakeLeafAtlas()
        {
            const int S = 512; var d = new byte[S * S * 4];
            for (int y = 0; y < 192; y++)
                for (int x = 0; x < S; x++) Sg4Set(d, S, x, y, Sg4LeafTile(x, y), 1f);
            Sg4Cluster(d, S, 192, 160);
            Sg4GrassBand(d, S, 352, 96);
            Sg4Bark(d, S, 448, 64);
            var img = Image.CreateFromData(S, S, false, Image.Format.Rgba8, d);
            img.GenerateMipmaps();
            return ImageTexture.CreateFromImage(img);
        }

        static ImageTexture Sg4MakeRock()
        {
            const int S = 256; var d = new byte[S * S * 3];
            for (int y = 0; y < S; y++)
                for (int x = 0; x < S; x++)
                {
                    float n = ScNoise(x * .03f, y * .03f, 11) * .42f + ScNoise(x * .11f, y * .11f, 13) * .30f + ScNoise(x * .37f, y * .37f, 17) * .18f + ScH(x, y, 19) * .10f;
                    float strata = .5f + .5f * Mathf.Sin(y * .07f + ScNoise(x * .02f, y * .02f, 23) * 7f);
                    Color c = new Color(.52f, .47f, .43f).Lerp(new Color(.64f, .51f, .45f), ScNoise(x * .02f, y * .02f, 19));
                    float k = (.62f + .70f * n) * (.86f + .22f * strata);
                    if (Mathf.Abs(ScNoise(x * .045f, y * .045f, 29) - .5f) < .016f) k *= .42f;
                    float sp = ScH(x, y, 37); if (sp > .96f) k *= .45f; else if (sp < .025f) k *= 1.5f;
                    if (ScNoise(x * .06f, y * .06f, 31) > .74f) c = c.Lerp(new Color(.50f, .56f, .34f), .55f);
                    int i = (y * S + x) * 3;
                    d[i] = (byte)Mathf.Clamp(Mathf.RoundToInt(c.R * k * 255f), 0, 255);
                    d[i + 1] = (byte)Mathf.Clamp(Mathf.RoundToInt(c.G * k * 255f), 0, 255);
                    d[i + 2] = (byte)Mathf.Clamp(Mathf.RoundToInt(c.B * k * 255f), 0, 255);
                }
            var img = Image.CreateFromData(S, S, false, Image.Format.Rgb8, d);
            img.GenerateMipmaps();
            return ImageTexture.CreateFromImage(img);
        }

        // ---- grass atlas painted in code (fallback when Assets/Nature/grass_atlas.png is not there); cell origin (cx, cy), local size 512 x 256
        static void Sg4Px(byte[] d, int cx, int cy, int lx, int ly, Color c)
        {
            if (lx < 0 || ly < 0 || lx >= 512 || ly >= 256) return;
            int i = ((cy + ly) * 1024 + cx + lx) * 4;
            d[i] = (byte)Mathf.Clamp(Mathf.RoundToInt(c.R * 255f), 0, 255);
            d[i + 1] = (byte)Mathf.Clamp(Mathf.RoundToInt(c.G * 255f), 0, 255);
            d[i + 2] = (byte)Mathf.Clamp(Mathf.RoundToInt(c.B * 255f), 0, 255);
            d[i + 3] = 255;
        }

        static void Sg4Dot(byte[] d, int cx, int cy, float x, float y, float r, Color c)
        {
            int ri = Mathf.CeilToInt(r), xi = Mathf.RoundToInt(x), yi = Mathf.RoundToInt(y);
            for (int dy = -ri; dy <= ri; dy++)
                for (int dx = -ri; dx <= ri; dx++)
                    if (dx * dx + dy * dy <= r * r) Sg4Px(d, cx, cy, xi + dx, yi + dy, c);
        }

        static void Sg4Blade(byte[] d, int cx, int cy, float bx, float h, float lean, float arch, float w, Color c0, Color c1)
        {
            int n = (int)(h * 1.6f) + 2;
            for (int k = 0; k <= n; k++)
            {
                float s = (float)k / n;
                float x = bx + lean * s * s + arch * Mathf.Sin(s * Mathf.Pi), y = 255f - h * s;
                Sg4Dot(d, cx, cy, x, y, w * (1f - .88f * s) * .5f + .55f, c0.Lerp(c1, Mathf.Sqrt(s)));
            }
        }

        static void Sg4Leaf(byte[] d, int cx, int cy, float x0, float y0, float ang, float len, float wid, Color c0, Color c1)
        {
            float dx = Mathf.Sin(ang), dy = -Mathf.Cos(ang), px = -dy, py = dx;
            int n = (int)(len * 1.4f) + 2;
            for (int k = 0; k <= n; k++)
            {
                float s = (float)k / n, hw = wid * .5f * Mathf.Sin(s * Mathf.Pi);
                float x = x0 + dx * len * s, y = y0 + dy * len * s;
                Color c = c0.Lerp(c1, s);
                for (float t = -hw; t <= hw; t += .7f)
                {
                    float sh = Mathf.Abs(t) < hw * .12f ? 1.25f : (.80f + .25f * (1f - Mathf.Abs(t) / Mathf.Max(hw, .01f)));
                    Sg4Dot(d, cx, cy, x + px * t, y + py * t, .9f, Sg4Shade(c, sh));
                }
            }
        }

        static void Sg4Bloom(byte[] d, int cx, int cy, float x, float y, float r, Color pc, Color mid, int petals)
        {
            for (int k = 0; k < petals; k++)
            {
                float a = Mathf.Tau * k / petals + x * .05f;
                Sg4Dot(d, cx, cy, x + Mathf.Cos(a) * r * .62f, y + Mathf.Sin(a) * r * .62f, r * .52f, Sg4Shade(pc, k % 2 == 0 ? 1f : .86f));
            }
            Sg4Dot(d, cx, cy, x, y, r * .38f, mid);
        }

        static void Sg4GrassCell(byte[] d, int cx, int cy, int seed, int blades, float hMin, float hMax, float spread, float leanMax, float archMax, float wMin, float wMax, Color baseC, Color tipA, Color tipB, int heads)
        {
            var rng = new RandomNumberGenerator { Seed = (ulong)seed };
            for (int k = 0; k < blades; k++)
            {
                float bx = 256f + (rng.Randf() - .5f) * spread, h = rng.RandfRange(hMin, hMax);
                float lean = (bx - 256f) / spread * 2f * leanMax + (rng.Randf() - .5f) * leanMax * .7f;
                Sg4Blade(d, cx, cy, bx, h, lean, (rng.Randf() - .5f) * archMax, rng.RandfRange(wMin, wMax), baseC, tipA.Lerp(tipB, rng.Randf()));
            }
            for (int k = 0; k < heads; k++)
            {
                float bx = 256f + (rng.Randf() - .5f) * spread, h = rng.RandfRange(hMax * .72f, 246f);
                float lean = (bx - 256f) / spread * 2f * leanMax * .6f;
                Sg4Blade(d, cx, cy, bx, h, lean, 0f, 2.6f, new Color(.30f, .30f, .12f), new Color(.48f, .42f, .20f));
                float ex = bx + lean, ey = 255f - h;
                for (int j = 0; j < 22; j++)
                {
                    float f = 1f - j / 26f, sx = (j % 2 == 0 ? -1f : 1f) * 2.4f * f, v = .8f + .3f * rng.Randf();
                    Sg4Dot(d, cx, cy, ex + sx, ey + j * 1.7f, 2.4f * f + .8f, new Color(.62f * v, .55f * v, .28f * v));
                }
            }
        }

        static void Sg4FlowerCell(byte[] d, int cx, int cy, int seed, int stems, Color p1, Color p2, Color mid, int petals)
        {
            var rng = new RandomNumberGenerator { Seed = (ulong)seed };
            Sg4GrassCell(d, cx, cy, seed + 1, 22, 70f, 150f, 360f, 70f, 30f, 3.5f, 6f, new Color(.10f, .20f, .05f), new Color(.34f, .50f, .15f), new Color(.46f, .60f, .20f), 0);
            for (int k = 0; k < 5; k++)
                Sg4Leaf(d, cx, cy, 256f + (rng.Randf() - .5f) * 150f, 254f, (rng.Randf() - .5f) * 2.2f, rng.RandfRange(50f, 90f), rng.RandfRange(14f, 22f), new Color(.12f, .24f, .06f), new Color(.30f, .46f, .14f));
            for (int k = 0; k < stems; k++)
            {
                float bx = 256f + (rng.Randf() - .5f) * 330f, h = rng.RandfRange(110f, 235f);
                float lean = (bx - 256f) / 330f * 70f + (rng.Randf() - .5f) * 40f;
                Sg4Blade(d, cx, cy, bx, h, lean, 0f, 3f, new Color(.12f, .24f, .06f), new Color(.26f, .42f, .12f));
                Sg4Bloom(d, cx, cy, bx + lean, 255f - h, rng.RandfRange(9f, 14f), rng.Randf() < .5f ? p1 : p2, mid, petals);
            }
        }

        static ImageTexture Sg4MakeGrassAtlas()
        {
            const int S = 1024; var d = new byte[S * S * 4];
            for (int i = 0; i < S * S; i++) { d[i * 4] = 78; d[i * 4 + 1] = 92; d[i * 4 + 2] = 40; d[i * 4 + 3] = 0; }
            Sg4GrassCell(d, 0, 0, 101, 56, 110f, 232f, 380f, 120f, 34f, 4.5f, 8f, new Color(.08f, .16f, .04f), new Color(.36f, .54f, .14f), new Color(.52f, .66f, .20f), 3);
            Sg4GrassCell(d, 0, 256, 202, 50, 130f, 244f, 330f, 90f, 24f, 4f, 7f, new Color(.11f, .19f, .05f), new Color(.46f, .62f, .20f), new Color(.60f, .68f, .28f), 9);
            Sg4GrassCell(d, 0, 512, 303, 38, 120f, 232f, 360f, 160f, 80f, 5f, 9f, new Color(.09f, .18f, .04f), new Color(.28f, .44f, .11f), new Color(.40f, .55f, .16f), 2);
            Sg4GrassCell(d, 0, 768, 404, 46, 100f, 236f, 380f, 110f, 40f, 3.5f, 6f, new Color(.28f, .22f, .09f), new Color(.72f, .62f, .30f), new Color(.60f, .50f, .22f), 11);
            Sg4FlowerCell(d, 512, 0, 505, 9, new Color(.98f, .82f, .10f), new Color(.95f, .70f, .08f), new Color(.80f, .45f, .05f), 6);
            Sg4FlowerCell(d, 512, 256, 606, 10, new Color(.96f, .96f, .98f), new Color(.50f, .60f, .95f), new Color(.90f, .80f, .20f), 5);
            Sg4FlowerCell(d, 512, 512, 707, 8, new Color(.97f, .45f, .08f), new Color(.80f, .30f, .60f), new Color(.30f, .15f, .05f), 6);
            Sg4GrassCell(d, 512, 768, 808, 36, 90f, 220f, 380f, 120f, 40f, 3.5f, 6f, new Color(.28f, .24f, .10f), new Color(.62f, .54f, .26f), new Color(.50f, .44f, .20f), 8);
            var rng = new RandomNumberGenerator { Seed = 909 };
            for (int k = 0; k < 6; k++)
                Sg4Leaf(d, 512, 768, 256f + (rng.Randf() - .5f) * 160f, 254f, (rng.Randf() - .5f) * 2.4f, rng.RandfRange(55f, 100f), rng.RandfRange(14f, 24f), new Color(.30f, .26f, .10f), new Color(.55f, .48f, .22f));
            var img = Image.CreateFromData(S, S, false, Image.Format.Rgba8, d);
            img.GenerateMipmaps();
            return ImageTexture.CreateFromImage(img);
        }
    }
}
