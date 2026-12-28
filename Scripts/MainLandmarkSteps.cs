using Godot;
using System.Collections.Generic;
using System.Threading.Tasks;

namespace TNBCY
{
    // The landmark build of MainSecLandmarks.cs, spread over many frames: after about 6 ms of work it waits for the next frame.
    // Same meshes, same random numbers, same placing rules. BushAuto calls LmkTickSliced (LmkTick / LmkBuild in MainSecLandmarks.cs
    // are no longer called; change the landmark build here).
    public partial class Main
    {
        bool lmkBuilding;

        internal void LmkTickSliced()
        {
            if (sc == null || sc.Graph == null || lmkBuilding) return;
            if (lmkDone && !ReferenceEquals(lmkGraph, sc.Graph)) { LmkClear(); lmkDone = false; lmkWait = 0; lmkIdle = 0; }
            if (lmkDone) return;
            if (!(embReady || embGiveUp)) return;
            if (!(tsbOff || ReferenceEquals(tsbGraph, sc.Graph))) return;
            if (!corDone || !ReferenceEquals(corGraph, sc.Graph)) { if (++lmkIdle < 240) { lmkWait = 0; return; } }    // wait for the corridor road, but never for ever (2 minutes)
            if (++lmkWait < 6) return;
            LmkRun();
        }

        // lmkDone is set only when the build has ended, so the status line says "waiting" until then
        async void LmkRun()
        {
            lmkBuilding = true; lmkGraph = sc.Graph;
            var graph = sc.Graph;
            try { await LmkBuildSteps(); } catch (System.Exception ex) { GD.PrintErr("Landmarks: " + ex.Message); lmkNote = "ERROR " + ex.Message; }
            if (!GodotObject.IsInstanceValid(this)) return;
            lmkBuilding = false;
            if (sc != null && ReferenceEquals(graph, sc.Graph)) lmkDone = true;
            else { LmkClear(); lmkWait = 0; lmkIdle = 0; }
        }

        async Task LmkBuildSteps()
        {
            var graph = sc.Graph;
            ulong tick = Time.GetTicksUsec();
            // waits for the next frame when this one has had enough work; false = the drive was left, so stop
            async Task<bool> Pause()
            {
                if (Time.GetTicksUsec() - tick < 6000) return true;
                await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
                if (!GodotObject.IsInstanceValid(this) || !IsInsideTree() || sc == null || !ReferenceEquals(graph, sc.Graph)) return false;
                tick = Time.GetTicksUsec();
                return true;
            }

            for (int i = 0; i < lmkWhy.Length; i++) lmkWhy[i] = 0;
            TStation stn = null;
            foreach (var st in graph.Stations)
                if (st != null && st.Edge != null && !st.Edge.Virtual && RTIsSec(st) && st.Edge.Id == "d0") { stn = st; break; }
            if (stn == null) { lmkNote = "no Secunderabad station found"; return; }
            float lo, b0, b1; SbmPlan(stn, out lo, out b0, out b1);
            TEdge e = stn.Edge;
            var rc = new RouteCentre(graph);
            if (!await Pause()) return;
            float tunS = SfTunnelS(rc); if (tunS <= 0f) { lmkNote = "no road tunnel found, nothing added"; return; }                   // without the road tunnel nothing is added
            float sB1 = SfRouteS(rc, e.PosAt(Mathf.Min(b1, e.Length)));
            float endS = tunS - 45f;
            float walk = endS - sB1 - 20f; if (walk < 200f) { lmkNote = "line to the tunnel too short " + (int)walk + " m"; return; }
            rc.At(tunS, out Vector3 tp, out Vector3 td); tp.Y = 0f; td.Y = 0f;
            if (td.LengthSquared() < 1e-6f) { lmkNote = "tunnel direction not found"; return; }
            td = td.Normalized();
            if (!await Pause()) return;
            var path = BwlWalk(e, Mathf.Min(b1 + 20f, e.Length), walk, true);
            int n = path.Count; if (n < 8) { lmkNote = "line path too short"; return; }
            var sK = new float[n]; sK[0] = sB1 + 20f;
            for (int k = 1; k < n; k++) sK[k] = sK[k - 1] + (path[k].P - path[k - 1].P).Length();

            var rawMax = new float[n]; var rawMin = new float[n]; var maxA = new float[n]; var minA = new float[n];
            for (int k = 0; k < n; k++)
            {
                if (!await Pause()) return;
                Vector3 d = path[k].D; ScnExtent(path[k].P, d, Right(d), out rawMin[k], out rawMax[k]);
            }
            for (int k = 0; k < n; k++)
            {
                float mx = 0f, mn = 0f;
                for (int j = Mathf.Max(0, k - 4); j <= Mathf.Min(n - 1, k + 4); j++) { if (rawMax[j] > mx) mx = rawMax[j]; if (rawMin[j] < mn) mn = rawMin[j]; }
                maxA[k] = mx; minA[k] = mn;
            }

            if (!await Pause()) return;
            var grid = BwlTrackGrid();
            if (!await Pause()) return;
            var xings = BushCrossings(); var stacks = BushStacks();
            var placed = new List<Vector4>();
            var rng = new RandomNumberGenerator { Seed = 5169 };
            lmkBatches.Clear();
            Mesh wallMesh = TsbArt.Compound();
            if (!await Pause()) return;
            Mesh neem = TsbArt.Neem();
            if (!await Pause()) return;
            Mesh coconut = TsbArt.Coconut();
            int landmarks = 0, blocks = 0; string lmText = "";

            // ---- 1. the three landmarks, nearest to the tunnel last (so the factory is met first, then the memorial hall, then the party office)
            for (int li = 0; li < 3; li++)
            {
                if (!await Pause()) return;
                string name = li == 0 ? "factory" : (li == 1 ? "memorial hall" : "party office");
                try
                {
                    float hw, hd, target; int pref;
                    if (li == 0) { hw = 28.5f; hd = 26f; target = tunS - 390f; pref = 0; }
                    else if (li == 1) { hw = 22.5f; hd = 20.5f; target = tunS - 255f; pref = 1; }
                    else { hw = 20.5f; hd = 17.5f; target = tunS - 135f; pref = 0; }
                    Vector3 c, aw, al; float gy;
                    if (!LmkFind(path, sK, maxA, minA, target, pref, hw, hd, grid, xings, stacks, placed, tp, td, out c, out aw, out al, out gy)) { GD.Print("Landmarks: no free spot for the " + name); lmText += name + " NO SPOT, "; continue; }
                    if (!await Pause()) return;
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
                        if (!await Pause()) return;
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
                            if (!await Pause()) return;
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

            if (!await Pause()) return;
            LmkFlushBatches();
            hrdSeen.Clear();                    // trees and bushes are checked again against the new buildings
            if (!await Pause()) return;
            try { RefreshVisibilityAnchors(); } catch (System.Exception ex) { GD.PrintErr("Landmark anchors: " + ex.Message); }
            string why = "";
            for (int i = 0; i < lmkWhy.Length; i++) if (lmkWhy[i] > 0) why += (why.Length > 0 ? ", " : "") + lmkWhyNames[i] + " " + lmkWhy[i];
            lmkNote = lmText + "blocks " + blocks + ", path " + n + " pts" + (why.Length > 0 ? " (refused: " + why + ")" : "");
            GD.Print("Landmarks: " + landmarks + " of 3 landmarks and " + blocks + " blocks of 4 and 5 floors placed. " + lmkNote);
        }
    }
}
