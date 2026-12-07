using Godot;
using System.Collections.Generic;

namespace TNBCY
{
    // v5.115: trees and bushes rebuilt to look like real ones (reference photos: broad oaks, ash, roadside trees with a visible trunk and open limbs).
    // What was wrong before: every crown was a faceted low-poly blob wrapped in big leaf tiles plus flat cards whose light flipped on the back side, so the crowns
    // looked like patches. What this does, once, after MainScenery5.cs and the boundary-wall planting have finished (Sg6Schedule, called from NatureInit):
    //   atlas   : a new 1024 x 1024 atlas painted on a background thread (no start-up hitch): 4 leaf sprays (broad leaf, deep glossy leaf, feathery leaflets,
    //             long narrow leaves) with veins, depth shading and clean cut-outs, and a bark tile that tiles in both directions.
    //             The mip chain is made by hand and keeps the leaf coverage at every level, so distant crowns do not shimmer or thin out.
    //   trees   : tapered trunk with root flare and bark, limbs that run into separate leaf lobes, and about 70 to 110 leaf sprays per tree laid out evenly
    //             over each lobe (dark inside, light outside and on top). Every card carries smooth round normals, and both sides are real geometry that
    //             culls back faces, so the light is the same from every side: no flipping, no patches. Palms keep their own look.
    //   bushes  : the same lobes and sprays at bush size (the dry scrub keeps its blades).
    //   material: matte (no glints), alpha cut-out, own material for trees and bushes only (the palm, the dry scrub and the grass keep theirs).
    // Season colours keep working (they only change the instance colours). Every step has its own try / catch; a variant that fails keeps its old mesh and material.
    public partial class Main
    {
        bool sg6Scheduled, sg6Done; int sg6Tries, sg6Final;
        StandardMaterial3D sg6Mat;
        System.Threading.Tasks.Task<byte[]> sg6Task;
        readonly bool[] sg6TreeOk = new bool[ScTreeKinds];
        readonly bool[] sg6BushOk = new bool[ScBushKinds];
        const int Sg6S = 1024;
        const float Sg6BV0 = 772f / 1024f, Sg6BV1 = 1020f / 1024f;      // bark rows of the atlas

        // ------------------------------------------------------------------ scheduling
        void Sg6Schedule()
        {
            if (sg6Scheduled) return; sg6Scheduled = true;
            try { sg6Task = System.Threading.Tasks.Task.Run(() => Sg6AtlasBytes()); }
            catch (System.Exception ex) { GD.PrintErr("Atlas v5.115 not started: " + ex.Message); return; }
            Sg6Wait();
        }

        void Sg6Wait()
        {
            var tree = GetTree(); if (tree == null) return;
            tree.CreateTimer(2.0).Timeout += Sg6Poll;
        }

        void Sg6Poll()
        {
            try
            {
                if (!GodotObject.IsInstanceValid(this) || !IsInsideTree()) return;
                sg6Tries++;
                if (!sg6Done)
                {
                    if (sg6Task != null && sg6Task.IsFaulted) { sg6Done = true; GD.PrintErr("Atlas v5.115: " + sg6Task.Exception?.GetBaseException().Message); return; }
                    bool ready = sg5Done && scLeafMat != null && scTree != null && scBush != null && sg6Task != null && sg6Task.IsCompleted && !sg6Task.IsFaulted;
                    if (ready) { sg6Done = true; Sg6Upgrade(); }
                }
                else
                {
                    Sg6SwapMaterials();         // trees planted later (rows behind the boundary walls) get the new material too
                    if (bwlPlanted) { sg6Final++; if (sg6Final >= 2) return; }
                }
                if (sg6Tries < 120) Sg6Wait();
            }
            catch (System.Exception ex) { GD.PrintErr("Scenery v5.115: " + ex.Message); }
        }

        void Sg6Upgrade()
        {
            try
            {
                var img = Image.CreateFromData(Sg6S, Sg6S, true, Image.Format.Rgba8, sg6Task.Result);
                sg6Mat = new StandardMaterial3D
                {
                    AlbedoTexture = ImageTexture.CreateFromImage(img), VertexColorUseAsAlbedo = true, Roughness = 1f, Metallic = 0f,
                    Transparency = BaseMaterial3D.TransparencyEnum.AlphaScissor, AlphaScissorThreshold = .5f, CullMode = BaseMaterial3D.CullModeEnum.Back,
                    TextureFilter = BaseMaterial3D.TextureFilterEnum.LinearWithMipmapsAnisotropic
                };
            }
            catch (System.Exception ex) { GD.PrintErr("Material v5.115: " + ex.Message); sg6Mat = null; return; }
            for (int v = 0; v < ScTreeKinds; v++)
            {
                if (v == 3 || scTree[v] == null) continue;      // 3 = palm
                try { int vv = v; Sg6Replace(scTree[v], st => Sg6Tree(st, vv)); sg6TreeOk[v] = true; }
                catch (System.Exception ex) { GD.PrintErr("Tree " + v + " v5.115: " + ex.Message); }
            }
            for (int v = 0; v < ScBushKinds; v++)
            {
                if (v == 2 || scBush[v] == null) continue;      // 2 = dry scrub with blades
                try { int vv = v; Sg6Replace(scBush[v], st => Sg6Bush(st, vv)); sg6BushOk[v] = true; }
                catch (System.Exception ex) { GD.PrintErr("Bush " + v + " v5.115: " + ex.Message); }
            }
            try { Sg6SwapMaterials(); } catch (System.Exception ex) { GD.PrintErr("Swap v5.115: " + ex.Message); }
            try { RefreshVisibilityAnchors(); } catch (System.Exception ex) { GD.PrintErr("Anchors v5.115: " + ex.Message); }
        }

        bool Sg6Owns(ArrayMesh m)
        {
            for (int v = 0; v < ScTreeKinds; v++) if (sg6TreeOk[v] && scTree[v] == m) return true;
            for (int v = 0; v < ScBushKinds; v++) if (sg6BushOk[v] && scBush[v] == m) return true;
            return false;
        }

        void Sg6SwapMaterials()
        {
            if (sg6Mat == null) return;
            var kids = GetChildren();
            for (int i = 0; i < kids.Count; i++)
            {
                var mi = kids[i] as MultiMeshInstance3D;
                if (mi == null || !GodotObject.IsInstanceValid(mi) || mi.Multimesh == null) continue;
                var am = mi.Multimesh.Mesh as ArrayMesh; if (am == null) continue;
                if (mi.MaterialOverride == sg6Mat) continue;
                if (Sg6Owns(am)) mi.MaterialOverride = sg6Mat;
            }
        }

        static void Sg6Replace(ArrayMesh m, System.Action<SurfaceTool> build)
        {
            var st = new SurfaceTool(); st.Begin(Mesh.PrimitiveType.Triangles);
            build(st);
            st.Index();
            m.ClearSurfaces();          // only after the new surface was built without a fault
            st.Commit(m);
        }

        // ------------------------------------------------------------------ geometry helpers
        // both windings: the tree material culls back faces, the normals stay as given, so the light is the same from either side
        static void Sg6Tri2(SurfaceTool st, ScVx a, ScVx b, ScVx c)
        {
            ScEmit(st, a); ScEmit(st, b); ScEmit(st, c);
            ScEmit(st, a); ScEmit(st, c); ScEmit(st, b);
        }

        static Color Sg6Mul(Color c, float k) { return new Color(Mathf.Min(1f, c.R * k), Mathf.Min(1f, c.G * k), Mathf.Min(1f, c.B * k)); }

        // atlas cell k: column k % 2, row k / 2, each 512 x 384
        static void Sg6Card(SurfaceTool st, Vector3 c, Vector3 ax, Vector3 ay, Vector3 n, Color col, int cell)
        {
            const float pad = 6f / 1024f;
            float u0 = (cell % 2) * .5f + pad, u1 = (cell % 2) * .5f + .5f - pad;
            float v0 = (cell / 2) * .375f + pad, v1 = (cell / 2) * .375f + .375f - pad;
            Vector3 nx = ax.Normalized(), ny = ay.Normalized();
            Color top = Sg6Mul(col, 1.07f), bot = Sg6Mul(col, .86f);
            var A = new ScVx { P = c - ax - ay, N = (n - nx * .30f - ny * .22f).Normalized(), K = bot, U = u0, V = v1 };
            var B = new ScVx { P = c + ax - ay, N = (n + nx * .30f - ny * .22f).Normalized(), K = bot, U = u1, V = v1 };
            var C = new ScVx { P = c + ax + ay, N = (n + nx * .30f + ny * .22f).Normalized(), K = top, U = u1, V = v0 };
            var D = new ScVx { P = c - ax + ay, N = (n - nx * .30f + ny * .22f).Normalized(), K = top, U = u0, V = v0 };
            Sg6Tri2(st, A, B, C); Sg6Tri2(st, A, C, D);
        }

        // tapered tube along a polyline; every segment shows the whole bark band (the bark tiles in both directions, so the seams do not show)
        static void Sg6Tube(SurfaceTool st, Vector3[] pts, float[] rad, int sides, Color col, float uRep)
        {
            int n = pts.Length; if (n < 2) return;
            var tan = new Vector3[n];
            for (int i = 0; i < n; i++)
            {
                Vector3 t = (i == 0 ? pts[1] - pts[0] : (i == n - 1 ? pts[n - 1] - pts[n - 2] : pts[i + 1] - pts[i - 1]));
                tan[i] = t.LengthSquared() < 1e-8f ? Vector3.Up : t.Normalized();
            }
            var s1 = new Vector3[n]; var s2 = new Vector3[n];
            Vector3 refv = Mathf.Abs(tan[0].Y) > .9f ? Vector3.Right : Vector3.Up;
            s1[0] = tan[0].Cross(refv).Normalized(); s2[0] = tan[0].Cross(s1[0]).Normalized();
            for (int i = 1; i < n; i++)
            {
                Vector3 p = s1[i - 1] - tan[i] * s1[i - 1].Dot(tan[i]);
                s1[i] = p.LengthSquared() < 1e-8f ? s1[i - 1] : p.Normalized();
                s2[i] = tan[i].Cross(s1[i]).Normalized();
            }
            for (int i = 0; i + 1 < n; i++)
            {
                float shA = pts[i].Y < .5f ? .86f : 1f, shB = pts[i + 1].Y < .5f ? .86f : 1f;
                for (int j = 0; j < sides; j++)
                {
                    float a0 = Mathf.Tau * j / sides, a1 = Mathf.Tau * (j + 1) / sides;
                    Vector3 n00 = s1[i] * Mathf.Cos(a0) + s2[i] * Mathf.Sin(a0), n01 = s1[i] * Mathf.Cos(a1) + s2[i] * Mathf.Sin(a1);
                    Vector3 n10 = s1[i + 1] * Mathf.Cos(a0) + s2[i + 1] * Mathf.Sin(a0), n11 = s1[i + 1] * Mathf.Cos(a1) + s2[i + 1] * Mathf.Sin(a1);
                    float u0 = uRep * j / sides, u1 = uRep * (j + 1) / sides;
                    var A = new ScVx { P = pts[i] + n00 * rad[i], N = n00, K = Sg6Mul(col, shA), U = u0, V = Sg6BV0 };
                    var B = new ScVx { P = pts[i] + n01 * rad[i], N = n01, K = Sg6Mul(col, shA), U = u1, V = Sg6BV0 };
                    var C = new ScVx { P = pts[i + 1] + n11 * rad[i + 1], N = n11, K = Sg6Mul(col, shB), U = u1, V = Sg6BV1 };
                    var D = new ScVx { P = pts[i + 1] + n10 * rad[i + 1], N = n10, K = Sg6Mul(col, shB), U = u0, V = Sg6BV1 };
                    Sg6Tri2(st, A, B, C); Sg6Tri2(st, A, C, D);
                }
            }
        }

        static Vector3 Sg6Along(Vector3[] pts, float f)
        {
            float t = Mathf.Clamp(f, 0f, .9999f) * (pts.Length - 1); int i = (int)t; float u = t - i;
            return pts[i].Lerp(pts[i + 1], u);
        }

        // a limb or twig: four points with a little lift and sideways wander, thinning towards the end
        static void Sg6Limb(SurfaceTool st, RandomNumberGenerator rng, Vector3 a, Vector3 b, float r0, float r1, Color bark, float lift, float dark)
        {
            Vector3 dir = b - a; float len = dir.Length(); if (len < .25f) return;
            Vector3 side = dir.Cross(Vector3.Up); side = side.LengthSquared() < 1e-6f ? Vector3.Right : side.Normalized();
            var pts = new Vector3[4]; var rad = new float[4];
            for (int k = 0; k < 4; k++)
            {
                float f = k / 3f, bow = Mathf.Sin(Mathf.Pi * f);
                pts[k] = a.Lerp(b, f) + Vector3.Up * (lift * len * bow) + side * (rng.RandfRange(-.07f, .07f) * len * bow);
                rad[k] = Mathf.Lerp(r0, r1, f);
            }
            Sg6Tube(st, pts, rad, 5, Sg6Mul(bark, dark), 1f);
        }

        // one lobe of foliage: leaf sprays spread evenly over an ellipsoid (a ragged outer layer, a main layer and a dark inner fill)
        static void Sg6Lobe(SurfaceTool st, RandomNumberGenerator rng, Vector3 lc, Vector3 lr, Vector3 cc, Vector3 cr, int n, float cardW, int tA, int tB, Color tTop, Color tBot, float minY)
        {
            float yLo = cc.Y - cr.Y, yRange = Mathf.Max(.5f, cr.Y * 2f);
            int inner = Mathf.Max(3, n / 5);
            for (int j = 0; j < n + inner; j++)
            {
                bool isInner = j >= n;
                float y = isInner ? rng.RandfRange(-.4f, .8f) : Mathf.Lerp(-.92f, .98f, (j + .5f) / n);
                float th = j * 2.39996f + rng.RandfRange(-.5f, .5f), rr = Mathf.Sqrt(Mathf.Max(0f, 1f - y * y));
                Vector3 dd = new Vector3(Mathf.Cos(th) * rr, y, Mathf.Sin(th) * rr);
                float rho = isInner ? rng.RandfRange(.12f, .5f) : rng.RandfRange(.62f, 1f);
                bool small = !isInner && rng.Randf() < .2f;
                if (small) rho = rng.RandfRange(.98f, 1.12f);
                Vector3 p = lc + new Vector3(dd.X * lr.X, dd.Y * lr.Y, dd.Z * lr.Z) * rho;
                if (p.Y < minY) p.Y = minY + rng.RandfRange(0f, .25f);

                Vector3 ol = new Vector3(dd.X / lr.X, dd.Y / lr.Y, dd.Z / lr.Z).Normalized();
                Vector3 q = p - cc; Vector3 oc = new Vector3(q.X / (cr.X * cr.X), q.Y / (cr.Y * cr.Y), q.Z / (cr.Z * cr.Z));
                oc = oc.LengthSquared() < 1e-8f ? Vector3.Up : oc.Normalized();
                Vector3 nb = (ol * .5f + oc * .5f + Vector3.Up * .30f).Normalized();

                float pr = rng.Randf();
                Vector3 jit = new Vector3(rng.RandfRange(-1f, 1f), rng.RandfRange(-1f, 1f), rng.RandfRange(-1f, 1f));
                Vector3 np;
                if (pr < .55f) np = (ol + jit * .45f).Normalized();
                else if (pr < .85f) np = (Vector3.Up * .85f + ol * .35f + jit * .3f).Normalized();
                else np = jit.Normalized();
                if (np.LengthSquared() < .5f) np = Vector3.Up;
                Vector3 refv = Mathf.Abs(np.Y) > .92f ? Vector3.Right : Vector3.Up;
                Vector3 tx = np.Cross(refv).Normalized(), ty = tx.Cross(np).Normalized();
                float roll = rng.Randf() < .75f ? rng.RandfRange(-.8f, .8f) : rng.RandfRange(0f, Mathf.Tau);
                float cs = Mathf.Cos(roll), sn = Mathf.Sin(roll);
                Vector3 ax = tx * cs + ty * sn, ay = ty * cs - tx * sn;
                float w = cardW * rng.RandfRange(.8f, 1.25f) * (small ? .6f : (isInner ? 1.15f : 1f));
                ax *= w * .5f; ay *= w * .375f;

                float hf = Mathf.Clamp((p.Y - yLo) / yRange, 0f, 1f);
                float shell = isInner ? .15f : Mathf.Clamp((rho - .55f) / .5f, 0f, 1f);
                float ao = (isInner ? .38f : Mathf.Lerp(.55f, 1f, Mathf.Pow(shell, .9f))) * Mathf.Lerp(.78f, 1.05f, hf);
                Color tint = tBot.Lerp(tTop, hf);
                float jc = rng.RandfRange(.92f, 1.08f);
                Color col = Sg6Mul(tint, ao * jc);
                Sg6Card(st, p, ax, ay, nb, col, rng.Randf() < .6f ? tA : tB);
            }
        }

        // ------------------------------------------------------------------ trees
        struct Sg6Spec
        {
            public float TrunkH, TrunkR, DistMin, DistMax, LobeK, TopOff, TopK, VSpread, CardK, LimbK, Lift;
            public Vector3 Lean, C, R; public int Lobes, Cards, Twigs, TA, TB; public Color TTop, TBot; public bool Leader;
        }

        static Sg6Spec Sg6TreeSpec(int v)
        {
            var s = new Sg6Spec();
            switch (v)
            {
                case 0:     // neem / mango: round dense crown
                    s = new Sg6Spec { TrunkH = 2.6f, TrunkR = .30f, Lean = new Vector3(.1f, 0f, 0f), C = new Vector3(0f, 4.6f, 0f), R = new Vector3(2.5f, 2.1f, 2.5f), Lobes = 5, DistMin = .40f, DistMax = .62f, LobeK = .55f, TopOff = .35f, TopK = .60f, VSpread = .30f, Cards = 80, CardK = 1.2f, LimbK = .55f, Lift = .12f, Twigs = 1, TA = 2, TB = 0, TTop = new Color(1f, 1f, .92f), TBot = new Color(.66f, .76f, .60f) }; break;
                case 1:     // babul / acacia: flat umbrella on a leaning trunk
                    s = new Sg6Spec { TrunkH = 3.2f, TrunkR = .26f, Lean = new Vector3(.9f, 0f, .2f), C = new Vector3(.95f, 4.1f, .3f), R = new Vector3(3.4f, 1.0f, 3.2f), Lobes = 6, DistMin = .45f, DistMax = .70f, LobeK = .50f, TopOff = .2f, TopK = .55f, VSpread = .25f, Cards = 66, CardK = 1.15f, LimbK = .50f, Lift = .06f, Twigs = 1, TA = 2, TB = 2, TTop = new Color(1f, 1f, .84f), TBot = new Color(.70f, .78f, .55f) }; break;
                case 2:     // tall eucalyptus
                    s = new Sg6Spec { TrunkH = 6.0f, TrunkR = .24f, Lean = new Vector3(.2f, 0f, .1f), C = new Vector3(.2f, 7.0f, .1f), R = new Vector3(1.4f, 3.0f, 1.4f), Lobes = 3, DistMin = .25f, DistMax = .45f, LobeK = .55f, TopOff = .55f, TopK = .55f, VSpread = .70f, Cards = 54, CardK = 1.0f, LimbK = .35f, Lift = .05f, Twigs = 1, TA = 3, TB = 0, TTop = new Color(.92f, 1f, .90f), TBot = new Color(.60f, .72f, .62f), Leader = true }; break;
                case 4:     // tamarind: thick trunk, wide dark dome
                    s = new Sg6Spec { TrunkH = 2.1f, TrunkR = .46f, Lean = Vector3.Zero, C = new Vector3(0f, 4.7f, 0f), R = new Vector3(3.0f, 2.3f, 3.0f), Lobes = 6, DistMin = .42f, DistMax = .65f, LobeK = .54f, TopOff = .3f, TopK = .6f, VSpread = .3f, Cards = 84, CardK = 1.3f, LimbK = .55f, Lift = .10f, Twigs = 1, TA = 2, TB = 1, TTop = new Color(.92f, 1f, .88f), TBot = new Color(.52f, .62f, .50f) }; break;
                case 5:     // broad oak: short thick trunk, very wide crown, visible limbs
                    s = new Sg6Spec { TrunkH = 2.2f, TrunkR = .42f, Lean = new Vector3(.1f, 0f, 0f), C = new Vector3(0f, 5.0f, 0f), R = new Vector3(3.5f, 2.6f, 3.3f), Lobes = 7, DistMin = .42f, DistMax = .66f, LobeK = .52f, TopOff = .3f, TopK = .58f, VSpread = .3f, Cards = 96, CardK = 1.35f, LimbK = .60f, Lift = .14f, Twigs = 2, TA = 0, TB = 1, TTop = new Color(1f, 1f, .95f), TBot = new Color(.62f, .70f, .58f) }; break;
                case 6:     // airy open-crown tree: forked trunk, long limbs, separate lobes
                    s = new Sg6Spec { TrunkH = 2.9f, TrunkR = .34f, Lean = new Vector3(.2f, 0f, 0f), C = new Vector3(.1f, 5.6f, 0f), R = new Vector3(2.9f, 1.7f, 2.9f), Lobes = 5, DistMin = .62f, DistMax = .88f, LobeK = .42f, TopOff = .55f, TopK = .45f, VSpread = .25f, Cards = 62, CardK = 1.1f, LimbK = .50f, Lift = .16f, Twigs = 2, TA = 0, TB = 2, TTop = new Color(1f, 1f, .90f), TBot = new Color(.66f, .74f, .58f) }; break;
                case 7:     // dense oval tree that reaches nearly to the ground
                    s = new Sg6Spec { TrunkH = 1.2f, TrunkR = .30f, Lean = Vector3.Zero, C = new Vector3(0f, 3.6f, 0f), R = new Vector3(2.4f, 3.4f, 2.3f), Lobes = 5, DistMin = .35f, DistMax = .55f, LobeK = .56f, TopOff = .5f, TopK = .5f, VSpread = .75f, Cards = 84, CardK = 1.15f, LimbK = .45f, Lift = .05f, Twigs = 1, TA = 1, TB = 0, TTop = new Color(.92f, 1f, .92f), TBot = new Color(.50f, .60f, .50f) }; break;
                default:    // 8: linden / rain tree: tall straight trunk, yellow-green dome
                    s = new Sg6Spec { TrunkH = 3.2f, TrunkR = .33f, Lean = Vector3.Zero, C = new Vector3(0f, 5.9f, 0f), R = new Vector3(3.0f, 3.0f, 3.0f), Lobes = 6, DistMin = .40f, DistMax = .62f, LobeK = .52f, TopOff = .35f, TopK = .6f, VSpread = .3f, Cards = 90, CardK = 1.25f, LimbK = .50f, Lift = .12f, Twigs = 1, TA = 1, TB = 2, TTop = new Color(1f, 1f, .80f), TBot = new Color(.68f, .74f, .50f) }; break;
            }
            return s;
        }

        static void Sg6Tree(SurfaceTool st, int v)
        {
            Sg6Spec s = Sg6TreeSpec(v);
            var rng = new RandomNumberGenerator { Seed = (ulong)(9100 + v * 37) };
            Color bark = new Color(1f, .97f, .94f);
            var tp = new Vector3[5]; var tr = new float[5];
            for (int k = 0; k < 5; k++)
            {
                float f = k / 4f, wx = k == 0 ? 0f : rng.RandfRange(-.07f, .07f) * s.TrunkH, wz = k == 0 ? 0f : rng.RandfRange(-.07f, .07f) * s.TrunkH;
                tp[k] = new Vector3(s.Lean.X * f * f + wx, -.12f + (s.TrunkH + .12f) * f, s.Lean.Z * f * f + wz);
                tr[k] = s.TrunkR * Mathf.Lerp(1f, .62f, f) * (k == 0 ? 1.45f : (k == 1 ? 1.1f : 1f));
            }
            Sg6Tube(st, tp, tr, 9, bark, 2f);

            var lc = new List<Vector3>(); var lr = new List<Vector3>();
            lc.Add(s.C + new Vector3(0f, s.R.Y * s.TopOff, 0f)); lr.Add(new Vector3(s.R.X * s.TopK, s.R.Y * s.TopK, s.R.Z * s.TopK));
            for (int i = 0; i < s.Lobes; i++)
            {
                float a = i * Mathf.Tau / s.Lobes + rng.RandfRange(-.35f, .35f), dist = rng.RandfRange(s.DistMin, s.DistMax);
                Vector3 off = new Vector3(Mathf.Cos(a) * s.R.X * dist, s.R.Y * rng.RandfRange(-s.VSpread, s.VSpread * .35f), Mathf.Sin(a) * s.R.Z * dist);
                float k = s.LobeK * rng.RandfRange(.9f, 1.1f);
                lc.Add(s.C + off); lr.Add(new Vector3(s.R.X * k, s.R.Y * k, s.R.Z * k));
            }

            // limbs from the upper trunk into every lobe, with a few twigs inside it
            for (int i = 0; i < lc.Count; i++)
            {
                Vector3 F = Sg6Along(tp, rng.RandfRange(.60f, 1f)), P = lc[i];
                Vector3 dir = (P - F).Normalized();
                float avg = (lr[i].X + lr[i].Z) * .5f;
                Vector3 E = P - dir * (avg * .30f);
                float r0 = s.TrunkR * s.LimbK * rng.RandfRange(.8f, 1.2f);
                Sg6Limb(st, rng, F, E, r0, r0 * .30f, bark, s.Lift, .85f);
                for (int t = 0; t < s.Twigs; t++)
                {
                    Vector3 td = new Vector3(rng.RandfRange(-1f, 1f), rng.RandfRange(-.2f, .8f), rng.RandfRange(-1f, 1f)).Normalized();
                    Vector3 tip = P + new Vector3(td.X * lr[i].X, td.Y * lr[i].Y, td.Z * lr[i].Z) * rng.RandfRange(.45f, .7f);
                    Sg6Limb(st, rng, E, tip, .05f, .015f, bark, .05f, .8f);
                }
            }
            if (s.Leader) Sg6Limb(st, rng, tp[4], lc[0] - new Vector3(0f, lr[0].Y * .3f, 0f), s.TrunkR * .5f, s.TrunkR * .2f, bark, 0f, .85f);

            int per = s.Cards / lc.Count;
            for (int i = 0; i < lc.Count; i++)
            {
                float cardW = Mathf.Clamp(s.CardK * (lr[i].X + lr[i].Z) * .5f * .62f, .6f, 1.7f);
                Sg6Lobe(st, rng, lc[i], lr[i], s.C, s.R, Mathf.RoundToInt(per * (i == 0 ? 1.15f : 1f)), cardW, s.TA, s.TB, s.TTop, s.TBot, .8f);
            }
        }

        // ------------------------------------------------------------------ bushes
        static void Sg6Bush(SurfaceTool st, int v)
        {
            var rng = new RandomNumberGenerator { Seed = (ulong)(9400 + v * 29) };
            Color bark = new Color(1f, .97f, .94f);
            var lc = new List<Vector3>(); var lr = new List<Vector3>();
            Vector3 C, R; int cards, tA, tB; float cardW; Color tTop = new Color(1f, 1f, .95f), tBot = new Color(.60f, .70f, .55f);
            switch (v)
            {
                case 0:     // leafy mound
                    C = new Vector3(0f, .55f, 0f); R = new Vector3(1.05f, .75f, 1.05f); cards = 44; cardW = .55f; tA = 0; tB = 2;
                    lc.Add(C); lr.Add(new Vector3(.8f, .6f, .8f));
                    for (int i = 0; i < 3; i++) { float a = i * 2.094f + .4f; lc.Add(new Vector3(Mathf.Cos(a) * .55f, .45f, Mathf.Sin(a) * .55f)); lr.Add(new Vector3(.55f, .45f, .55f)); }
                    break;
                case 1:     // tall shrub
                    C = new Vector3(0f, .95f, 0f); R = new Vector3(.75f, 1.0f, .75f); cards = 40; cardW = .5f; tA = 1; tB = 0;
                    lc.Add(C); lr.Add(new Vector3(.6f, .85f, .6f)); lc.Add(new Vector3(.45f, .55f, .3f)); lr.Add(new Vector3(.45f, .45f, .45f));
                    break;
                case 3:     // light flowering shrub
                    C = new Vector3(0f, .7f, 0f); R = new Vector3(1.0f, .8f, 1.0f); cards = 40; cardW = .5f; tA = 2; tB = 0;
                    tTop = new Color(1f, 1f, .82f); tBot = new Color(.66f, .72f, .50f);
                    lc.Add(C); lr.Add(new Vector3(.8f, .62f, .8f)); lc.Add(new Vector3(.7f, .5f, .4f)); lr.Add(new Vector3(.5f, .42f, .5f));
                    break;
                case 4:     // long low hedge row
                    C = new Vector3(0f, .8f, 0f); R = new Vector3(3.6f, .85f, 1.0f); cards = 66; cardW = .6f; tA = 1; tB = 0;
                    for (int k = -1; k <= 1; k++) { lc.Add(new Vector3(k * 2.1f, .8f, 0f)); lr.Add(new Vector3(1.4f, .78f, .92f)); }
                    break;
                default:    // 5: tall dense round shrub
                    C = new Vector3(0f, 1.1f, 0f); R = new Vector3(1.0f, 1.2f, 1.0f); cards = 46; cardW = .55f; tA = 1; tB = 2;
                    tTop = new Color(.92f, 1f, .92f); tBot = new Color(.50f, .60f, .50f);
                    lc.Add(C); lr.Add(new Vector3(.85f, 1.0f, .85f)); lc.Add(new Vector3(.5f, .6f, -.3f)); lr.Add(new Vector3(.55f, .6f, .55f));
                    break;
            }
            for (int i = 0; i < lc.Count; i++)      // a few stems from the ground into the lobes, seen through the gaps
            {
                Vector3 b0 = new Vector3(rng.RandfRange(-.12f, .12f), -.05f, rng.RandfRange(-.12f, .12f));
                Sg6Limb(st, rng, b0, lc[i] + new Vector3(0f, lr[i].Y * .1f, 0f), .035f, .012f, bark, .03f, .8f);
            }
            int per = cards / lc.Count;
            for (int i = 0; i < lc.Count; i++) Sg6Lobe(st, rng, lc[i], lr[i], C, R, per, cardW, tA, tB, tTop, tBot, .12f);
        }

        // ------------------------------------------------------------------ atlas (painted on a background thread: only maths, no engine objects)
        static readonly Color[][] Sg6Pal = {
            new[] { new Color(.12f, .27f, .07f), new Color(.24f, .44f, .10f), new Color(.44f, .60f, .15f) },
            new[] { new Color(.09f, .22f, .08f), new Color(.17f, .37f, .12f), new Color(.36f, .52f, .17f) },
            new[] { new Color(.17f, .34f, .09f), new Color(.32f, .51f, .13f), new Color(.54f, .66f, .20f) },
            new[] { new Color(.18f, .30f, .15f), new Color(.34f, .47f, .25f), new Color(.54f, .64f, .36f) } };

        static float Sg6Rf(System.Random r, float a, float b) { return a + (b - a) * (float)r.NextDouble(); }

        static void Sg6Px(byte[] d, int x, int y, Color c)
        {
            int i = (y * Sg6S + x) * 4;
            d[i] = (byte)Mathf.Clamp(Mathf.RoundToInt(c.R * 255f), 0, 255);
            d[i + 1] = (byte)Mathf.Clamp(Mathf.RoundToInt(c.G * 255f), 0, 255);
            d[i + 2] = (byte)Mathf.Clamp(Mathf.RoundToInt(c.B * 255f), 0, 255);
            d[i + 3] = 255;
        }

        static void Sg6Dot(byte[] d, int ox, int oy, int cw, int ch, float px, float py, float r, Color c)
        {
            int xa = Mathf.Max(0, Mathf.FloorToInt(px - r)), xb = Mathf.Min(cw - 1, Mathf.CeilToInt(px + r));
            int ya = Mathf.Max(0, Mathf.FloorToInt(py - r)), yb = Mathf.Min(ch - 1, Mathf.CeilToInt(py + r));
            for (int y = ya; y <= yb; y++)
                for (int x = xa; x <= xb; x++)
                {
                    float dx = x + .5f - px, dy = y + .5f - py;
                    if (dx * dx + dy * dy <= r * r) Sg6Px(d, ox + x, oy + y, c);
                }
        }

        static void Sg6Curve(float sx, float sy, float ex, float ey, float bend, float t, out float px, out float py, out float tang)
        {
            px = sx + (ex - sx) * t + bend * Mathf.Sin(Mathf.Pi * t); py = sy + (ey - sy) * t;
            float dx = (ex - sx) + bend * Mathf.Pi * Mathf.Cos(Mathf.Pi * t), dy = ey - sy;
            tang = Mathf.Atan2(dy, dx);
        }

        static void Sg6Twig(byte[] d, int ox, int oy, int cw, int ch, float sx, float sy, float ex, float ey, float bend, float r0, float r1)
        {
            int n = (int)(Mathf.Sqrt((ex - sx) * (ex - sx) + (ey - sy) * (ey - sy)) * 1.2f) + 2;
            for (int k = 0; k <= n; k++)
            {
                float t = (float)k / n, px, py, tg; Sg6Curve(sx, sy, ex, ey, bend, t, out px, out py, out tg);
                Sg6Dot(d, ox, oy, cw, ch, px, py, Mathf.Lerp(r0, r1, t), new Color(.20f, .15f, .09f));
            }
        }

        // one pointed leaf with midrib, side veins, darker edge, curl and depth shading (items: x, y, angle, length, half width, curl, depth)
        static void Sg6Leaf(byte[] d, int ox, int oy, int cw, int ch, float x0, float y0, float ang, float L, float W, float curv, float depth, int pal, int seed)
        {
            float ca = Mathf.Cos(ang), sa = Mathf.Sin(ang), tx = x0 + ca * L, ty = y0 + sa * L;
            int xa = Mathf.Max(0, Mathf.FloorToInt(Mathf.Min(x0, tx) - W - 2f)), xb = Mathf.Min(cw - 1, Mathf.CeilToInt(Mathf.Max(x0, tx) + W + 2f));
            int ya = Mathf.Max(0, Mathf.FloorToInt(Mathf.Min(y0, ty) - W - 2f)), yb = Mathf.Min(ch - 1, Mathf.CeilToInt(Mathf.Max(y0, ty) + W + 2f));
            if (xb < xa || yb < ya) return;
            float hue = ScH(seed, seed * 7 + 3, 41);
            Color[] pc = Sg6Pal[pal];
            Color bc = hue < .5f ? pc[0].Lerp(pc[1], hue * 2f) : pc[1].Lerp(pc[2], (hue - .5f) * 2f);
            if (ScH(seed, seed + 11, 43) < .05f) bc = bc.Lerp(new Color(.58f, .50f, .16f), .7f);      // an old yellowish leaf
            for (int y = ya; y <= yb; y++)
                for (int x = xa; x <= xb; x++)
                {
                    float dx = x + .5f - x0, dy = y + .5f - y0;
                    float u = dx * ca + dy * sa, v = -dx * sa + dy * ca;
                    float t = u / L; if (t <= 0f || t >= 1f) continue;
                    v -= curv * L * .18f * t * t;
                    float wm = W * Mathf.Sin(Mathf.Pi * Mathf.Pow(t, .72f));
                    float av = Mathf.Abs(v); if (av >= wm) continue;
                    float e = av / Mathf.Max(wm, .01f);
                    float sh = (.40f + .75f * depth) * (.80f + .30f * t) * (1f - .20f * e * e);
                    sh *= v < 0f ? 1.10f : .92f;
                    if (av < .8f + .05f * W * (1f - t)) sh *= 1.28f;
                    else if (L > 28f && Mathf.Abs(Mathf.Sin((u + av * 1.5f) * .5f)) < .11f) sh *= 1.09f;
                    sh *= .94f + .12f * ScH(x + ox, y + oy, 5);
                    Sg6Px(d, ox + x, oy + y, new Color(bc.R * sh, bc.G * sh, bc.B * sh));
                }
        }

        static void Sg6Paint(byte[] d, int ox, int oy, int cw, int ch, List<float[]> items, int pal)
        {
            items.Sort((p, q) => p[6].CompareTo(q[6]));      // back to front
            for (int i = 0; i < items.Count; i++)
            {
                var p = items[i];
                Sg6Leaf(d, ox, oy, cw, ch, p[0], p[1], p[2], p[3], p[4], p[5], p[6], pal, i * 13 + (int)p[0]);
            }
        }

        // broad leaves along a curved twig, with smaller darker leaves behind them
        static void Sg6Broad(byte[] d, int ox, int oy, int cw, int ch, int seed, int pal, float big, int nMain)
        {
            var r = new System.Random(seed);
            float sx = cw * .5f, sy = ch - 8f, ex = cw * .5f + Sg6Rf(r, -.08f, .08f) * cw, ey = ch * .10f, bend = Sg6Rf(r, -.07f, .07f) * cw;
            Sg6Twig(d, ox, oy, cw, ch, sx, sy, ex, ey, bend, 3.2f, 1.2f);
            var items = new List<float[]>();
            for (int k = 0; k < 150; k++)
            {
                float rx0 = cw * .5f + ((float)r.NextDouble() * 2f - 1f) * cw * .40f * Mathf.Sqrt((float)r.NextDouble());
                float ry0 = ch * .52f + ((float)r.NextDouble() * 2f - 1f) * ch * .40f * Mathf.Sqrt((float)r.NextDouble());
                float ang = -Mathf.Pi * .5f + Sg6Rf(r, -1.5f, 1.5f), L = ch * Sg6Rf(r, .07f, .11f) * big;
                items.Add(new[] { rx0, ry0, ang, L, L * Sg6Rf(r, .20f, .26f), Sg6Rf(r, -1f, 1f), Sg6Rf(r, .05f, .55f) });
            }
            for (int k = 0; k < nMain; k++)
            {
                float t = .10f + .88f * (k + .5f) / nMain, px, py, tg; Sg6Curve(sx, sy, ex, ey, bend, t, out px, out py, out tg);
                float side = k % 2 == 0 ? 1f : -1f, swing = Mathf.Lerp(1.25f, .55f, t) * Sg6Rf(r, .8f, 1.2f);
                float L = ch * (.11f + .06f * Mathf.Sin(Mathf.Pi * Mathf.Min(1f, t + .1f))) * big * Sg6Rf(r, .85f, 1.15f);
                items.Add(new[] { px, py, tg + side * swing, L, L * Sg6Rf(r, .22f, .30f), side * Sg6Rf(r, .2f, 1f), Sg6Rf(r, .55f, 1f) });
            }
            float tpx, tpy, ttg; Sg6Curve(sx, sy, ex, ey, bend, 1f, out tpx, out tpy, out ttg);
            float TL = ch * .14f * big;
            items.Add(new[] { tpx, tpy, ttg, TL, TL * .27f, 0f, 1f });
            Sg6Paint(d, ox, oy, cw, ch, items, pal);
        }

        // feathery leaflets on side stalks (tamarind, neem, acacia)
        static void Sg6Feather(byte[] d, int ox, int oy, int cw, int ch, int seed, int pal)
        {
            var r = new System.Random(seed);
            float sx = cw * .5f, sy = ch - 6f, ex = cw * .5f + Sg6Rf(r, -.05f, .05f) * cw, ey = ch * .12f, bend = Sg6Rf(r, -.05f, .05f) * cw;
            Sg6Twig(d, ox, oy, cw, ch, sx, sy, ex, ey, bend, 2.6f, 1f);
            var items = new List<float[]>(); const int rach = 8;
            for (int k = 0; k < rach; k++)
            {
                float f = .16f + .74f * k / (rach - 1f) + Sg6Rf(r, -.03f, .03f), px, py, tg; Sg6Curve(sx, sy, ex, ey, bend, f, out px, out py, out tg);
                for (int sd = -1; sd <= 1; sd += 2)
                {
                    float rl = cw * (.07f + .20f * Mathf.Sin(Mathf.Pi * Mathf.Clamp(f * .95f + .03f, 0f, 1f))) * Sg6Rf(r, .9f, 1.1f);
                    float rang = tg + sd * Mathf.Lerp(1.05f, .55f, f) + Sg6Rf(r, -.18f, .18f);
                    Sg6Twig(d, ox, oy, cw, ch, px, py, px + Mathf.Cos(rang) * rl, py + Mathf.Sin(rang) * rl, 0f, 1.5f, .8f);
                    for (int q = 0; q < 12; q++)
                    {
                        float s = (q + .6f) / 12f + Sg6Rf(r, -.03f, .03f);
                        float qx = px + Mathf.Cos(rang) * rl * s, qy = py + Mathf.Sin(rang) * rl * s;
                        for (int s2 = -1; s2 <= 1; s2 += 2)
                        {
                            float L = ch * .062f * (.75f + .45f * Mathf.Sin(Mathf.Pi * Mathf.Clamp(s, 0f, 1f))) * Sg6Rf(r, .9f, 1.1f);
                            items.Add(new[] { qx, qy, rang + s2 * Sg6Rf(r, .85f, 1.3f), L, L * .36f, s2 * Sg6Rf(r, -.3f, .3f), Sg6Rf(r, .35f, 1f) });
                        }
                    }
                }
            }
            Sg6Paint(d, ox, oy, cw, ch, items, pal);
        }

        // long narrow leaves (eucalyptus)
        static void Sg6Narrow(byte[] d, int ox, int oy, int cw, int ch, int seed, int pal)
        {
            var r = new System.Random(seed);
            float sx = cw * .5f, sy = ch - 8f, ex = cw * .5f + Sg6Rf(r, -.1f, .1f) * cw, ey = ch * .12f, bend = Sg6Rf(r, -.1f, .1f) * cw;
            Sg6Twig(d, ox, oy, cw, ch, sx, sy, ex, ey, bend, 3f, 1.2f);
            var items = new List<float[]>();
            for (int k = 0; k < 30; k++)
            {
                float t = .10f + .85f * (k + .5f) / 30f, px, py, tg; Sg6Curve(sx, sy, ex, ey, bend, t, out px, out py, out tg);
                float side = k % 2 == 0 ? 1f : -1f, L = ch * Sg6Rf(r, .26f, .40f);
                items.Add(new[] { px, py, tg + side * Sg6Rf(r, .45f, 1.1f), L, L * Sg6Rf(r, .10f, .13f), -side * Sg6Rf(r, .5f, 1f), Sg6Rf(r, .4f, 1f) });
            }
            for (int k = 0; k < 22; k++)
            {
                float px = cw * .5f + Sg6Rf(r, -.25f, .25f) * cw, py = ch * Sg6Rf(r, .35f, .8f), L = ch * Sg6Rf(r, .2f, .3f);
                items.Add(new[] { px, py, -Mathf.Pi * .5f + Sg6Rf(r, -1.3f, 1.3f), L, L * .12f, Sg6Rf(r, -1f, 1f), Sg6Rf(r, .05f, .5f) });
            }
            Sg6Paint(d, ox, oy, cw, ch, items, pal);
        }

        // value noise that repeats after px x py lattice cells, so the bark tiles seamlessly
        static float Sg6PN(float x, float y, int px, int py, int seed)
        {
            int xi = Mathf.FloorToInt(x), yi = Mathf.FloorToInt(y); float fx = x - xi, fy = y - yi;
            fx = fx * fx * (3f - 2f * fx); fy = fy * fy * (3f - 2f * fy);
            int x0 = ((xi % px) + px) % px, x1 = (x0 + 1) % px, y0 = ((yi % py) + py) % py, y1 = (y0 + 1) % py;
            float a = ScH(x0, y0, seed), b = ScH(x1, y0, seed), c = ScH(x0, y1, seed), e = ScH(x1, y1, seed);
            return Mathf.Lerp(Mathf.Lerp(a, b, fx), Mathf.Lerp(c, e, fx), fy);
        }

        // bark rows 768-1023: ridges, fissures, cross cracks and grey-green lichen; tiles in both directions
        static void Sg6Bark(byte[] d)
        {
            const int y0 = 768, rows = 256;
            for (int y = 0; y < rows; y++)
                for (int x = 0; x < Sg6S; x++)
                {
                    float fx = x / (float)Sg6S, fy = y / (float)rows;
                    float warp = Sg6PN(fx * 8f, fy * 4f, 8, 4, 3);
                    float ridge = .5f + .5f * Mathf.Sin(Mathf.Tau * (fx * 46f + warp * 2.2f));
                    float ridge2 = .5f + .5f * Mathf.Sin(Mathf.Tau * (fx * 19f + Sg6PN(fx * 5f, fy * 3f, 5, 3, 9) * 2.6f));
                    float big = Sg6PN(fx * 6f, fy * 6f, 6, 6, 13);
                    float k = (.55f + .45f * ridge) * (.62f + .38f * ridge2) * (.70f + .50f * Sg6PN(fx * 64f, fy * 8f, 64, 8, 7));
                    if (ridge < .18f) k *= .55f;
                    if (Mathf.Abs(Sg6PN(fx * 12f, fy * 36f, 12, 36, 17) - .5f) < .035f) k *= .55f;
                    float m = Sg6PN(fx * 4f, fy * 4f, 4, 4, 11), bk = Mathf.Lerp(.9f, 1.1f, big) * 1.15f;
                    float cr = Mathf.Lerp(.36f, .52f, m) * bk, cg = Mathf.Lerp(.28f, .45f, m) * bk, cb = Mathf.Lerp(.21f, .38f, m) * bk;
                    if (Sg6PN(fx * 5f, fy * 5f, 5, 5, 19) > .78f) { cr = Mathf.Lerp(cr, .56f, .45f); cg = Mathf.Lerp(cg, .60f, .45f); cb = Mathf.Lerp(cb, .44f, .45f); }
                    k *= .94f + .12f * ScH(x, y, 23);
                    Sg6Px(d, x, y0 + y, new Color(cr * k, cg * k, cb * k));
                }
        }

        // the atlas plus a hand made mip chain. Alpha is averaged weighted and then scaled at every level so that as many texels pass the 0.5 cut-off as at full size:
        // far crowns keep their leaf cover (the automatic mips thin it out, which is what makes foliage shimmer).
        static byte[] Sg6AtlasBytes()
        {
            const int S = Sg6S, sprayRows = 768;
            var d = new byte[S * S * 4];
            for (int i = 0; i < S * S; i++) { d[i * 4] = 52; d[i * 4 + 1] = 84; d[i * 4 + 2] = 28; d[i * 4 + 3] = 0; }
            Sg6Broad(d, 0, 0, 512, 384, 701, 0, 1f, 40);
            Sg6Broad(d, 512, 0, 512, 384, 732, 1, 1.25f, 30);
            Sg6Feather(d, 0, 384, 512, 384, 763, 2);
            Sg6Narrow(d, 512, 384, 512, 384, 794, 3);
            Sg6Bark(d);

            int levels = 1; for (int s = S; s > 1; s >>= 1) levels++;
            long total = 0; for (int l = 0; l < levels; l++) { int sz = Mathf.Max(1, S >> l); total += (long)sz * sz * 4; }
            var all = new byte[total];
            System.Array.Copy(d, 0, all, 0, d.Length);
            int covered = 0; for (int y = 0; y < sprayRows; y++) for (int x = 0; x < S; x++) if (d[(y * S + x) * 4 + 3] >= 128) covered++;
            float f0 = covered / (float)(sprayRows * S);
            int offPrev = 0, szPrev = S, offCur = d.Length;
            for (int l = 1; l < levels; l++)
            {
                int sz = Mathf.Max(1, S >> l); var af = new float[sz * sz]; var hist = new int[256]; int regionRows = Mathf.Max(1, sprayRows >> l);
                for (int y = 0; y < sz; y++)
                    for (int x = 0; x < sz; x++)
                    {
                        float a = 0f, r = 0f, g = 0f, b = 0f, ur = 0f, ug = 0f, ub = 0f;
                        for (int dy = 0; dy < 2; dy++)
                            for (int dx = 0; dx < 2; dx++)
                            {
                                int sx = Mathf.Min(szPrev - 1, x * 2 + dx), sy = Mathf.Min(szPrev - 1, y * 2 + dy), i = offPrev + (sy * szPrev + sx) * 4;
                                float al = all[i + 3];
                                r += all[i] * al; g += all[i + 1] * al; b += all[i + 2] * al; ur += all[i]; ug += all[i + 1]; ub += all[i + 2]; a += al;
                            }
                        int o = offCur + (y * sz + x) * 4;
                        if (a > 0f) { all[o] = (byte)(r / a + .5f); all[o + 1] = (byte)(g / a + .5f); all[o + 2] = (byte)(b / a + .5f); }
                        else { all[o] = (byte)(ur / 4f + .5f); all[o + 1] = (byte)(ug / 4f + .5f); all[o + 2] = (byte)(ub / 4f + .5f); }
                        af[y * sz + x] = a / 4f;
                        if (y < regionRows) hist[Mathf.Clamp((int)(a / 4f), 0, 255)]++;
                    }
                float kScale = 1f; int need = Mathf.RoundToInt(f0 * regionRows * sz), acc = 0, thr = 0;
                for (int h = 255; h >= 0; h--) { acc += hist[h]; if (acc >= need) { thr = h; break; } }
                if (need > 0 && thr > 0) kScale = Mathf.Clamp(127.5f / thr, 1f, 5f);
                for (int y = 0; y < sz; y++)
                    for (int x = 0; x < sz; x++)
                    {
                        float a = af[y * sz + x]; if (y < regionRows) a *= kScale;
                        all[offCur + (y * sz + x) * 4 + 3] = (byte)Mathf.Clamp(Mathf.RoundToInt(a), 0, 255);
                    }
                offPrev = offCur; szPrev = sz; offCur += sz * sz * 4;
            }
            return all;
        }
    }
}
