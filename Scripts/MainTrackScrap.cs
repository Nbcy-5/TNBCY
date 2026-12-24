using Godot;
using System.Collections.Generic;

namespace TNBCY
{
    // Railway yard clutter on empty ground: old sleeper stacks, spare rails, ballast heaps, drums, bushes and grass.
    //  - beside Track 1 (left of d0) from the platform end through the throat,
    //  - under the metro flyover, outside the outermost track on both sides.
    // Nothing is placed closer than 3.2 m to any track.
    public partial class BushAuto
    {
        double scrapAcc;
        public override void _PhysicsProcess(double delta)
        {
            scrapAcc += delta;
            if (scrapAcc < 1.0) return;
            scrapAcc = 0;
            var m = GetTree()?.CurrentScene as Main;
            if (m != null) Step("Trackside clutter", () => m.ScrapTick());
        }
    }

    public partial class Main
    {
        bool scrapSide, scrapMetro;

        internal void ScrapTick()
        {
            if ((scrapSide && scrapMetro) || sc == null || !secDone) return;
            FxInit();
            var rng = new RandomNumberGenerator { Seed = 4411 };
            if (!scrapSide && sc.Graph.Edges.TryGetValue("d0", out var d0))
            {
                scrapSide = true;
                SurfaceTool st = null; int k = 0;
                // platform 1 ends at z = -675 and its ramp 12 m later; d0 runs straight along x = -2.25
                for (float z = -695f; z > -1900f; z -= 7f, k++)
                {
                    if (st == null) { st = new SurfaceTool(); st.Begin(Mesh.PrimitiveType.Triangles); }
                    ScrapItem(st, new Vector3(-2.25f - rng.RandfRange(4.0f, 6.8f), 0f, z + rng.RandfRange(-1.5f, 1.5f)), Vector3.Forward, k, rng);
                    for (int g = 0; g < 4; g++) ScrapGrass(st, new Vector3(-2.25f - rng.RandfRange(3.4f, 7.5f), 0f, z + rng.RandfRange(-3.5f, 3.5f)), rng);
                    if (k % 14 == 13) { ScrapAdd(st); st = null; }
                }
                if (st != null) ScrapAdd(st);
                RefreshVisibilityAnchors();
            }
            if (!scrapMetro && mfoDone && mfoRoot != null)
            {
                scrapMetro = true;
                var st = new SurfaceTool(); st.Begin(Mesh.PrimitiveType.Triangles);
                Vector3 fwd = mfoRoot.Transform.Basis.Z.Normalized();      // along the railway
                Vector3 right = Right(fwd);
                int k = 0;
                for (float a = -48f; a <= 48f; a += 6f)
                {
                    Vector3 p = mfoPc + fwd * a; p.Y = 0f;
                    float lmin, lmax; ScnExtent(p, fwd, right, out lmin, out lmax);
                    foreach (float side in new[] { lmin - 1f, lmax + 1f })
                    {
                        float sg = side < 0f ? -1f : 1f;
                        ScrapItem(st, p + right * (side + sg * rng.RandfRange(3f, 6f)), fwd, k++, rng);
                        for (int g = 0; g < 4; g++) ScrapGrass(st, p + right * (side + sg * rng.RandfRange(2.4f, 8f)) + fwd * rng.RandfRange(-3f, 3f), rng);
                    }
                }
                ScrapAdd(st);
                RefreshVisibilityAnchors();
            }
        }

        void ScrapAdd(SurfaceTool st)
        {
            var mi = new MeshInstance3D { Mesh = st.Commit(), MaterialOverride = fxVert }; AddChild(mi); Far(mi, 700f);
        }

        bool ScrapClear(Vector3 p, float min)
        {
            var g = ScnGrid();
            for (int gx = -1; gx <= 1; gx++)
                for (int gz = -1; gz <= 1; gz++)
                {
                    if (!g.TryGetValue(ScKey(p.X + gx * 24f, p.Z + gz * 24f, 24f), out var l)) continue;
                    foreach (var t in l) { float dx = t.X - p.X, dz = t.Z - p.Z; if (dx * dx + dz * dz < min * min) return false; }
                }
            return true;
        }

        static void ScrapTri(SurfaceTool st, Vector3 a, Vector3 b, Vector3 c)
        {
            Vector3 n = (b - a).Cross(c - a).Normalized(); if (n.Y < 0f) n = -n;
            V(st, a, n, Vector2.Zero); V(st, b, n, Vector2.Zero); V(st, c, n, Vector2.Zero);
        }

        static void ScrapBox(SurfaceTool st, Vector3 c, Basis q, Vector3 s, Color col)
        {
            Vector3 P(int i) => c + q * new Vector3((i & 1) == 0 ? -s.X * .5f : s.X * .5f, (i & 2) == 0 ? -s.Y * .5f : s.Y * .5f, (i & 4) == 0 ? -s.Z * .5f : s.Z * .5f);
            st.SetColor(col);
            void F(int a, int b, int d, int e, Vector3 n) => Quad(st, P(a), P(b), P(d), P(e), n, Vector2.Zero, Vector2.Zero, Vector2.Zero, Vector2.Zero);
            F(2, 3, 7, 6, q.Y); F(1, 3, 7, 5, q.X); F(0, 2, 6, 4, -q.X); F(4, 5, 7, 6, q.Z); F(0, 1, 3, 2, -q.Z);
        }

        // a rough cone or clump: a ring of points with one peak
        static void ScrapMound(SurfaceTool st, Vector3 c, float r, float h, float baseY, Color col, RandomNumberGenerator rng)
        {
            const int n = 9;
            var ring = new Vector3[n];
            for (int i = 0; i < n; i++) { float a = i * Mathf.Tau / n, rr = r * rng.RandfRange(.75f, 1.15f); ring[i] = c + new Vector3(Mathf.Cos(a) * rr, baseY, Mathf.Sin(a) * rr); }
            Vector3 top = c + Vector3.Up * h;
            for (int i = 0; i < n; i++)
            {
                float k = rng.RandfRange(.8f, 1.15f);
                st.SetColor(new Color(col.R * k, col.G * k, col.B * k));
                ScrapTri(st, ring[i], ring[(i + 1) % n], top);
                if (baseY > 0f) ScrapTri(st, ring[(i + 1) % n], ring[i], c);          // underside of a bush
            }
        }

        void ScrapItem(SurfaceTool st, Vector3 p, Vector3 fwd, int kind, RandomNumberGenerator rng)
        {
            int what = kind % 6;
            if (!ScrapClear(p, what == 1 || what == 4 ? 3.8f : 4.0f)) return;
            p.Y = -EmbDepthAt(p);
            Basis q = Basis.LookingAt(fwd, Vector3.Up);
            Color sleeper = new Color(.36f, .30f, .25f), concrete = new Color(.55f, .53f, .49f), rust = new Color(.40f, .22f, .13f);
            if (what == 0 || what == 3)
            {
                // stack of old sleepers, each layer turned across the one below
                Color c = what == 0 ? sleeper : concrete;
                int layers = rng.RandiRange(3, 5);
                Basis turn = q * new Basis(Vector3.Up, rng.RandfRange(-.25f, .25f));
                for (int y = 0; y < layers; y++)
                {
                    Basis b = (y & 1) == 0 ? turn : turn * new Basis(Vector3.Up, Mathf.Pi * .5f);
                    for (int i = -1; i <= 1; i++)
                        ScrapBox(st, p + Vector3.Up * (.11f + y * .22f) + b.X * (i * .55f), b, new Vector3(.27f, .2f, 2.2f), c * rng.RandfRange(.85f, 1.1f));
                }
            }
            else if (what == 1)
            {
                // spare rails on short blocks, lying along the line
                for (int z = -1; z <= 1; z++) ScrapBox(st, p + q.Z * (z * 2.4f) + Vector3.Up * .07f, q, new Vector3(1.1f, .14f, .22f), sleeper);
                for (int i = 0; i < 3; i++)
                {
                    Vector3 r = p + q.X * (-.35f + i * .35f);
                    ScrapBox(st, r + Vector3.Up * .155f, q, new Vector3(.15f, .03f, 6.2f), rust);
                    ScrapBox(st, r + Vector3.Up * .23f, q, new Vector3(.03f, .12f, 6.2f), rust);
                    ScrapBox(st, r + Vector3.Up * .31f, q, new Vector3(.07f, .05f, 6.2f), rust * 1.2f);
                }
            }
            else if (what == 2) ScrapMound(st, p, rng.RandfRange(1.0f, 1.5f), rng.RandfRange(.7f, 1.1f), 0f, new Color(.42f, .40f, .37f), rng);
            else if (what == 4)
            {
                for (int i = 0; i < 4; i++)
                {
                    Vector3 o = p + new Vector3(rng.RandfRange(-.8f, .8f), 0f, rng.RandfRange(-.8f, .8f));
                    ScrapMound(st, o, rng.RandfRange(.45f, .8f), rng.RandfRange(.8f, 1.5f), .25f, new Color(.20f, .40f, .16f), rng);
                }
            }
            else
            {
                // rusty drums, one of them fallen over
                Color drum = rng.Randf() < .5f ? rust : new Color(.14f, .28f, .42f);
                for (int i = 0; i < 3; i++)
                {
                    bool down = i == 2;
                    Vector3 o = p + q.Z * (i * .75f - .75f) + Vector3.Up * (down ? .3f : .45f) + q.X * (down ? .5f : 0f);
                    Basis b = down ? q * new Basis(Vector3.Back, Mathf.Pi * .5f) : q;
                    for (int s = 0; s < 4; s++) ScrapBox(st, o, b * new Basis(Vector3.Up, s * Mathf.Pi / 4f), new Vector3(.55f, .9f, .23f), drum);
                }
            }
        }

        void ScrapGrass(SurfaceTool st, Vector3 p, RandomNumberGenerator rng)
        {
            if (!ScrapClear(p, 3.2f)) return;
            p.Y = -EmbDepthAt(p);
            Color col = rng.Randf() < .35f ? new Color(.58f, .50f, .26f) : new Color(.28f, .45f, .17f);
            for (int i = 0; i < 6; i++)
            {
                Vector3 o = p + new Vector3(rng.RandfRange(-.25f, .25f), 0f, rng.RandfRange(-.25f, .25f));
                float h = rng.RandfRange(.2f, .55f);
                st.SetColor(col * rng.RandfRange(.85f, 1.15f));
                ScrapTri(st, o + new Vector3(-.05f, 0f, 0f), o + new Vector3(.05f, 0f, 0f), o + new Vector3(rng.RandfRange(-.12f, .12f), h, rng.RandfRange(-.12f, .12f)));
            }
        }
    }
}
