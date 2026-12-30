using Godot;
using System.Collections.Generic;
using System.Threading.Tasks;

namespace TNBCY
{
    // DRAFT, NOT built or run yet: taller walls and fences beside the Secunderabad tracks, and fences that bend smoothly.
    //  - The cream boundary walls and the old brick walls are stretched upward (the weeds on top move up with them).
    //  - The fences of MainSecFences.cs are placed again: the line beside the outermost track is smoothed, and every piece is turned and stretched
    //    to meet the next one, so there are no steps or gaps where the tracks spread apart. The random open stretches are gone.
    // The work is spread over frames; WbBusy is true meanwhile.
    // Called by BushAuto after SecFenceTick. WbEnabled = false switches it off.
    public partial class Main
    {
        static readonly bool WbEnabled = true;
        const float WbBoundaryUp = 1.3f, WbOldUp = 1.35f, WbFenceUp = 1.4f;
        const ulong WbSliceUs = 6000UL;
        object wbGraph; Node wbFirst; bool wbBusy;
        internal bool WbBusy => wbBusy;

        internal void SecWallBigTick()
        {
            if (!WbEnabled || wbBusy || sc == null || sc.Graph == null || !sfDone || !soDone || !bwlPlanted) return;
            bool raise = !ReferenceEquals(wbGraph, sc.Graph);
            if (raise) { wbGraph = sc.Graph; wbFirst = null; }
            // the fences were (re)built by MainSecFences.cs: replace them once
            else if (!(sfNodes.Count > 0 && sfNodes[0] != wbFirst)) return;
            wbBusy = true;
            WbSteps(sc.Graph, raise);
        }

        async void WbSteps(object graph, bool raise)
        {
            try
            {
                if (raise)
                {
                    try { if (!await WbRaise(graph)) return; }
                    catch (System.Exception ex) { GD.PrintErr("Taller walls: " + ex.Message); }
                }
                if (sfNodes.Count > 0 && sfNodes[0] != wbFirst)
                {
                    wbFirst = sfNodes[0];
                    try { await WbFences(graph); } catch (System.Exception ex) { GD.PrintErr("Smooth fences: " + ex.Message); }
                }
            }
            finally { wbBusy = false; }
        }

        // false = the drive was left
        async Task<bool> WbRaise(object graph)
        {
            var kids = (Godot.Collections.Array)GetChildren();      // taken at once, so a piece detached meanwhile is not missed
            ulong slice = Time.GetTicksUsec();
            for (int k = 0; k < kids.Count; k++)
            {
                if ((k & 31) == 0 && Time.GetTicksUsec() - slice > WbSliceUs)
                {
                    EmbTime("taller walls, raising", slice);
                    if (!await BushFrame(graph)) return false;
                    slice = Time.GetTicksUsec();
                }
                var ch = kids[k].AsGodotObject() as Node;
                if (ch != null && GodotObject.IsInstanceValid(ch)) WbRaiseOne(ch);
            }
            return true;
        }

        void WbRaiseOne(Node ch)
        {
            var mi = ch as MultiMeshInstance3D;
            if (mi != null && mi.Multimesh != null)
            {
                var mm = mi.Multimesh; var mesh = mm.Mesh;
                float up = mesh == bwlWallMesh ? WbBoundaryUp : (mesh == soWallMesh || mesh == soBrokenMesh) ? WbOldUp : 0f;
                bool tuft = mesh == soTuftMesh;
                if (up > 0f || tuft)
                    for (int i = 0; i < mm.InstanceCount; i++)
                    {
                        var t = mm.GetInstanceTransform(i);
                        if (tuft) { if (t.Origin.Y > .3f) t.Origin = new Vector3(t.Origin.X, t.Origin.Y * WbOldUp, t.Origin.Z); }
                        else t.Basis = new Basis(t.Basis.X, t.Basis.Y * up, t.Basis.Z);
                        mm.SetInstanceTransform(i, t);
                    }
            }
            foreach (Node sub in ch.GetChildren()) WbRaiseOne(sub);
        }

        // true when a track point of the grid is closer than minD to p
        static bool WbNearTrack(Dictionary<long, List<Vector3>> grid, Vector3 p, float minD)
        {
            for (int gx = -1; gx <= 1; gx++)
                for (int gz = -1; gz <= 1; gz++)
                {
                    List<Vector3> gl;
                    if (!grid.TryGetValue(ScKey(p.X + gx * 24f, p.Z + gz * 24f, 24f), out gl)) continue;
                    foreach (var t in gl) { float x = t.X - p.X, z = t.Z - p.Z; if (x * x + z * z < minD * minD) return true; }
                }
            return false;
        }

        async Task WbFences(object graph)
        {
            TStation stn = null;
            foreach (var st in sc.Graph.Stations)
                if (st != null && st.Edge != null && !st.Edge.Virtual && RTIsSec(st) && st.Edge.Id == "d0") { stn = st; break; }
            if (stn == null || sfMesh == null) return;
            float lo, b0, b1; SbmPlan(stn, out lo, out b0, out b1);
            TEdge e = stn.Edge; float sm0 = stn.Side == "L" ? -1f : 1f;
            var rc = new RouteCentre(sc.Graph);
            float sB1 = SfRouteS(rc, e.PosAt(Mathf.Min(b1, e.Length)));
            float tunS = SfTunnelS(rc);
            float len = (tunS > 0f ? tunS - 24f : EmbDatum + 3000f) - sB1 - 20f;
            if (len < 100f) return;
            var path = BwlWalk(e, Mathf.Min(b1 + 20f, e.Length), len, true);
            int n = path.Count; if (n < 2) return;
            if (!await BushFrame(graph)) return;

            ulong slice = Time.GetTicksUsec();
            var grid = new Dictionary<long, List<Vector3>>();
            foreach (var ed in sc.Graph.Edges.Values)
            {
                if (ed == null || ed.Virtual || ed.Pts == null || ed.Pts.Count < 2) continue;
                for (float t = 0f; t <= ed.Length; t += 2f)
                {
                    Vector3 q = ed.PosAt(t); q.Y = 0f;
                    long ck = ScKey(q.X, q.Z, 24f);
                    List<Vector3> gl; if (!grid.TryGetValue(ck, out gl)) { gl = new List<Vector3>(); grid[ck] = gl; }
                    gl.Add(q);
                }
                if (Time.GetTicksUsec() - slice > WbSliceUs)
                {
                    EmbTime("taller walls, track points", slice);
                    if (!await BushFrame(graph)) return;
                    slice = Time.GetTicksUsec();
                }
            }

            // 1. how far out the outermost track is, on each side, at every point of the walk
            var raw = new float[2][] { new float[n], new float[n] };
            for (int k = 0; k < n; k++)
            {
                if (Time.GetTicksUsec() - slice > WbSliceUs)
                {
                    EmbTime("taller walls, track width", slice);
                    if (!await BushFrame(graph)) return;
                    slice = Time.GetTicksUsec();
                }
                var q = path[k]; Vector3 d = q.D, r0 = Right(d);
                for (int gx = -2; gx <= 2; gx++)
                    for (int gz = -2; gz <= 2; gz++)
                    {
                        List<Vector3> gl;
                        if (!grid.TryGetValue(ScKey(q.P.X + gx * 24f, q.P.Z + gz * 24f, 24f), out gl)) continue;
                        foreach (var t in gl)
                        {
                            float vx = t.X - q.P.X, vz = t.Z - q.P.Z;
                            float al = vx * d.X + vz * d.Z; if (al < -7f || al > 7f) continue;
                            float lat = vx * r0.X + vz * r0.Z; if (lat < -40f || lat > 40f) continue;
                            raw[0][k] = Mathf.Max(raw[0][k], lat);
                            raw[1][k] = Mathf.Max(raw[1][k], -lat);
                        }
                    }
            }

            // 2. smooth it: first the widest value nearby, then the average of those (never closer to the track than the raw value)
            const int W = 4;
            var pts = new Vector3[2][] { new Vector3[n], new Vector3[n] };
            for (int side = 0; side < 2; side++)
            {
                var wide = new float[n];
                for (int k = 0; k < n; k++)
                    for (int j = k - W; j <= k + W; j++) wide[k] = Mathf.Max(wide[k], raw[side][Mathf.Clamp(j, 0, n - 1)]);
                for (int k = 0; k < n; k++)
                {
                    float sum = 0f;
                    for (int j = k - W; j <= k + W; j++) sum += wide[Mathf.Clamp(j, 0, n - 1)];
                    float lat = sum / (2 * W + 1) + 4.6f;
                    pts[side][k] = path[k].P + Right(path[k].D) * (side == 0 ? lat : -lat);
                    pts[side][k].Y = 0f;
                }
            }
            if (!await BushFrame(graph)) return;
            slice = Time.GetTicksUsec();

            // 3. one piece from each point to the next
            var rng = new RandomNumberGenerator { Seed = 6149 };
            var xings = BushCrossings();
            var cells = new Dictionary<long, List<Transform3D>[]>();
            int[] cur = { 0, 0 }, left = { 0, 0 };
            int placed = 0;
            for (int k = 0; k + 1 < n; k++)
            {
                if (Time.GetTicksUsec() - slice > WbSliceUs)
                {
                    EmbTime("taller walls, fence pieces", slice);
                    if (!await BushFrame(graph)) return;
                    slice = Time.GetTicksUsec();
                }
                for (int side = 0; side < 2; side++)
                {
                    if (left[side] <= 0) { cur[side] = (cur[side] + rng.RandiRange(1, SfStyles - 1)) % SfStyles; left[side] = rng.RandiRange(6, 14); }
                    left[side]--;
                    if (k < 30) continue;
                    bool plat = side == 0 ? sm0 > 0f : sm0 < 0f;
                    if (plat && k < 82) continue;                      // the cream and brick walls are there
                    Vector3 a = pts[side][k], b = pts[side][k + 1], along = b - a;
                    float chord = along.Length(); if (chord < .5f || chord > 30f) continue;
                    Vector3 mid = (a + b) * .5f;
                    if (!SfFree(mid, xings)) continue;
                    if (WbNearTrack(grid, a.Lerp(b, .25f), 3f) || WbNearTrack(grid, mid, 3f) || WbNearTrack(grid, a.Lerp(b, .75f), 3f)) continue;
                    along /= chord;
                    Vector3 r0 = Right(path[k].D), outward = side == 0 ? r0 : -r0;
                    Vector3 ax = Vector3.Up.Cross(along).Normalized(); if (ax.Dot(outward) < 0f) ax = -ax;
                    Vector3 az = ax.Cross(Vector3.Up).Normalized();
                    var bs = new Basis(ax, Vector3.Up * WbFenceUp, az * (chord / 10f * 1.01f));
                    long key = ScKey(mid.X, mid.Z, 450f);
                    List<Transform3D>[] arr;
                    if (!cells.TryGetValue(key, out arr)) { arr = new List<Transform3D>[SfStyles]; for (int i = 0; i < SfStyles; i++) arr[i] = new List<Transform3D>(); cells[key] = arr; }
                    arr[cur[side]].Add(new Transform3D(bs, mid)); placed++;
                }
            }
            if (!await BushFrame(graph)) return;

            // the old pieces go only now, when the new ones are ready
            SfClear();
            int before = GetChildCount();
            foreach (var kv in cells)
                for (int s = 0; s < SfStyles; s++)
                {
                    var l = kv.Value[s]; if (l.Count == 0) continue;
                    var mm = MM(sfMesh[s], sfMat, l.Count, 600f);
                    for (int i = 0; i < l.Count; i++) mm.SetInstanceTransform(i, l[i]);
                }
            for (int i = before; i < GetChildCount(); i++) sfNodes.Add(GetChild(i));
            wbFirst = sfNodes.Count > 0 ? sfNodes[0] : null;
            try { RefreshVisibilityAnchors(); } catch (System.Exception ex) { GD.PrintErr("Fence anchors: " + ex.Message); }
            GD.Print("Smooth fences: " + placed + " taller pieces");
        }
    }
}
