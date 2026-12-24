using Godot;
using System.Collections.Generic;

namespace TNBCY
{
    // DRAFT, NOT built or run yet. Scenery at the Secunderabad throat, placed from a player's marked screenshots:
    //  - tall stained cement walls with painted panels and painted greenery on both outer sides, up to the metro, lowered at the end to meet the fence,
    //  - old blue coaches standing at the rail ends of the Platform 5, 6 and 7 tracks,
    //  - a signal cabin and two staff houses between the P4 and P5 tracks, and a water tank with trees and shrubs.
    // z is along the line, more negative = further east (toward the metro); x is across, more positive = south.
    // It hooks itself into BushAuto through _PhysicsProcess, so no other file changes.
    public partial class BushAuto
    {
        double spAcc;
        public override void _PhysicsProcess(double delta)
        {
            spAcc += delta; if (spAcc < .5) return; spAcc = 0;
            var tree = GetTree(); if (tree == null) return;
            var m = tree.CurrentScene as Main; if (m == null) return;
            Step("Throat scenery", () => m.SpTick());
        }
    }

    public partial class Main
    {
        static readonly bool SpEnabled = true;
        const float SpWallFrom = -1640f, SpWallTo = -2120f, SpWallH = 4.6f, SpWallLow = 2.2f, SpWallGap = 5.6f;
        const float SpCoachFrom = -1760f, SpCoachTo = -2012f;
        const float SpRoomX = 22.35f, SpCabinZ = -1860f, SpHouseZ = -1890f, SpHouse2Z = -1915f, SpTankZ = -1945f;
        object spGraph; int spWait; Node spFence;
        StandardMaterial3D spMat;
        readonly List<Node> spNodes = new List<Node>();

        internal void SpTick()
        {
            if (!SpEnabled || sc == null || sc.Graph == null || !secDone || !sfDone || !soDone) return;
            if (!ReferenceEquals(spGraph, sc.Graph))
            {
                if (++spWait < 12) return;
                spGraph = sc.Graph; spWait = 0; spFence = null;
                foreach (var n in spNodes) if (n != null && GodotObject.IsInstanceValid(n)) n.QueueFree();
                spNodes.Clear();
                try { SpBuild(); } catch (System.Exception ex) { GD.PrintErr("Throat scenery: " + ex.Message); }
            }
            // the new walls take the place of the fences and old brick walls on their stretch (again if the fences are rebuilt)
            if (sfNodes.Count > 0 && sfNodes[0] != spFence)
            {
                spFence = sfNodes[0];
                foreach (var n in sfNodes) SpHide(n as MultiMeshInstance3D);
                foreach (var n in soNodes) SpHide(n as MultiMeshInstance3D);
            }
        }

        void SpHide(MultiMeshInstance3D mi)
        {
            if (mi == null || !GodotObject.IsInstanceValid(mi) || mi.Multimesh == null) return;
            var mm = mi.Multimesh;
            for (int i = 0; i < mm.InstanceCount; i++)
            {
                var t = mm.GetInstanceTransform(i); var o = t.Origin;
                bool north = o.X < -4f && o.X > -24f, south = o.X > 64f && o.X < 84f;
                if (o.Z > SpWallFrom || o.Z < SpWallTo || !(north || south)) continue;
                mm.SetInstanceTransform(i, new Transform3D(Basis.FromScale(Vector3.One * .001f), new Vector3(o.X, -20f, o.Z)));
            }
        }

        // ------------------------------------------------------------------ helpers
        List<KeyValuePair<string, Vector3>> SpTrackPoints()
        {
            var l = new List<KeyValuePair<string, Vector3>>();
            foreach (var ed in sc.Graph.Edges.Values)
            {
                if (ed == null || ed.Virtual || ed.Pts == null || ed.Pts.Count < 2) continue;
                for (float t = 0f; t <= ed.Length; t += 2f)
                {
                    Vector3 q = ed.PosAt(t);
                    if (q.Z < -1400f && q.Z > -2200f) l.Add(new KeyValuePair<string, Vector3>(ed.Id, q));
                }
            }
            return l;
        }

        static bool SpClear(List<KeyValuePair<string, Vector3>> pts, Vector3 p, float minD, string except)
        {
            foreach (var k in pts)
            {
                if (k.Key == except) continue;
                float x = k.Value.X - p.X, z = k.Value.Z - p.Z;
                if (x * x + z * z < minD * minD) return false;
            }
            return true;
        }

        // the first spot at this z, going south from x0, that is clear of every track
        static bool SpFind(List<KeyValuePair<string, Vector3>> pts, float z, float x0, float radius, out Vector3 p)
        {
            for (float x = x0; x < 110f; x += 2f) { p = new Vector3(x, 0f, z); if (SpClear(pts, p, radius, null)) return true; }
            p = Vector3.Zero; return false;
        }

        static SurfaceTool SpStart() { var st = new SurfaceTool(); st.Begin(Mesh.PrimitiveType.Triangles); return st; }

        MeshInstance3D SpAdd(SurfaceTool st, float range)
        {
            var mi = new MeshInstance3D { Mesh = st.Commit(), MaterialOverride = spMat };
            AddChild(mi); Far(mi, range); spNodes.Add(mi); return mi;
        }

        static Color SpMul(Color c, float k) { return new Color(Mathf.Min(1f, c.R * k), Mathf.Min(1f, c.G * k), Mathf.Min(1f, c.B * k), 1f); }

        // a clump of leaves for trees and shrubs: small tilted triangles round a centre
        static void SpLeaves(SurfaceTool st, RandomNumberGenerator rng, Vector3 c, float r, int count)
        {
            for (int i = 0; i < count; i++)
            {
                Vector3 p = c + new Vector3(rng.RandfRange(-r, r), rng.RandfRange(-r * .7f, r * .7f), rng.RandfRange(-r, r));
                float s = rng.RandfRange(.12f, .3f);
                Color col = SpMul(new Color(.20f, .42f, .14f), rng.RandfRange(.6f, 1.35f));
                Vector3 a = p + new Vector3(-s, 0f, rng.RandfRange(-s, s)), b = p + new Vector3(s, rng.RandfRange(-s, s), 0f), d = p + new Vector3(0f, s * 1.3f, rng.RandfRange(-s, s));
                SfV(st, a, Vector3.Up, col, Vector2.Zero); SfV(st, b, Vector3.Up, col, Vector2.Zero); SfV(st, d, Vector3.Up, col, Vector2.Zero);
            }
        }

        // ------------------------------------------------------------------ build
        void SpBuild()
        {
            spMat = new StandardMaterial3D { VertexColorUseAsAlbedo = true, Roughness = .95f, CullMode = BaseMaterial3D.CullModeEnum.Disabled };
            var pts = SpTrackPoints();
            var rng = new RandomNumberGenerator { Seed = 7231 };
            try { SpWall(pts, rng, -1f); } catch (System.Exception ex) { GD.PrintErr("North mural wall: " + ex.Message); }
            try { SpWall(pts, rng, 1f); } catch (System.Exception ex) { GD.PrintErr("South mural wall: " + ex.Message); }
            try { SpCoaches(pts); } catch (System.Exception ex) { GD.PrintErr("Old coaches: " + ex.Message); }
            try { SpBuildings(pts); } catch (System.Exception ex) { GD.PrintErr("Cabin and houses: " + ex.Message); }
            try { SpGreen(pts, rng); } catch (System.Exception ex) { GD.PrintErr("Tank and trees: " + ex.Message); }
            try { RefreshVisibilityAnchors(); } catch (System.Exception ex) { GD.PrintErr("Scenery anchors: " + ex.Message); }
        }

        // ------------------------------------------------------------------ wall
        // a point on the wall face: u metres along the piece, v up, d out toward the track
        static Vector3 SpW(Vector3 a, Vector3 dir, Vector3 n, float u, float v, float d) { return a + dir * u + n * d + Vector3.Up * v; }

        static void SpFace(SurfaceTool st, Vector3 a, Vector3 dir, Vector3 n, float d, Color c, params Vector2[] p)
        {
            for (int i = 1; i + 1 < p.Length; i++)
            {
                SfV(st, SpW(a, dir, n, p[0].X, p[0].Y, d), n, c, Vector2.Zero);
                SfV(st, SpW(a, dir, n, p[i].X, p[i].Y, d), n, c, Vector2.Zero);
                SfV(st, SpW(a, dir, n, p[i + 1].X, p[i + 1].Y, d), n, c, Vector2.Zero);
            }
        }

        static void SpRect(SurfaceTool st, Vector3 a, Vector3 dir, Vector3 n, float d, Color c, float u0, float u1, float v0, float v1)
        { SpFace(st, a, dir, n, d, c, new Vector2(u0, v0), new Vector2(u1, v0), new Vector2(u1, v1), new Vector2(u0, v1)); }

        static void SpOval(SurfaceTool st, Vector3 a, Vector3 dir, Vector3 n, float d, Color c, float u, float v, float ru, float rv, float tilt)
        {
            var p = new Vector2[10];
            for (int i = 0; i < p.Length; i++) { float t = Mathf.Tau * i / p.Length; p[i] = new Vector2(u, v) + new Vector2(Mathf.Cos(t) * ru, Mathf.Sin(t) * rv).Rotated(tilt); }
            SpFace(st, a, dir, n, d, c, p);
        }

        // painted vines hanging from the top and painted bushes and grass along the foot, all flat on the wall
        static void SpPaintGreen(SurfaceTool st, Vector3 a, Vector3 dir, Vector3 n, float len, float h, RandomNumberGenerator rng)
        {
            Color leaf = new Color(.14f, .46f, .15f);
            for (int k = 0; k < 3; k++)
            {
                float u = rng.RandfRange(.6f, len - .6f), drop = rng.RandfRange(.8f, h * .65f), v = h - .14f;
                int steps = Mathf.CeilToInt(drop / .22f);
                for (int i = 0; i < steps; i++)
                {
                    float side = i % 2 == 0 ? 1f : -1f, su = u + Mathf.Sin(i * .7f + k) * .18f, sv = v - i * .22f;
                    SpRect(st, a, dir, n, .058f, new Color(.10f, .28f, .09f), su - .02f, su + .02f, sv - .24f, sv);
                    SpOval(st, a, dir, n, .060f + i * .0002f, SpMul(leaf, rng.RandfRange(.75f, 1.45f)), su + side * .15f, sv - .1f, .17f, .09f, side * .5f);
                }
            }
            for (int k = 0; k < 2; k++)
            {
                float u = rng.RandfRange(1.1f, len - 1.1f), r = rng.RandfRange(.6f, 1f);
                for (int i = 0; i < 28; i++)
                    SpOval(st, a, dir, n, .068f + i * .0002f, SpMul(leaf, rng.RandfRange(.65f, 1.5f)), u + rng.RandfRange(-r, r), rng.RandfRange(.08f, r), .2f, .11f, rng.RandfRange(-1.2f, 1.2f));
            }
            for (float u = .15f; u < len - .15f; u += .3f)
                SpFace(st, a, dir, n, .076f, SpMul(leaf, rng.RandfRange(.7f, 1.2f)), new Vector2(u - .14f, 0f), new Vector2(u + .14f, 0f), new Vector2(u + rng.RandfRange(-.1f, .1f), rng.RandfRange(.25f, .6f)));
        }

        // original painted panels: a butterfly, a bird before the sun, paper planes, hills
        static void SpMural(SurfaceTool st, Vector3 a, Vector3 dir, Vector3 n, int kind, RandomNumberGenerator rng)
        {
            Color dark = new Color(.07f, .07f, .10f), blue = new Color(.10f, .32f, .80f), pink = new Color(.85f, .22f, .50f), orange = new Color(.95f, .52f, .10f),
                white = new Color(.93f, .92f, .86f), yellow = new Color(.95f, .80f, .15f), red = new Color(.75f, .12f, .10f), brown = new Color(.28f, .17f, .09f);
            if (kind == 0)
            {
                Color wing = rng.Randf() < .5f ? blue : orange;
                for (int s = -1; s <= 1; s += 2)
                {
                    SpOval(st, a, dir, n, .020f, dark, 5f + s * 1.35f, 3.0f, 1.45f, .90f, s * .45f);
                    SpOval(st, a, dir, n, .024f, wing, 5f + s * 1.3f, 3.0f, 1.15f, .66f, s * .45f);
                    SpOval(st, a, dir, n, .020f, dark, 5f + s * .95f, 1.75f, .90f, .65f, -s * .5f);
                    SpOval(st, a, dir, n, .024f, wing, 5f + s * .92f, 1.75f, .66f, .44f, -s * .5f);
                }
                SpOval(st, a, dir, n, .030f, dark, 5f, 2.35f, .18f, 1.1f, 0f);
                SpOval(st, a, dir, n, .030f, dark, 5f, 3.6f, .26f, .26f, 0f);
            }
            else if (kind == 1)
            {
                SpOval(st, a, dir, n, .020f, yellow, 5f, 2.55f, 1.6f, 1.6f, 0f);
                SpFace(st, a, dir, n, .024f, brown, new Vector2(1.6f, .9f), new Vector2(8.6f, 2.0f), new Vector2(8.6f, 2.12f), new Vector2(1.6f, 1.2f));
                SpOval(st, a, dir, n, .028f, pink, 5f, 2.5f, .65f, 1.05f, -.5f);
                SpOval(st, a, dir, n, .032f, blue, 4.8f, 2.35f, .35f, .85f, -.75f);
                SpOval(st, a, dir, n, .032f, pink, 5.55f, 3.45f, .42f, .40f, 0f);
                SpOval(st, a, dir, n, .036f, dark, 5.68f, 3.52f, .08f, .08f, 0f);
                SpFace(st, a, dir, n, .032f, orange, new Vector2(5.9f, 3.55f), new Vector2(6.45f, 3.38f), new Vector2(5.88f, 3.28f));
            }
            else if (kind == 2)
            {
                for (int i = 0; i < 9; i++)
                {
                    float u = .9f + i * .95f, v = 1.6f + 1.1f * Mathf.Sin(i * .8f) + rng.RandfRange(0f, .7f);
                    SpFace(st, a, dir, n, .022f, white, new Vector2(u - .45f, v + .42f), new Vector2(u + .55f, v + .10f), new Vector2(u - .1f, v));
                    SpFace(st, a, dir, n, .026f, i % 2 == 0 ? orange : red, new Vector2(u - .1f, v), new Vector2(u + .55f, v + .10f), new Vector2(u - .25f, v - .26f));
                }
            }
            else
            {
                SpOval(st, a, dir, n, .020f, orange, 7.3f, 3.2f, .7f, .7f, 0f);
                SpFace(st, a, dir, n, .024f, blue, new Vector2(.5f, .7f), new Vector2(3.4f, 3.0f), new Vector2(6.3f, .7f));
                SpFace(st, a, dir, n, .028f, new Color(.10f, .52f, .24f), new Vector2(3.3f, .7f), new Vector2(6.4f, 2.5f), new Vector2(9.5f, .7f));
                SpFace(st, a, dir, n, .032f, white, new Vector2(2.9f, 2.6f), new Vector2(3.4f, 3.0f), new Vector2(3.9f, 2.6f), new Vector2(3.4f, 2.45f));
            }
        }

        // side -1 = north of the line, +1 = south (beside the Platform 10 track)
        void SpWall(List<KeyValuePair<string, Vector3>> pts, RandomNumberGenerator rng, float side)
        {
            int n = Mathf.CeilToInt((SpWallFrom - SpWallTo) / 10f) + 1;
            var x = new float[n];
            for (int i = 0; i < n; i++)
            {
                float z = SpWallFrom - i * 10f, edge = side < 0f ? -2.25f : 61.85f;
                foreach (var k in pts)
                {
                    if (Mathf.Abs(k.Value.Z - z) >= 16f) continue;
                    float kx = k.Value.X;
                    if (side < 0f && kx < edge && kx > -40f) edge = kx;
                    if (side > 0f && kx > edge && kx < 78f) edge = kx;
                }
                x[i] = edge;
            }
            var at = new Vector3[n];
            for (int i = 0; i < n; i++)
            {
                float o = x[i];
                for (int j = Mathf.Max(0, i - 2); j <= Mathf.Min(n - 1, i + 2); j++) o = side < 0f ? Mathf.Min(o, x[j]) : Mathf.Max(o, x[j]);
                float end = Mathf.Clamp((n - 1 - i) / 5f, 0f, 1f);                    // 0 at the metro end: come in to the fence line
                at[i] = new Vector3(o + side * Mathf.Lerp(4.6f, SpWallGap, end), 0f, SpWallFrom - i * 10f);
            }
            SurfaceTool st = null; int inChunk = 0;
            for (int i = 0; i + 1 < n; i++)
            {
                Vector3 a = at[i], b = at[i + 1];
                Vector3 dir = (b - a).Normalized(); float len = a.DistanceTo(b);
                Vector3 nr = dir.Cross(Vector3.Up).Normalized(); if (nr.X * side > 0f) nr = -nr;
                if (st == null) st = SpStart();
                float h = Mathf.Lerp(SpWallLow, SpWallH, Mathf.Clamp((n - 2 - i) / 5f, 0f, 1f));
                bool painted = i % 2 == 0 && h >= SpWallH - .01f;
                Color cement = SpMul(new Color(.56f, .55f, .52f), rng.RandfRange(.88f, 1.1f));
                Color face = painted ? SpMul(new Color(.24f, .62f, .52f), rng.RandfRange(.9f, 1.1f)) : cement;
                SpRect(st, a, dir, nr, -.3f, cement, 0f, len, 0f, h);
                SpRect(st, a, dir, nr, 0f, face, 0f, len, 0f, h);
                for (float v = .5f; v < h; v += .5f) SpRect(st, a, dir, nr, .006f, SpMul(face, .82f), 0f, len, v, v + .025f);       // block joints
                if (painted) SpMural(st, a, dir, nr, (i / 2) % 4, rng);
                SpRect(st, a, dir, nr, .12f, SpMul(cement, 1.12f), 0f, len, h - .14f, h);                                          // coping
                SpRect(st, a, dir, nr, .15f, SpMul(cement, .8f), 0f, .4f, 0f, h + .2f);                                            // pier
                for (int k = 0; k < 14; k++)                                                                                         // rain stains
                {
                    float u = rng.RandfRange(.3f, len - .3f), w = rng.RandfRange(.04f, .22f), drop = rng.RandfRange(.4f, h * .55f);
                    SpFace(st, a, dir, nr, .040f + k * .0004f, SpMul(face, rng.RandfRange(.45f, .7f)), new Vector2(u - w, h - .14f), new Vector2(u + w, h - .14f), new Vector2(u, h - .14f - drop));
                }
                SpPaintGreen(st, a, dir, nr, len, h, rng);
                if (++inChunk >= 5) { SpAdd(st, 700f); st = null; inChunk = 0; }
            }
            if (st != null) SpAdd(st, 700f);
        }

        // ------------------------------------------------------------------ old blue coaches
        static ArrayMesh SpCoachMesh()
        {
            var st = SpStart();
            Color blue = new Color(.09f, .19f, .40f), pale = new Color(.42f, .60f, .76f), roof = new Color(.42f, .40f, .38f), glass = new Color(.05f, .06f, .08f),
                under = new Color(.09f, .08f, .08f), rust = new Color(.34f, .18f, .09f);
            SfBox(st, -1.6f, 1.6f, 1.25f, 3.55f, -10.9f, 10.9f, blue);
            SfBox(st, -1.62f, 1.62f, 2.30f, 3.15f, -10.9f, 10.9f, pale);
            SfBox(st, -1.45f, 1.45f, 3.55f, 3.85f, -10.9f, 10.9f, roof);
            SfBox(st, -.95f, .95f, 3.85f, 4.05f, -10.7f, 10.7f, roof);
            for (int i = 0; i < 13; i++) { float z = -8.4f + i * 1.4f; SfBox(st, -1.64f, 1.64f, 2.38f, 3.05f, z - .45f, z + .45f, glass); }
            foreach (float z in new[] { -10.1f, 10.1f }) SfBox(st, -1.63f, 1.63f, 1.30f, 3.30f, z - .42f, z + .42f, SpMul(blue, .7f));
            for (int i = 0; i < 9; i++) { float z = -9f + i * 2.25f; SfBox(st, -1.625f, 1.625f, 1.27f, 1.45f + (i % 3) * .14f, z, z + .7f, rust); }
            SfBox(st, -.9f, .9f, .75f, 1.25f, -4f, 4f, under);
            foreach (float c in new[] { -7.4f, 7.4f })
            {
                SfBox(st, -1.1f, 1.1f, .65f, 1.05f, c - 1.7f, c + 1.7f, under);
                for (int w = -1; w <= 1; w += 2) SfBox(st, -.9f, .9f, .18f, 1.0f, c + w * 1.25f - .45f, c + w * 1.25f + .45f, under);
            }
            return st.Commit();
        }

        // the pieces that reach the rail ends of the P5, P6 and P7 tracks
        void SpCoaches(List<KeyValuePair<string, Vector3>> pts)
        {
            var mesh = SpCoachMesh();
            foreach (var ed in sc.Graph.Edges.Values)
            {
                if (ed == null || ed.Virtual || ed.Id == null) continue;
                if (ed.Id != "sk_p5_0" && ed.Id != "sk_p6_0" && ed.Id != "sk_p7_0") continue;
                for (float s = 12f; s < ed.Length - 12f; s += 23f)
                {
                    Vector3 p = ed.PosAt(s);
                    if (p.Z > SpCoachFrom || p.Z < SpCoachTo) continue;
                    Vector3 d = ed.DirAt(s); d.Y = 0f; d = d.Normalized();
                    // leave a gap where another track crosses or comes too close
                    if (!SpClear(pts, p, 3.3f, ed.Id) || !SpClear(pts, p + d * 9f, 3.3f, ed.Id) || !SpClear(pts, p - d * 9f, 3.3f, ed.Id)) continue;
                    var mi = new MeshInstance3D { Mesh = mesh, MaterialOverride = spMat, Transform = new Transform3D(Basis.LookingAt(d, Vector3.Up), p) };
                    AddChild(mi); Far(mi, 700f); spNodes.Add(mi);
                }
            }
        }

        // ------------------------------------------------------------------ cabin and houses
        // w across the line (x), l along it (z). The front (doors) faces north, toward the running lines.
        static void SpRoom(SurfaceTool st, float w, float l, float y0, float h, Color wall, bool glassBand)
        {
            Color trim = new Color(.50f, .18f, .13f), glass = new Color(.10f, .16f, .22f), frame = new Color(.85f, .84f, .80f), door = new Color(.14f, .30f, .24f);
            float hw = w * .5f, hl = l * .5f;
            SfBox(st, -hw, hw, y0, y0 + h, -hl, hl, wall);
            SfBox(st, -hw - .3f, hw + .3f, y0 + h, y0 + h + .18f, -hl - .3f, hl + .3f, trim);        // roof slab
            SfBox(st, -hw, hw, y0 + h + .18f, y0 + h + .55f, -hl, -hl + .15f, wall);
            SfBox(st, -hw, hw, y0 + h + .18f, y0 + h + .55f, hl - .15f, hl, wall);
            if (glassBand)
            {
                SfBox(st, -hw - .04f, hw + .04f, y0 + .9f, y0 + 2.2f, -hl + .3f, hl - .3f, glass);
                for (float z = -hl + .3f; z <= hl; z += 1f) SfBox(st, -hw - .08f, hw + .08f, y0 + .85f, y0 + 2.25f, z - .04f, z + .04f, frame);
                return;
            }
            SfBox(st, -hw - .05f, -hw, y0, y0 + 2.1f, -.55f, .55f, door);
            foreach (float z in new[] { -hl * .6f, hl * .6f })
            {
                SfBox(st, -hw - .04f, hw + .04f, y0 + 1.0f, y0 + 2.1f, z - .6f, z + .6f, glass);
                SfBox(st, -hw - .25f, hw + .25f, y0 + 2.2f, y0 + 2.3f, z - .8f, z + .8f, trim);          // sunshade
            }
        }

        // the nearest z to the wanted one where a building fits between the P4 and P5 tracks, clear of crossovers and of the other buildings
        static bool SpSlot(List<KeyValuePair<string, Vector3>> pts, List<float> used, float wanted, out Vector3 p)
        {
            for (int i = 0; i < 80; i++)
            {
                float z = wanted + (i % 2 == 0 ? 1f : -1f) * ((i + 1) / 2) * 4f;
                bool ok = true;
                foreach (var u in used) if (Mathf.Abs(u - z) < 15f) ok = false;
                for (float dz = -6f; ok && dz <= 9f; dz += 1.5f) if (!SpClear(pts, new Vector3(SpRoomX, 0f, z + dz), 4.8f, null)) ok = false;
                if (ok) { p = new Vector3(SpRoomX, 0f, z); used.Add(z); return true; }
            }
            p = Vector3.Zero; return false;
        }

        void SpBuildings(List<KeyValuePair<string, Vector3>> pts)
        {
            var used = new List<float>(); Vector3 p;
            if (SpSlot(pts, used, SpCabinZ, out p))
            {
                var st = SpStart();
                SpRoom(st, 4.6f, 7f, 0f, 3f, new Color(.80f, .70f, .48f), false);
                SpRoom(st, 4.6f, 7f, 3.18f, 2.8f, new Color(.80f, .70f, .48f), true);
                for (int i = 0; i < 12; i++) SfBox(st, -1.1f, .1f, i * .26f, i * .26f + .12f, 8.2f - i * .4f, 8.6f - i * .4f, new Color(.30f, .30f, .32f));   // stairs at one end
                SfBox(st, -2.42f, -2.3f, 4.55f, 4.95f, -2f, 2f, new Color(.95f, .80f, .10f));              // name board
                SpAdd(st, 900f).Position = p;
            }
            else GD.PrintErr("Throat scenery: no clear spot for the cabin");
            var colours = new[] { new Color(.66f, .74f, .72f), new Color(.84f, .58f, .46f) };
            var wanted = new[] { SpHouseZ, SpHouse2Z };
            for (int h = 0; h < 2; h++)
            {
                if (!SpSlot(pts, used, wanted[h], out p)) { GD.PrintErr("Throat scenery: no clear spot for house " + (h + 1)); continue; }
                var st = SpStart();
                SpRoom(st, 5f, 9f, 0f, 3.2f, colours[h], false);
                SfBox(st, -3.1f, -2.5f, 0f, .15f, -4.5f, 4.5f, new Color(.55f, .54f, .50f));              // step
                SfBox(st, -1f, .4f, 3.75f, 4.75f, 1.5f, 2.9f, new Color(.06f, .06f, .07f));              // water tank on the roof
                SpAdd(st, 900f).Position = p;
            }
        }

        // ------------------------------------------------------------------ water tank, trees and shrubs
        void SpGreen(List<KeyValuePair<string, Vector3>> pts, RandomNumberGenerator rng)
        {
            Vector3 p;
            if (!SpFind(pts, SpTankZ, 6f, 6f, out p)) return;
            var st = SpStart();
            Color conc = new Color(.66f, .64f, .58f), band = new Color(.50f, .20f, .14f);
            for (int x = -1; x <= 1; x += 2)
                for (int z = -1; z <= 1; z += 2) SfBox(st, x * 1.8f - .18f, x * 1.8f + .18f, 0f, 7f, z * 1.8f - .18f, z * 1.8f + .18f, conc);
            SfBox(st, -2f, 2f, 3.4f, 3.6f, -2f, 2f, conc);
            SfBox(st, -2.6f, 2.6f, 7f, 9.6f, -2.6f, 2.6f, conc);
            SfBox(st, -2.65f, 2.65f, 8.1f, 8.6f, -2.65f, 2.65f, band);
            SfBox(st, -2.8f, 2.8f, 9.6f, 9.85f, -2.8f, 2.8f, conc);
            SpAdd(st, 900f).Position = p;
            var g = SpStart();
            for (int i = 0; i < 40; i++)
            {
                Vector3 q = p + new Vector3(rng.RandfRange(-9f, 14f), 0f, rng.RandfRange(-30f, 30f));
                bool tree = i % 5 == 0;
                if (!SpClear(pts, q, tree ? 6f : 3.8f, null) || (Mathf.Abs(q.X - p.X) < 4f && Mathf.Abs(q.Z - p.Z) < 4f)) continue;
                if (tree)
                {
                    SfBox(g, q.X - .2f, q.X + .2f, 0f, 2.8f, q.Z - .2f, q.Z + .2f, new Color(.28f, .18f, .10f));
                    SpLeaves(g, rng, q + Vector3.Up * 4.2f, 2.1f, 320);
                }
                else SpLeaves(g, rng, q + Vector3.Up * .5f, .8f, 60);
            }
            SpAdd(g, 600f);
        }
    }
}
