using Godot;
using System.Collections.Generic;

namespace TNBCY
{
    // v5.169 / APK 213: scenery upgrade on both sides of the line from Secunderabad to the road tunnel (MainTunnelCrossing.cs, Data/tunnel_crossing.json).
    //  1. Three big landmarks stand beside the line just BEFORE the tunnel (coming from Secunderabad): a large factory (sawtooth roof, brick chimney, tanks, water tower, office block, loading dock),
    //     a political party head office (portico with columns, banner board, flag poles, gate) and a memorial hall (marble hall with a dome, obelisk with a flame, martyrs' walls, fence and gate).
    //     Each has a signboard (Label3D). They are made of boxes in code (no model files) and each is one mesh.
    //  2. Taller flats: four and five storey blocks (the same TsbArt.Block art as the other buildings, but with 4 or 5 floors) beside the line on both sides, from 160 m past the platform end to the tunnel,
    //     with compound walls and trees. They go into the free spots between the buildings that are already there.
    // SCENERY RULES (SCENERY_RULES.txt): only beside the tracks. Every spot is at least 23 m outside the outermost track (behind the service road of MainScnRules.cs and MainSecCorridor.cs), is never between
    // tracks (ScnBetweenTracks), keeps clear of level crossings, platforms, the footbridge, walls, other buildings and 30 m either side of the tunnel, and stands on the (lowered) ground of the embankment.
    // Blocks are drawn with MultiMesh in 200 m cells and hidden with distance (600 m). Started by BushAuto (LmkTick) after the corridor road is built. Every step is inside try / catch.
    // v5.173 / APK 217: lmkNote (shown in the scenery status line, MainScnStatus.cs) says what was placed and, for the spots that were refused, WHY (lmkWhy counts per rule). The rules are a little looser:
    //    ground may differ 1.2 m under a footprint (was .8, so a big plot on the foot of the embankment is allowed), 20 m from a track (was 22), 6 m from a hoarding or building zone (was 10),
    //    and the search goes 90 m either way along the line and 50 m further out (was 60 and 30).
    public partial class Main
    {
        bool lmkDone; object lmkGraph; int lmkWait, lmkIdle;
        string lmkNote = "not run";
        readonly int[] lmkWhy = new int[8];
        static readonly string[] lmkWhyNames = { "overlap", "crossing", "tunnel", "wall or platform", "track too close", "other building", "uneven ground", "between tracks" };
        readonly List<Node> lmkNodes = new List<Node>();
        readonly Dictionary<string, TsbBatch> lmkBatches = new Dictionary<string, TsbBatch>();
        TsbModel[] lmkBlocks;
        static readonly Dictionary<string, Material> lmkMats = new Dictionary<string, Material>();

        internal void LmkTick()
        {
            if (sc == null || sc.Graph == null) return;
            if (lmkDone && !ReferenceEquals(lmkGraph, sc.Graph)) { LmkClear(); lmkDone = false; lmkWait = 0; lmkIdle = 0; }
            if (lmkDone) return;
            if (!(embReady || embGiveUp)) return;
            if (!(tsbOff || ReferenceEquals(tsbGraph, sc.Graph))) return;
            if (!corDone || !ReferenceEquals(corGraph, sc.Graph)) { if (++lmkIdle < 240) { lmkWait = 0; return; } }    // wait for the corridor road, but never for ever (2 minutes)
            if (++lmkWait < 6) return;
            lmkDone = true; lmkGraph = sc.Graph;
            try { LmkBuild(); } catch (System.Exception ex) { GD.PrintErr("Landmarks: " + ex.Message); lmkNote = "ERROR " + ex.Message; }
        }

        void LmkClear()
        {
            foreach (var n in lmkNodes) if (n != null && GodotObject.IsInstanceValid(n)) n.QueueFree();
            lmkNodes.Clear(); lmkBatches.Clear(); lmkNote = "not run";
        }

        // ------------------------------------------------------------------ materials and batches
        static Material LmkFlat(Color c, float rough = .85f, bool glow = false)
        {
            string key = c.ToHtml() + rough.ToString("0.00") + (glow ? "g" : "");
            Material m; if (lmkMats.TryGetValue(key, out m)) return m;
            var sm = new StandardMaterial3D { AlbedoColor = c, Roughness = rough, CullMode = BaseMaterial3D.CullModeEnum.Back };
            if (glow) { sm.EmissionEnabled = true; sm.Emission = c; sm.EmissionEnergyMultiplier = 1.6f; }
            return lmkMats[key] = sm;
        }

        void LmkPut(Mesh mesh, float far, Transform3D t, Color paint = default)
        {
            string key = mesh.GetInstanceId() + "|" + ScKey(t.Origin.X, t.Origin.Z, 200f);
            TsbBatch b; if (!lmkBatches.TryGetValue(key, out b)) lmkBatches[key] = b = new TsbBatch { Mesh = mesh, Far = far };
            b.T.Add(t); b.C.Add(paint);
        }

        void LmkFlushBatches()
        {
            foreach (var b in lmkBatches.Values)
            {
                if (b.T.Count == 0) continue;
                var mm = new MultiMesh { TransformFormat = MultiMesh.TransformFormatEnum.Transform3D, UseCustomData = true, Mesh = b.Mesh };
                mm.InstanceCount = b.T.Count;
                Vector3 mid = Vector3.Zero; foreach (var t0 in b.T) mid += t0.Origin; mid /= b.T.Count;
                for (int i = 0; i < b.T.Count; i++) { var t = b.T[i]; t.Origin -= mid; mm.SetInstanceTransform(i, t); mm.SetInstanceCustomData(i, b.C[i]); }
                var node = new MultiMeshInstance3D { Multimesh = mm, Position = mid, VisibilityRangeEnd = b.Far, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off };
                AddChild(node); lmkNodes.Add(node);
            }
            lmkBatches.Clear();
        }

        void LmkLabel(Node3D parent, string text, Vector3 pos, int fontSize, float pixel, Color col)
        {
            var l = new Label3D { Text = text, FontSize = fontSize, PixelSize = pixel, Modulate = col, OutlineSize = 8, OutlineModulate = new Color(0f, 0f, 0f, 1f), Shaded = false, DoubleSided = false, Position = pos };
            l.VisibilityRangeEnd = 450f;
            parent.AddChild(l);
        }

        // ------------------------------------------------------------------ finding a spot
        bool LmkNo(int why) { lmkWhy[why]++; return false; }

        // nine points of the footprint are clear of tracks, walls, crossings, stacks, the footbridge, other buildings and the tunnel; the ground under it is level enough. gy = the lowest ground level there
        bool LmkFootOk(Dictionary<long, List<Vector3>> grid, Vector3 c, Vector3 along, Vector3 away, float hw, float hd, List<Vector3> xings, List<Vector3> stacks,
            List<Vector4> placed, Vector3 tp, Vector3 td, out float gy)
        {
            gy = 0f;
            float r = Mathf.Max(hw, hd);
            foreach (var q in placed) { float ex = q.X - c.X, ez = q.Y - c.Z, min = q.Z + r + 2f; if (ex * ex + ez * ez < min * min) return LmkNo(0); }
            if (BushNear(xings, c, 35f + r * .5f) || BushNear(stacks, c, 14f + r * .5f)) return LmkNo(1);
            float alc = (c.X - tp.X) * td.X + (c.Z - tp.Z) * td.Z;
            if (Mathf.Abs(alc) < hw + 30f) return LmkNo(2);
            float dmin = 1e9f, dmax = -1e9f;
            for (int i = -1; i <= 1; i++)
                for (int k = -1; k <= 1; k++)
                {
                    Vector3 q = c + along * (i * hw) + away * (k * hd); q.Y = 0f;
                    float al = (q.X - tp.X) * td.X + (q.Z - tp.Z) * td.Z; if (Mathf.Abs(al) < 30f) return LmkNo(2);
                    if (BushNear(bwlWallPts, q, 9f) || BushNear(soWallPts, q, 7f) || BushNear(soRoadPts, q, 9f) || PfFobZone(q)) return LmkNo(3);
                    if (!TsbClear(grid, q, 20f)) return LmkNo(4);
                    if (HrdInZone(q, 6f)) return LmkNo(5);
                    float dp = EmbDepthAt(q); if (dp < dmin) dmin = dp; if (dp > dmax) dmax = dp;
                }
            if (dmax - dmin > 1.2f) return LmkNo(6);
            if (ScnBetweenTracks(new Vector3(c.X, 0f, c.Z), away, along, 60f)) return LmkNo(7);
            gy = -dmax;
            return true;
        }

        int LmkIndexAt(float[] sK, float s)
        {
            int best = 0; float bd = 1e30f;
            for (int k = 0; k < sK.Length; k++) { float dd = Mathf.Abs(sK[k] - s); if (dd < bd) { bd = dd; best = k; } }
            return best;
        }

        // looks for a spot for a landmark near the distance targetS along the line (up to 90 m either way), on prefSide first, then on the other side
        bool LmkFind(List<BwlPt> path, float[] sK, float[] maxA, float[] minA, float targetS, int prefSide, float hw, float hd,
            Dictionary<long, List<Vector3>> grid, List<Vector3> xings, List<Vector3> stacks, List<Vector4> placed, Vector3 tp, Vector3 td,
            out Vector3 c, out Vector3 away, out Vector3 along, out float gy)
        {
            c = Vector3.Zero; away = Vector3.Right; along = Vector3.Forward; gy = 0f;
            for (int off = 0; off <= 90; off += 10)
                for (int sg = -1; sg <= 1; sg += 2)
                {
                    if (off == 0 && sg == 1) continue;
                    int k = LmkIndexAt(sK, targetS + off * sg);
                    for (int sd = 0; sd < 2; sd++)
                    {
                        int side = sd == 0 ? prefSide : 1 - prefSide;
                        Vector3 d = path[k].D; Vector3 aw = side == 0 ? Right(d) : -Right(d);
                        float ext = side == 0 ? maxA[k] : -minA[k];
                        for (float lat = ext + 23f + hd; lat <= ext + 23f + hd + 50f; lat += 6f)
                        {
                            Vector3 cc = path[k].P + aw * lat; cc.Y = 0f;
                            float g;
                            if (!LmkFootOk(grid, cc, d, aw, hw, hd, xings, stacks, placed, tp, td, out g)) continue;
                            c = cc; away = aw; along = d; gy = g; return true;
                        }
                    }
                }
            return false;
        }

        // ------------------------------------------------------------------ build
        void LmkBuild()
        {
            for (int i = 0; i < lmkWhy.Length; i++) lmkWhy[i] = 0;
            TStation stn = null;
            foreach (var st in sc.Graph.Stations)
                if (st != null && st.Edge != null && !st.Edge.Virtual && RTIsSec(st) && st.Edge.Id == "d0") { stn = st; break; }
            if (stn == null) { lmkNote = "no Secunderabad station found"; return; }
            float lo, b0, b1; SbmPlan(stn, out lo, out b0, out b1);
            TEdge e = stn.Edge;
            var rc = new RouteCentre(sc.Graph);
            float tunS = SfTunnelS(rc); if (tunS <= 0f) { lmkNote = "no road tunnel found, nothing added"; return; }                   // without the road tunnel nothing is added
            float sB1 = SfRouteS(rc, e.PosAt(Mathf.Min(b1, e.Length)));
            float endS = tunS - 45f;
            float walk = endS - sB1 - 20f; if (walk < 200f) { lmkNote = "line to the tunnel too short " + (int)walk + " m"; return; }
            rc.At(tunS, out Vector3 tp, out Vector3 td); tp.Y = 0f; td.Y = 0f;
            if (td.LengthSquared() < 1e-6f) { lmkNote = "tunnel direction not found"; return; }
            td = td.Normalized();
            var path = BwlWalk(e, Mathf.Min(b1 + 20f, e.Length), walk, true);
            int n = path.Count; if (n < 8) { lmkNote = "line path too short"; return; }
            var sK = new float[n]; sK[0] = sB1 + 20f;
            for (int k = 1; k < n; k++) sK[k] = sK[k - 1] + (path[k].P - path[k - 1].P).Length();

            var rawMax = new float[n]; var rawMin = new float[n]; var maxA = new float[n]; var minA = new float[n];
            for (int k = 0; k < n; k++) { Vector3 d = path[k].D; ScnExtent(path[k].P, d, Right(d), out rawMin[k], out rawMax[k]); }
            for (int k = 0; k < n; k++)
            {
                float mx = 0f, mn = 0f;
                for (int j = Mathf.Max(0, k - 4); j <= Mathf.Min(n - 1, k + 4); j++) { if (rawMax[j] > mx) mx = rawMax[j]; if (rawMin[j] < mn) mn = rawMin[j]; }
                maxA[k] = mx; minA[k] = mn;
            }

            var grid = BwlTrackGrid();
            var xings = BushCrossings(); var stacks = BushStacks();
            var placed = new List<Vector4>();
            var rng = new RandomNumberGenerator { Seed = 5169 };
            lmkBatches.Clear();
            Mesh wallMesh = TsbArt.Compound(), neem = TsbArt.Neem(), coconut = TsbArt.Coconut();
            int landmarks = 0, blocks = 0; string lmText = "";

            // ---- 1. the three landmarks, nearest to the tunnel last (so the factory is met first, then the memorial hall, then the party office)
            for (int li = 0; li < 3; li++)
            {
                string name = li == 0 ? "factory" : (li == 1 ? "memorial hall" : "party office");
                try
                {
                    float hw, hd, target; int pref;
                    if (li == 0) { hw = 28.5f; hd = 26f; target = tunS - 390f; pref = 0; }
                    else if (li == 1) { hw = 22.5f; hd = 20.5f; target = tunS - 255f; pref = 1; }
                    else { hw = 20.5f; hd = 17.5f; target = tunS - 135f; pref = 0; }
                    Vector3 c, aw, al; float gy;
                    if (!LmkFind(path, sK, maxA, minA, target, pref, hw, hd, grid, xings, stacks, placed, tp, td, out c, out aw, out al, out gy)) { GD.Print("Landmarks: no free spot for the " + name); lmText += name + " NO SPOT, "; continue; }
                    ArrayMesh am = li == 0 ? LmkFactory() : (li == 1 ? LmkMemorial() : LmkParty());
                    Vector3 zv = -aw, xv = Vector3.Up.Cross(zv).Normalized();
                    var root = new Node3D(); AddChild(root); lmkNodes.Add(root);
                    root.Transform = new Transform3D(new Basis(xv, Vector3.Up, zv), new Vector3(c.X, gy, c.Z));
                    var mi = new MeshInstance3D { Mesh = am, VisibilityRangeEnd = 1300f };
                    root.AddChild(mi);
                    if (li == 0) LmkLabel(root, "DECCAN INDUSTRIES", new Vector3(13f, 11.7f, 21.95f), 48, .026f, new Color(1f, 1f, 1f));
                    else if (li == 1) LmkLabel(root, "SHAHEED SMARAK", new Vector3(0f, 3.65f, 19.7f), 40, .02f, new Color(.15f, .12f, .08f));
                    else LmkLabel(root, "JANA SEVA PARTY", new Vector3(0f, 13.2f, 2.85f), 56, .035f, new Color(1f, .95f, .8f));
                    c.Y = gy;
                    placed.Add(new Vector4(c.X, c.Z, Mathf.Max(hw, hd), 0f));
                    hrdZones.Add(new HrdZone { C = c, Along = al, Away = aw, HA = hw + 1f, A0 = -hd - 1f, A1 = hd + 1f });
                    // trees inside the plot: back corners and the two front corners
                    float[] tx = { -hw + 3f, hw - 3f, -hw + 3f, hw - 3f }, tz = { -hd + 4f, -hd + 4f, hd - 3f, hd - 3f };
                    for (int t = 0; t < 4; t++)
                    {
                        if (li == 0 && t < 2) continue;              // the tanks and the chimney stand at the back of the factory
                        Vector3 q = c + xv * tx[t] + zv * tz[t]; q.Y = 0f;
                        if (!TsbSpot(grid, q, 19f, 4f) || PfFobZone(q) || BushNear(xings, q, 14f)) continue;
                        float ts = rng.RandfRange(.95f, 1.25f); q.Y = gy;
                        LmkPut(rng.Randf() < .5f ? coconut : neem, 600f, new Transform3D(new Basis(Vector3.Up, rng.Randf() * Mathf.Tau).Scaled(Vector3.One * ts), q));
                    }
                    landmarks++; lmText += name + " ok at " + (int)(tunS - (c - tp).Dot(td) * 0f) + ", ";
                    GD.Print("Landmarks: " + name + " placed");
                }
                catch (System.Exception ex) { GD.PrintErr("Landmark " + li + ": " + ex.Message); lmText += name + " ERROR " + ex.Message + ", "; }
            }

            // ---- 2. four and five storey blocks on both sides
            try
            {
                if (lmkBlocks == null)
                {
                    var list = new List<TsbModel>();
                    int[][] spec = { new[] { 0, 4 }, new[] { 2, 4 }, new[] { 1, 4 }, new[] { 0, 5 }, new[] { 2, 5 }, new[] { 1, 5 }, new[] { 2, 5 } };
                    float[] ws = { 12f, 11f, 12f, 12f, 13f, 12f, 14f }, ds = { 8f, 8f, 8f, 8f, 8.5f, 8f, 9f };
                    for (int i = 0; i < spec.Length; i++)
                    {
                        var am = TsbArt.Block(spec[i][0], spec[i][1], ws[i], ds[i]);
                        if (am.GetSurfaceCount() == 0) continue;
                        var bb = am.GetAabb();
                        list.Add(new TsbModel { Mesh = am, Shop = spec[i][0] == 1, HalfW = Mathf.Max(-bb.Position.X, bb.End.X), HalfD = Mathf.Max(-bb.Position.Z, bb.End.Z) });
                    }
                    lmkBlocks = list.ToArray();
                }
                if (lmkBlocks.Length > 0)
                {
                    for (int side = 0; side < 2 && blocks < 64; side++)
                    {
                        float nextS = sK[0] + 140f + (side == 1 ? 35f : 0f);
                        for (int k = 0; k < n && blocks < 64; k++)
                        {
                            if (sK[k] < nextS || sK[k] > endS - 10f) continue;
                            Vector3 d = path[k].D; Vector3 aw = side == 0 ? Right(d) : -Right(d);
                            var m = lmkBlocks[rng.RandiRange(0, lmkBlocks.Length - 1)];
                            float scale = rng.RandfRange(1.0f, 1.1f), hw = m.HalfW * scale, hd = m.HalfD * scale;
                            float ext = side == 0 ? maxA[k] : -minA[k];
                            float extra = rng.RandfRange(0f, 8f); bool done = false;
                            for (float lat = ext + 23f + hd + extra; lat <= ext + 23f + hd + extra + 30f && !done; lat += 6f)
                            {
                                Vector3 c = path[k].P + aw * lat; c.Y = 0f;
                                float gy;
                                if (!LmkFootOk(grid, c, d, aw, hw, hd, xings, stacks, placed, tp, td, out gy)) continue;
                                c.Y = gy;
                                Vector3 z = -aw, x = Vector3.Up.Cross(z).Normalized();
                                Color paint = TsbPaint[rng.RandiRange(0, TsbPaint.Length - 1)].SrgbToLinear(); paint.A = 1f;
                                LmkPut(m.Mesh, 600f, new Transform3D(new Basis(x * scale, Vector3.Up * scale, z * scale), c), paint);
                                placed.Add(new Vector4(c.X, c.Z, Mathf.Max(hw, hd), 0f));
                                hrdZones.Add(new HrdZone { C = c, Along = d, Away = aw, HA = hw + 1f, A0 = -hd - 1f, A1 = hd + 1f });
                                blocks++; done = true;
                                if (!m.Shop && rng.Randf() < .8f)       // compound wall and gate in front
                                {
                                    Vector3 q = c - aw * (hd + 1f); float half = hw + .4f;
                                    Vector3 q0 = new Vector3(q.X, 0f, q.Z);
                                    if (TsbSpot(grid, q0, 19f, 4f) && TsbSpot(grid, q0 + d * half, 19f, 4f) && TsbSpot(grid, q0 - d * half, 19f, 4f))
                                        LmkPut(wallMesh, 350f, new Transform3D(new Basis(x * (half / 5f), Vector3.Up, z), q));
                                }
                                for (int t = 0; t < 2; t++)
                                {
                                    if (rng.Randf() > .65f) continue;
                                    Vector3 q = c + aw * (hd + rng.RandfRange(2.5f, 8f)) + d * rng.RandfRange(-hw - 2f, hw + 2f);
                                    Vector3 q0 = new Vector3(q.X, 0f, q.Z);
                                    if (!TsbSpot(grid, q0, 19f, 4f) || !TsbOpen(placed, q0, 1.5f) || PfFobZone(q0) || BushNear(xings, q0, 14f)) continue;
                                    float ts = rng.RandfRange(.85f, 1.2f); q.Y = -EmbDepthAt(q0);
                                    LmkPut(rng.Randf() < .45f ? coconut : neem, 600f, new Transform3D(new Basis(Vector3.Up, rng.Randf() * Mathf.Tau).Scaled(Vector3.One * ts), q));
                                    placed.Add(new Vector4(q.X, q.Z, .5f, 0f));
                                }
                                nextS = sK[k] + hw * 2f + rng.RandfRange(8f, 36f);
                            }
                            if (!done) nextS = sK[k] + 12f;
                        }
                    }
                }
            }
            catch (System.Exception ex) { GD.PrintErr("Tall blocks: " + ex.Message); lmText += "blocks ERROR " + ex.Message + ", "; }

            LmkFlushBatches();
            hrdSeen.Clear();                    // trees and bushes are checked again against the new buildings
            try { RefreshVisibilityAnchors(); } catch (System.Exception ex) { GD.PrintErr("Landmark anchors: " + ex.Message); }
            string why = "";
            for (int i = 0; i < lmkWhy.Length; i++) if (lmkWhy[i] > 0) why += (why.Length > 0 ? ", " : "") + lmkWhyNames[i] + " " + lmkWhy[i];
            lmkNote = lmText + "blocks " + blocks + ", path " + n + " pts" + (why.Length > 0 ? " (refused: " + why + ")" : "");
            GD.Print("Landmarks: " + landmarks + " of 3 landmarks and " + blocks + " blocks of 4 and 5 floors placed. " + lmkNote);
        }

        // ------------------------------------------------------------------ the meshes (local: x along the line, y up, +z = front, facing the line)
        static ArrayMesh LmkFactory()
        {
            var k = new LmkKit();
            Material wall = TsbArt.Mat("dirtywhite"), cream = TsbArt.Mat("cream"), brick = TsbArt.Mat("red"), conc = TsbArt.Mat("concrete"), trim = TsbArt.Mat("sun faded trim"),
                dark = TsbArt.Mat("deep window recess"), glass = TsbArt.Mat("smoky window glass"), steel = TsbArt.Mat("rusted steel"), roof = TsbArt.Mat("aged concrete roof"),
                earth = TsbArt.Mat("earth"), wood = TsbArt.Mat("aged painted wood"),
                sheet = LmkFlat(new Color(.40f, .44f, .47f)), silver = LmkFlat(new Color(.72f, .73f, .70f), .5f), band = LmkFlat(new Color(.82f, .80f, .74f)),
                blue = LmkFlat(new Color(.10f, .27f, .55f)), redP = LmkFlat(new Color(.72f, .14f, .10f)), asph = LmkFlat(new Color(.15f, .15f, .16f), .95f);
            const float W = 46f, Z0 = -12f, Z1 = 6f; float zc = (Z0 + Z1) * .5f;
            k.Box(earth, 0f, 0f, 1.5f, 56f, .05f, 51f);
            k.Box(asph, 0f, .05f, 18f, 7f, .04f, 17f);
            k.Box(asph, -12f, .05f, 14f, 28f, .04f, 6f);
            // the shed
            k.Box(conc, 0f, 0f, zc, W + .3f, .8f, 18.3f);
            k.Box(wall, 0f, .8f, zc, W, 6.7f, 18f);
            for (int i = 0; i <= 8; i++) { float x = -W * .5f + i * (W / 8f); k.Box(trim, x, .8f, Z1 + .05f, .5f, 6.7f, .15f); k.Box(trim, x, .8f, Z0 - .05f, .5f, 6.7f, .15f); }
            k.Box(dark, 0f, 5.2f, Z1 + .04f, W - 2f, 1.4f, .08f);
            k.Box(glass, 0f, 5.25f, Z1 + .07f, W - 2.2f, 1.25f, .04f);
            // loading dock, shutters and canopy
            k.Box(conc, -12f, 0f, 8.6f, 24f, 1.1f, 5.2f);
            for (int i = 0; i < 4; i++)
            {
                float x = -20f + i * 5.6f; k.Box(dark, x, 1.1f, Z1 + .06f, 4.2f, 4.0f, .1f);
                for (int s = 0; s < 6; s++) k.Box(steel, x, 1.25f + s * .62f, Z1 + .12f, 4.0f, .07f, .05f);
            }
            k.Box(sheet, -12f, 5.4f, 9.6f, 25f, .14f, 7.6f);
            for (int i = 0; i < 3; i++) k.Pipe(steel, -22f + i * 10f, 1.1f, 12.9f, .14f, .14f, 4.3f, 6);
            // sawtooth roof
            k.Box(roof, 0f, 7.5f, zc, W, .15f, 18.2f);
            const int T = 6; float tw = W / T, rise = 2.3f, ang = Mathf.Atan2(rise, tw), len = Mathf.Sqrt(tw * tw + rise * rise);
            for (int i = 0; i < T; i++)
            {
                float x0 = -W * .5f + i * tw;
                k.BoxR(sheet, new Vector3(x0 + tw * .5f, 7.65f + rise * .5f + .06f, zc), new Basis(Vector3.Back, ang), len, .12f, 18.4f);
                k.Box(glass, x0 + tw - .05f, 7.65f, zc, .1f, rise, 18f);
                for (int j = 1; j <= 4; j++)
                {
                    float hj = rise * j / 5f, xj = x0 + (j + .5f) * tw / 5f;
                    k.Box(wall, xj, 7.65f, Z1 - .1f, tw / 5f, hj, .3f); k.Box(wall, xj, 7.65f, Z0 + .1f, tw / 5f, hj, .3f);
                }
            }
            // chimney with white bands
            k.Box(brick, -19f, 0f, -18f, 4.4f, 3f, 4.4f);
            k.Pipe(brick, -19f, 3f, -18f, 1.7f, .95f, 34f, 14);
            k.Pipe(band, -19f, 30.5f, -18f, 1.12f, 1.07f, 1.6f, 14);
            k.Pipe(band, -19f, 27.2f, -18f, 1.21f, 1.15f, 1.5f, 14);
            k.Pipe(dark, -19f, 36.7f, -18f, .98f, .98f, .35f, 14);
            // storage tanks and pipe
            for (int i = 0; i < 3; i++)
            {
                float x = 6f + i * 7f;
                k.Pipe(silver, x, 0f, -19f, 3f, 3f, 8.5f, 18); k.Pipe(steel, x, 8.5f, -19f, 3.1f, 2.2f, .5f, 18);
                k.Pipe(band, x, 3f, -19f, 3.05f, 3.05f, .25f, 18); k.Pipe(band, x, 6f, -19f, 3.05f, 3.05f, .25f, 18);
            }
            k.Box(steel, 13f, 7.5f, -15.5f, 16f, .3f, .3f);
            // water tower
            for (int sx = -1; sx <= 1; sx += 2)
                for (int sz = -1; sz <= 1; sz += 2) k.Pipe(steel, -9f + sx * 1.6f, 0f, -19f + sz * 1.6f, .12f, .12f, 11f, 6);
            k.Box(steel, -9f, 5f, -19f, 3.4f, .1f, 3.4f);
            k.Pipe(silver, -9f, 11f, -19f, 3.3f, 3.3f, 4.2f, 16); k.Pipe(steel, -9f, 15.2f, -19f, 3.3f, .3f, 1.6f, 16);
            // office block, three floors
            const float OX = 13f, OZ = 17.5f, OW = 16f, OD = 9f, FH = 3.3f; float fz = OZ + OD * .5f;
            k.Box(conc, OX, 0f, OZ, OW + .3f, .7f, OD + .3f);
            k.Box(cream, OX, .7f, OZ, OW, 3 * FH - .7f, OD);
            for (int nn = 1; nn <= 3; nn++) k.Box(trim, OX, nn * FH - .1f, OZ, OW + .3f, .2f, OD + .3f);
            for (int nn = 0; nn < 3; nn++)
                for (int i = 0; i < 5; i++)
                {
                    float x = OX - OW * .5f + OW / 5f * (i + .5f);
                    if (nn == 0 && i == 2) { k.Box(trim, x, .7f, fz, 1.9f, 2.5f, .1f); k.Box(wood, x, .7f, fz + .05f, 1.6f, 2.3f, .08f); continue; }
                    k.Box(trim, x, nn * FH + 1.0f, fz, 1.9f, 1.6f, .1f); k.Box(glass, x, nn * FH + 1.05f, fz + .05f, 1.65f, 1.4f, .08f);
                }
            k.Box(conc, OX, 0f, fz + .9f, 3.4f, .3f, 1.8f);
            k.Box(roof, OX, 3 * FH, OZ, OW, .12f, OD);
            k.Box(cream, OX, 3 * FH, fz - .1f, OW, .8f, .2f);
            k.Box(blue, OX, 3 * FH + .8f, fz - .3f, 14f, 2f, .3f);
            // drums by the dock
            for (int i = 0; i < 6; i++) k.Pipe(i % 2 == 0 ? blue : redP, -26f + i * .9f, 0f, 15f, .3f, .3f, .9f, 8);
            // compound wall with a gate
            k.Box(wall, -15.6f, 0f, 26.5f, 24.8f, 2.4f, .3f); k.Box(conc, -15.6f, 2.4f, 26.5f, 25f, .1f, .45f);
            k.Box(wall, 15.6f, 0f, 26.5f, 24.8f, 2.4f, .3f); k.Box(conc, 15.6f, 2.4f, 26.5f, 25f, .1f, .45f);
            for (int s = -1; s <= 1; s += 2)
            {
                k.Box(wall, s * 3.2f, 0f, 26.5f, .8f, 3.2f, .8f); k.Box(conc, s * 3.2f, 3.2f, 26.5f, 1.1f, .15f, 1.1f);
                k.Box(wall, s * 28f, 0f, 1.25f, .3f, 2.4f, 51.5f);
            }
            for (int b = 0; b <= 12; b++) k.Box(steel, -2.8f + b * .467f, .2f, 26.5f, .05f, 2.4f, .05f);
            k.Box(steel, 0f, .5f, 26.5f, 5.6f, .08f, .08f); k.Box(steel, 0f, 2.4f, 26.5f, 5.6f, .08f, .08f);
            k.Box(wall, 0f, 0f, -24f, 56.3f, 2.4f, .3f);
            return k.Done();
        }

        static ArrayMesh LmkParty()
        {
            var k = new LmkKit();
            Material cream = TsbArt.Mat("cream"), white = TsbArt.Mat("dirtywhite"), trim = TsbArt.Mat("sun faded trim"), dark = TsbArt.Mat("deep window recess"),
                glass = TsbArt.Mat("smoky window glass"), conc = TsbArt.Mat("concrete"), roof = TsbArt.Mat("aged concrete roof"), steel = TsbArt.Mat("rusted steel"),
                earth = TsbArt.Mat("earth"), wood = TsbArt.Mat("aged painted wood"),
                saf = LmkFlat(new Color(.80f, .42f, .10f)), red = LmkFlat(new Color(.68f, .10f, .10f)), blue = LmkFlat(new Color(.10f, .24f, .56f)),
                yel = LmkFlat(new Color(.88f, .72f, .12f)), path = LmkFlat(new Color(.60f, .58f, .52f)), lawn = LmkFlat(new Color(.22f, .38f, .14f), 1f);
            const float FH = 3.6f, BW = 26f, BZ = -4f, BD = 14f;
            k.Box(earth, 0f, 0f, 0f, 40f, .05f, 34f);
            k.Box(lawn, 0f, .05f, 11f, 38f, .04f, 10f);
            k.Box(conc, 0f, 0f, BZ, BW + .4f, .8f, BD + .4f);
            k.Box(cream, 0f, .8f, BZ, BW, 3 * FH - .8f, BD);
            for (int nn = 1; nn <= 3; nn++) k.Box(trim, 0f, nn * FH - .1f, BZ, BW + .3f, .2f, BD + .3f);
            k.Box(saf, 0f, 2 * FH + .3f, BZ + BD * .5f + .03f, BW, .5f, .05f);
            for (int nn = 0; nn < 3; nn++)
                for (int s = -1; s <= 1; s += 2)
                    for (int i = 0; i < 3; i++)
                    {
                        float x = s * (8f + i * 2f), y = nn * FH + 1.0f;
                        k.Box(trim, x, y, 3f, 1.3f, 1.7f, .1f); k.Box(glass, x, y + .05f, 3.05f, 1.1f, 1.5f, .08f);
                    }
            // steps, columns and the pediment
            k.Box(conc, 0f, 0f, 6.2f, 14f, .3f, 4f); k.Box(conc, 0f, .3f, 5.6f, 13f, .3f, 3.2f); k.Box(conc, 0f, .6f, 5f, 12.4f, .3f, 2.4f);
            for (int i = 0; i < 4; i++) k.Pipe(white, -4.8f + i * 3.2f, .9f, 4.6f, .55f, .48f, 6.6f, 14);
            k.Box(white, 0f, 7.5f, 5f, 13.2f, .5f, 4.8f);
            k.Box(white, 0f, 8.0f, 5f, 12.6f, .5f, 4.6f); k.Box(white, 0f, 8.5f, 5f, 9f, .5f, 4.4f); k.Box(white, 0f, 9.0f, 5f, 5f, .5f, 4.2f);
            k.Box(dark, 0f, .8f, 3.05f, 3f, 3.8f, .1f); k.Box(wood, 0f, .8f, 3.08f, 2.6f, 3.5f, .08f);
            // roof, parapet and the banner board
            k.Box(roof, 0f, 3 * FH, BZ, BW - .4f, .1f, BD - .4f);
            k.Box(cream, 0f, 3 * FH, 2.9f, BW, .9f, .2f);
            k.Box(cream, -(BW * .5f - .1f), 3 * FH, BZ, .2f, .9f, BD - .4f); k.Box(cream, BW * .5f - .1f, 3 * FH, BZ, .2f, .9f, BD - .4f);
            k.Box(red, 0f, 3 * FH + .9f, 2.6f, 22f, 3f, .3f);
            k.Box(yel, 0f, 3 * FH + 3.9f, 2.6f, 22.4f, .25f, .4f); k.Box(yel, 0f, 3 * FH + .8f, 2.6f, 22.4f, .12f, .4f);
            // flag poles on the lawn
            Material[] fl = { red, blue, yel, saf };
            for (int i = 0; i < 4; i++)
            {
                float x = i < 2 ? -13f + i * 7f : 6f + (i - 2) * 7f;
                k.Pipe(steel, x, 0f, 11f, .13f, .07f, 12f, 8);
                k.Box(fl[i], x + 1.15f, 9.7f, 11f, 2.2f, 1.4f, .05f);
                k.Ball(yel, x, 12f, 11f, .2f);
            }
            // path, gate pillars, walls and railing
            k.Box(path, 0f, .05f, 12.3f, 4f, .1f, 8.5f);
            for (int s = -1; s <= 1; s += 2)
            {
                k.Box(white, s * 3.6f, 0f, 16.5f, 1f, 3f, 1f); k.Box(conc, s * 3.6f, 3f, 16.5f, 1.3f, .2f, 1.3f);
                k.Box(white, s * 11.8f, 0f, 16.5f, 16.4f, 1.6f, .3f);
                k.Box(steel, s * 11.8f, 1.6f, 16.5f, 16.4f, .08f, .08f);
                for (int b = 0; b <= 20; b++) k.Box(steel, s * (4.1f + b * .79f), 1.6f, 16.5f, .05f, .8f, .05f);
                k.Box(white, s * 20f, 0f, 0f, .3f, 1.8f, 34f);
            }
            k.Box(white, 0f, 0f, -17f, 40.3f, 1.8f, .3f);
            return k.Done();
        }

        static ArrayMesh LmkMemorial()
        {
            var k = new LmkKit();
            Material white = TsbArt.Mat("dirtywhite"), dark = TsbArt.Mat("deep window recess"), steel = TsbArt.Mat("rusted steel"), earth = TsbArt.Mat("earth"),
                marble = LmkFlat(new Color(.88f, .87f, .82f), .55f), gold = LmkFlat(new Color(.82f, .64f, .18f), .35f), lawn = LmkFlat(new Color(.20f, .36f, .13f), 1f),
                granite = LmkFlat(new Color(.10f, .10f, .11f), .3f), pathC = LmkFlat(new Color(.62f, .60f, .55f)), flame = LmkFlat(new Color(1f, .55f, .12f), .5f, true),
                hedge = LmkFlat(new Color(.12f, .30f, .10f), 1f);
            k.Box(earth, 0f, 0f, 0f, 44f, .05f, 40f);
            k.Box(lawn, 0f, .05f, 8.5f, 38f, .05f, 19f);
            // platform, steps and the hall
            k.Box(marble, 0f, 0f, -9f, 28f, .5f, 20f); k.Box(marble, 0f, .5f, -9f, 26f, .5f, 18f); k.Box(marble, 0f, 1f, -9f, 24f, .5f, 16f);
            k.Box(marble, 0f, 0f, 3.25f, 16f, .5f, 4.5f); k.Box(marble, 0f, .5f, 2.5f, 16f, .5f, 3f); k.Box(marble, 0f, 1f, 1.95f, 16f, .5f, 1.9f);
            k.Box(marble, 0f, 1.5f, -9f, 14f, 7f, 10f); k.Box(marble, 0f, 8.3f, -9f, 14.6f, .4f, 10.6f);
            for (int i = 0; i < 6; i++) k.Pipe(marble, -6f + i * 2.4f, 1.5f, -3.2f, .42f, .38f, 6.8f, 14);
            k.Box(marble, 0f, 7.9f, -3.2f, 14.2f, .6f, 1.4f);
            k.Box(dark, 0f, 1.5f, -3.95f, 3f, 4.6f, .1f);
            for (int s = -1; s <= 1; s += 2) k.Box(dark, s * 4.5f, 2.5f, -3.97f, 1.6f, 3f, .06f);
            // dome, finial and four small domes
            k.Pipe(marble, 0f, 8.7f, -9f, 5.2f, 5.2f, 1.4f, 20);
            k.Ball(marble, 0f, 10.1f, -9f, 5.2f);
            k.Pipe(gold, 0f, 15.3f, -9f, .22f, .04f, 2f, 8); k.Ball(gold, 0f, 15.4f, -9f, .3f);
            for (int sx = -1; sx <= 1; sx += 2)
                for (int sz = 0; sz < 2; sz++)
                {
                    float x = sx * 6.2f, z = sz == 0 ? -4.6f : -13.4f;
                    k.Pipe(marble, x, 8.7f, z, .22f, .22f, 2.1f, 8); k.Ball(marble, x, 10.8f, z, .85f);
                }
            // obelisk with a flame
            k.Pipe(pathC, 0f, .05f, 9f, 5.5f, 5.5f, .1f, 24);
            k.Box(marble, 0f, .15f, 9f, 4f, .7f, 4f); k.Box(marble, 0f, .85f, 9f, 3f, .7f, 3f);
            k.Pipe(marble, 0f, 1.55f, 9f, 1.0f, .5f, 15f, 4); k.Pipe(marble, 0f, 16.55f, 9f, .5f, .03f, 1.4f, 4);
            k.Ball(flame, 0f, 18.2f, 9f, .3f);
            k.Box(pathC, 0f, .05f, 14.5f, 4f, .1f, 10f);
            for (int s = -1; s <= 1; s += 2) k.Box(hedge, s * 3.2f, .05f, 14.5f, .8f, .7f, 9f);
            // martyrs' walls
            for (int s = -1; s <= 1; s += 2) { k.Box(granite, s * 15f, 0f, 4.5f, .6f, 2.8f, 12f); k.Box(marble, s * 15f, 2.8f, 4.5f, .9f, .2f, 12.4f); }
            // fence, gate and gate board
            for (int s = -1; s <= 1; s += 2)
            {
                for (int b = 0; b <= 10; b++) k.Pipe(steel, s * (4.2f + b * 1.6f), 0f, 19.5f, .05f, .05f, 1.9f, 6);
                k.Box(steel, s * 12.2f, 1.8f, 19.5f, 16.4f, .07f, .07f); k.Box(steel, s * 12.2f, .3f, 19.5f, 16.4f, .07f, .07f);
                k.Box(marble, s * 3.2f, 0f, 19.5f, .8f, 3f, .8f); k.Box(gold, s * 3.2f, 3f, 19.5f, 1f, .15f, 1f);
                k.Box(white, s * 20f, 0f, 0f, .3f, 1.8f, 40f);
            }
            k.Box(marble, 0f, 3f, 19.5f, 6.6f, 1.3f, .3f);
            k.Box(white, 0f, 0f, -20f, 40.3f, 1.8f, .3f);
            return k.Done();
        }
    }

    // a small mesh builder: boxes, pipes and balls joined into one mesh with one surface per material
    sealed class LmkKit
    {
        readonly Dictionary<Material, SurfaceTool> parts = new Dictionary<Material, SurfaceTool>();
        public void Add(Mesh mesh, Transform3D t, Material m)
        {
            SurfaceTool st; if (!parts.TryGetValue(m, out st)) parts[m] = st = new SurfaceTool();
            st.AppendFrom(mesh, 0, t);
        }
        public void Box(Material m, float x, float y, float z, float sx, float sy, float sz)     // y = bottom
        {
            Add(new BoxMesh { Size = new Vector3(sx, sy, sz) }, new Transform3D(Basis.Identity, new Vector3(x, y + sy * .5f, z)), m);
        }
        public void BoxR(Material m, Vector3 centre, Basis b, float sx, float sy, float sz)
        {
            Add(new BoxMesh { Size = new Vector3(sx, sy, sz) }, new Transform3D(b, centre), m);
        }
        public void Pipe(Material m, float x, float y, float z, float r0, float r1, float h, int sides = 12)     // y = bottom
        {
            Add(new CylinderMesh { BottomRadius = r0, TopRadius = r1, Height = h, RadialSegments = sides, Rings = 0 }, new Transform3D(Basis.Identity, new Vector3(x, y + h * .5f, z)), m);
        }
        public void Ball(Material m, float x, float y, float z, float r)     // y = centre
        {
            Add(new SphereMesh { Radius = r, Height = r * 2f, RadialSegments = 16, Rings = 8 }, new Transform3D(Basis.Identity, new Vector3(x, y, z)), m);
        }
        public ArrayMesh Done()
        {
            var am = new ArrayMesh();
            foreach (var kv in parts) { kv.Value.SetMaterial(kv.Key); kv.Value.Commit(am); }
            return am;
        }
    }
}
