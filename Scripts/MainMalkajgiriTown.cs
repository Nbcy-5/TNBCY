using Godot;
using System.Collections.Generic;

namespace TNBCY
{
    // v5.194 / APK 238: Malkajgiri town. Around the raised station: streets with houses, flats and shops of the Moula Ali kind (the meshes of MainMoulaliTown.cs),
    // on the south side beyond the east end an industrial area with blue roof godowns, small factories with chimneys and parked trucks, and forest all round and along
    // the slope. Nothing is put near a track or on the embankment: every item is first checked against a grid of the track (MktFree).
    // Built in small steps from MksTick (MainMalkajgiriStation.cs), after the Moula Ali town (it needs that town's house meshes). Station distances: u along, v north (+) / south (-).
    // NOTE: written without a compiler or a test run: look for "Malkajgiri town built" in the Output panel.
    public partial class Main
    {
        int mktStage; bool mktFailed; object mktGraph;
        Node3D mktRoot;
        const float MktCell = 8f;
        readonly HashSet<long> mktBlocked = new HashSet<long>();
        System.Random mktRng;

        internal void MktTick()
        {
            if (mktFailed || sc == null || sc.Graph == null || !MalkajgiriLine.Ready || !mtEnabled || mtStage < 6) return;
            if (!ReferenceEquals(mktGraph, sc.Graph))
            {
                if (mktRoot != null && IsInstanceValid(mktRoot)) mktRoot.QueueFree();
                mktRoot = null; mktStage = 0; mktGraph = sc.Graph;
            }
            if (mktStage > 6) return;
            int s = mktStage++;
            try
            {
                if (s == 0) { mktRoot = new Node3D(); AddChild(mktRoot); mktRng = new System.Random(5194); MktGrid(); }
                else if (s == 1) { MktStreets(1f); MktHouses(1f); }
                else if (s == 2) { MktStreets(-1f); MktHouses(-1f); }
                else if (s == 3) MktIndustry();
                else if (s == 4) MktForestAround();
                else if (s == 5) MktForestSlope();
                else { try { RefreshVisibilityAnchors(); } catch (System.Exception) { } GD.Print("Malkajgiri town built: streets, houses, shops, godowns, factories and forest"); }
            }
            catch (System.Exception ex) { mktFailed = true; GD.PrintErr("Malkajgiri town step " + s + ": " + ex.Message); }
        }

        // ------------------------------------------------------------------ keeping clear of the track
        static long MktKey(int x, int z) { return ((long)x << 32) ^ (uint)z; }

        void MktGrid()
        {
            mktBlocked.Clear();
            foreach (var e in sc.Graph.Edges.Values)
                foreach (var p in e.Pts)
                {
                    float r = 11f + 1.6f * Mathf.Max(0f, p.Y);                  // embankment slopes reach further where the track is high
                    if (MalkajgiriRaise.IsStationEdge(e.Id)) r = 40f;           // the station mound and platforms
                    int cx = Mathf.FloorToInt(p.X / MktCell), cz = Mathf.FloorToInt(p.Z / MktCell), n = Mathf.CeilToInt(r / MktCell);
                    for (int i = -n; i <= n; i++)
                        for (int j = -n; j <= n; j++)
                            if ((i * i + j * j) * MktCell * MktCell <= r * r + MktCell * MktCell) mktBlocked.Add(MktKey(cx + i, cz + j));
                }
        }

        // true when a round spot of this radius is clear of every track and on the ground
        bool MktFree(Vector3 p, float radius)
        {
            for (float dx = -radius; dx <= radius + .1f; dx += Mathf.Max(1f, radius))
                for (float dz = -radius; dz <= radius + .1f; dz += Mathf.Max(1f, radius))
                    if (mktBlocked.Contains(MktKey(Mathf.FloorToInt((p.X + dx) / MktCell), Mathf.FloorToInt((p.Z + dz) / MktCell)))) return false;
            return EmbDepthAt(p) < 1.5f;
        }

        static Vector3 MktAt(float u, float v) { var p = MalkajgiriLine.StPoint(u, v); p.Y = 0f; return p; }

        // ------------------------------------------------------------------ streets
        // one street piece from a to b, 6 m wide with a dashed centre line, left out where it would reach a track
        void MktRoadPiece(SurfaceTool st, Vector3 a, Vector3 b)
        {
            if (!MktFree(a, 3f) || !MktFree(b, 3f) || !MktFree((a + b) * .5f, 3f)) return;
            Vector3 d = (b - a).Normalized(), r = Right(d);
            a.Y = -EmbDepthAt(a) + .07f; b.Y = -EmbDepthAt(b) + .07f;
            Color asp = new Color(.20f, .20f, .21f), sand = new Color(.46f, .42f, .35f), line = new Color(.84f, .84f, .76f);
            SoQuad(st, a - r * 2.6f, a + r * 2.6f, b + r * 2.6f, b - r * 2.6f, Vector3.Up, asp);
            SoQuad(st, a - r * 3.3f, a - r * 2.6f, b - r * 2.6f, b - r * 3.3f, Vector3.Up, sand);
            SoQuad(st, a + r * 2.6f, a + r * 3.3f, b + r * 3.3f, b + r * 2.6f, Vector3.Up, sand);
            Vector3 lift = Vector3.Up * .012f, m = a.Lerp(b, .45f);
            SoQuad(st, a - r * .07f + lift, a + r * .07f + lift, m + r * .07f + lift, m - r * .07f + lift, Vector3.Up, line);
        }

        void MktStreets(float side)
        {
            var mat = new StandardMaterial3D { VertexColorUseAsAlbedo = true, VertexColorIsSrgb = true, Roughness = .93f, CullMode = BaseMaterial3D.CullModeEnum.Disabled };
            for (float from = -240f; from < 1000f; from += 200f)
            {
                var st = MlyStart();
                foreach (float v in new[] { 49f, 95f })
                    for (float u = from; u < from + 200f && u < 1000f; u += 10f) MktRoadPiece(st, MktAt(u, side * v), MktAt(u + 10f, side * v));
                // a cross street every 200 m; it stops short of the other two so no two road surfaces lie on each other
                for (float v = 52.5f; v < 91f; v += 9.75f) MktRoadPiece(st, MktAt(from + 40f, side * v), MktAt(from + 40f, side * Mathf.Min(v + 9.75f, 91.5f)));
                var mi = new MeshInstance3D { Mesh = st.Commit(), MaterialOverride = mat, VisibilityRangeEnd = 900f };
                mktRoot.AddChild(mi);
            }
        }

        // ------------------------------------------------------------------ houses, flats and shops
        void MktHouses(float side)
        {
            var cells = new Dictionary<(long, int), List<Transform3D>>();
            Vector3 north = MalkajgiriLine.StLeft;
            // three rows: |v| of the front face, and the way the front looks (towards the track = -side, away = +side)
            var rows = new[] { (56f, -side), (88f, side), (103f, -side) };
            float[] widths = { 8.6f, 9f, 9.6f, 14f, 7f };
            foreach (var (front, facing) in rows)
            {
                float u = -230f + mktRng.Next(0, 12);
                while (u < 990f)
                {
                    int type = mktRng.Next(0, 5);
                    if (front < 60f && u > 150f && u < 750f && mktRng.NextDouble() < .5) type = 2;       // the bazaar beside the station
                    float w = widths[type], uc = u + w * .5f;
                    u += w + 3f + (float)mktRng.NextDouble() * 6f;
                    float cross = Mathf.PosMod(uc + 200f, 200f);                                          // keep the cross streets open (they lie at u = -200, 0, 200 ...)
                    if (cross < w * .5f + 4f || cross > 200f - w * .5f - 4f) continue;
                    Vector3 toRoad = north * facing;
                    Vector3 pos = MktAt(uc, side * front);
                    if (!MktFree(pos - toRoad * 5f, 7f)) continue;
                    pos.Y = -EmbDepthAt(pos);
                    var tf = new Transform3D(new Basis(toRoad, Vector3.Up, toRoad.Cross(Vector3.Up)), pos);
                    var key = (ScKey(pos.X, pos.Z, 300f), type * 4 + mktRng.Next(0, 4));
                    List<Transform3D> l; if (!cells.TryGetValue(key, out l)) { l = new List<Transform3D>(); cells[key] = l; }
                    l.Add(tf);
                    if (type == 2 && front < 60f) MktShopSigns(tf, toRoad);
                }
            }
            foreach (var kv in cells) MktMulti(mtHouseMesh[kv.Key.Item2], mtHouseMat, kv.Value, 600f);
        }

        void MktShopSigns(Transform3D tf, Vector3 toRoad)
        {
            for (int k = 0; k < 3; k++)
            {
                var l = new Label3D { Text = MtShopNames[mktRng.Next(MtShopNames.Length)], FontSize = 40, PixelSize = .0095f, Modulate = new Color(.98f, .96f, .88f), OutlineModulate = new Color(.05f, .05f, .06f), OutlineSize = 8, Shaded = false, DoubleSided = false, VisibilityRangeEnd = 110f };
                mktRoot.AddChild(l);
                l.Transform = new Transform3D(Basis.LookingAt(-toRoad, Vector3.Up), tf * new Vector3(.17f, 3.35f, -3.2f + k * 3.2f));
            }
        }

        void MktMulti(Mesh mesh, Material mat, List<Transform3D> list, float range)
        {
            if (list.Count == 0) return;
            var mm = new MultiMesh { TransformFormat = MultiMesh.TransformFormatEnum.Transform3D, Mesh = mesh, InstanceCount = list.Count };
            Vector3 centre = Vector3.Zero;
            foreach (var t in list) centre += t.Origin;
            centre /= list.Count;
            for (int i = 0; i < list.Count; i++) mm.SetInstanceTransform(i, new Transform3D(list[i].Basis, list[i].Origin - centre));
            var mi = new MultiMeshInstance3D { Multimesh = mm, MaterialOverride = mat, VisibilityRangeEnd = range };
            mktRoot.AddChild(mi); mi.Position = centre;
        }

        // ------------------------------------------------------------------ industries: blue roof godowns and small factories (front at x = 0, body towards -x)
        static ArrayMesh MktGodown(Color wall, Color roof, bool factory)
        {
            var st = MlyStart();
            const float D = 14f, H = 6f; float W = factory ? 18f : 26f;
            Color grey = new Color(.45f, .47f, .50f), dark = new Color(.14f, .17f, .21f), brick = new Color(.55f, .28f, .20f);
            MtB(st, -D, 0f, 0f, H, -W * .5f, W * .5f, wall);
            MtB(st, -D - .04f, .04f, 0f, .9f, -W * .5f - .04f, W * .5f + .04f, MtK(wall, .7f));
            foreach (float z in new[] { -W * .25f, W * .25f })
            {
                MtB(st, 0f, .1f, 0f, 4.2f, z - 2f, z + 2f, grey);                  // rolling shutters
                MtB(st, 0f, .35f, 4.2f, 4.5f, z - 2.2f, z + 2.2f, MtK(grey, .8f));
            }
            for (float z = -W * .5f + 2f; z < W * .5f - 1f; z += 4f) MtB(st, 0f, .08f, 4.7f, 5.4f, z - .7f, z + .7f, dark);
            MtGable(st, D, W, H, 2f, roof, wall);
            if (factory)
            {
                MtB(st, -D - 2.6f, -D - 1f, 0f, 16f, -W * .5f + 1f, -W * .5f + 2.6f, brick);
                MtB(st, -D - 2.7f, -D - .9f, 14f, 15f, -W * .5f + .9f, -W * .5f + 2.7f, new Color(.9f, .9f, .88f));
            }
            return st.Commit();
        }

        void MktIndustry()
        {
            Color blue = new Color(.10f, .32f, .72f);
            var meshes = new[]
            {
                MktGodown(new Color(.86f, .86f, .83f), blue, false), MktGodown(new Color(.74f, .70f, .60f), MtK(blue, 1.25f), false), MktGodown(new Color(.80f, .78f, .74f), blue, true)
            };
            var lists = new[] { new List<Transform3D>(), new List<Transform3D>(), new List<Transform3D>() };
            var trucks = new SurfaceTool[] { MlyStart() };
            Vector3 north = MalkajgiriLine.StLeft;
            int made = 0, parked = 0;
            foreach (float v in new[] { -135f, -175f, -215f })
                for (float u = 620f; u < 1350f; u += 36f)
                {
                    Vector3 pos = MktAt(u, v);
                    if (!MktFree(pos - north * 7f, 15f)) continue;
                    pos.Y = -EmbDepthAt(pos);
                    int kind = mktRng.Next(5) == 0 ? 2 : mktRng.Next(2);
                    lists[kind].Add(new Transform3D(new Basis(north, Vector3.Up, north.Cross(Vector3.Up)), pos));
                    made++;
                    Vector3 yard = pos + north * 9f;
                    if (mktRng.Next(2) == 0 && MktFree(yard, 4f)) { MktTruck(trucks[0], yard, MalkajgiriLine.StDir); parked++; }
                }
            for (int i = 0; i < 3; i++) MktMulti(meshes[i], mtMat, lists[i], 900f);
            if (parked > 0)
            {
                var mi = new MeshInstance3D { Mesh = trucks[0].Commit(), MaterialOverride = mtMat, VisibilityRangeEnd = 500f };
                mktRoot.AddChild(mi);
            }
            GD.Print("Malkajgiri industry: " + made + " godowns and factories");
        }

        void MktTruck(SurfaceTool st, Vector3 p, Vector3 d)
        {
            var b = Basis.LookingAt(d, Vector3.Up);
            Color[] cab = { new Color(.80f, .30f, .08f), new Color(.14f, .40f, .24f), new Color(.75f, .12f, .10f) };
            MlyAddBox(st, p + Vector3.Up * 2f, new Vector3(2.4f, 2.2f, 5.2f), b, new Color(.55f, .50f, .40f));
            MlyAddBox(st, p + d * 3.6f + Vector3.Up * 1.7f, new Vector3(2.3f, 2f, 1.7f), b, cab[mktRng.Next(3)]);
            foreach (float z in new[] { -1.8f, 3.4f }) MlyAddBox(st, p + d * z + Vector3.Up * .5f, new Vector3(2.5f, 1f, 1f), b, new Color(.05f, .05f, .06f));
        }

        // ------------------------------------------------------------------ forest
        void MktPlant(Dictionary<long, List<Transform3D>> cells, Vector3 p)
        {
            if (!MktFree(p, 3f)) return;
            p.Y = -EmbDepthAt(p);
            float k = .7f + .8f * (float)mktRng.NextDouble();
            var basis = new Basis(Vector3.Up, (float)mktRng.NextDouble() * Mathf.Tau).Scaled(new Vector3(k, k * (.85f + .4f * (float)mktRng.NextDouble()), k));
            long key = ScKey(p.X, p.Z, 260f);
            List<Transform3D> l; if (!cells.TryGetValue(key, out l)) { l = new List<Transform3D>(); cells[key] = l; }
            l.Add(new Transform3D(basis, p));
        }

        void MktPlantAll(Dictionary<long, List<Transform3D>> cells)
        {
            var trunk = new CylinderMesh { TopRadius = .18f, BottomRadius = .3f, Height = 3f, RadialSegments = 5, Rings = 1 };
            var crown = new SphereMesh { Radius = 2.3f, Height = 4.2f, RadialSegments = 7, Rings = 4 };
            var bark = Mat(new Color(.30f, .21f, .13f));
            var leaves = new[] { Mat(new Color(.13f, .33f, .11f)), Mat(new Color(.22f, .40f, .12f)), Mat(new Color(.09f, .25f, .12f)) };
            int c = 0;
            foreach (var kv in cells)
            {
                var low = new List<Transform3D>(); var high = new List<Transform3D>();
                foreach (var t in kv.Value)
                {
                    low.Add(new Transform3D(t.Basis, t.Origin + t.Basis.Y * 1.5f));
                    high.Add(new Transform3D(t.Basis, t.Origin + t.Basis.Y * 4.3f));
                }
                MktMulti(trunk, bark, low, 500f);
                MktMulti(crown, leaves[c++ % 3], high, 800f);
            }
        }

        void MktForestAround()
        {
            var cells = new Dictionary<long, List<Transform3D>>();
            for (int i = 0; i < 2600; i++)
            {
                float u = -520f + (float)mktRng.NextDouble() * 2000f;
                float side = mktRng.Next(2) == 0 ? 1f : -1f;
                float v = 42f + (float)mktRng.NextDouble() * 270f;
                bool town = u > -250f && u < 1010f && v < 115f;                                 // streets and houses
                bool industry = side < 0f && u > 600f && u < 1360f && v > 115f && v < 232f;     // godowns
                if (town || industry) continue;
                MktPlant(cells, MktAt(u, side * v));
            }
            MktPlantAll(cells);
        }

        // forest beside the slope, from the station towards Moula Ali (it stops well before Moula Ali's yard)
        void MktForestSlope()
        {
            var cells = new Dictionary<long, List<Transform3D>>();
            TEdge e;
            if (!sc.Graph.Edges.TryGetValue("mk_d_ext", out e)) return;
            for (float s = 450f; s < e.Length; s += 9f)
            {
                Vector3 p = e.PosAt(s), r = Right(e.DirAt(s));
                if (p.Z < -6000f || p.X > -420f) break;
                p.Y = 0f;
                for (int side = -1; side <= 1; side += 2)
                    MktPlant(cells, p + r * (side * (28f + (float)mktRng.NextDouble() * 110f)));
            }
            MktPlantAll(cells);
        }
    }
}
