using Godot;
using System.Collections.Generic;

namespace TNBCY
{
    // v5.91 performance: station streaming.
    // The platform, shed and station pieces that PfBuildStations makes are sorted by the station they belong to. A station is switched on while the
    // camera is within 2 km of it and off beyond 2.3 km (beyond 2 km the fog hides it anyway). Pieces that were one big MultiMesh for the whole route
    // are split per station first. Nothing here changes how a station looks within 2 km. All code runs inside try/catch.
    // v5.105: the one-time set-up jobs (train LOD, leaf season link) now run in the same 4-times-a-second tick as the streaming check instead of every frame.
    // Route tiles: the same tick also switches far track / scenery pieces off (MainTiles.cs).
    //
    // Hitch read-out: every part of the 4-times-a-second tick (and of the 10-times-a-second tick in SmoothAuto.cs) is timed with HitchTime. Every 4 seconds
    // the longest single frame and the three slowest parts are put on the last line of the "show fps" read-out ("Peak frame 203ms | slowest: Tiles 85 ...").
    // If the peak frame is high but no part is, the freeze is not in these ticks (it is the per-frame code, the GPU or the phone itself).
    // A frame over 120 ms is also written to the log as "HITCH ...". Read only: nothing is changed by it.
    public partial class Main
    {
        class StrmCluster { public List<Vector3> Pts = new List<Vector3>(); public List<GeometryInstance3D> Nodes = new List<GeometryInstance3D>(); public bool On = true; }
        readonly List<StrmCluster> strmClusters = new List<StrmCluster>();
        bool strmArmed; ulong strmLast; float strmT;
        const float StrmJoin = 1800f, StrmOwn = 650f, StrmIn = 2000f, StrmOut = 2300f;

        readonly Dictionary<string, float> hitchMax = new Dictionary<string, float>();
        ulong hitchWinMs; float hitchWorstFrame; string hitchText = "";

        // Runs one part of a tick, inside try/catch, and remembers the longest time it took in the current 4-second window.
        public void HitchTime(string name, System.Action a)
        {
            ulong t0 = Time.GetTicksUsec();
            try { a(); } catch (System.Exception ex) { GD.PrintErr(name + " failed: " + ex.Message); }
            float ms = (Time.GetTicksUsec() - t0) / 1000f;
            float old; if (!hitchMax.TryGetValue(name, out old) || ms > old) hitchMax[name] = ms;
        }

        void HitchSummary()
        {
            var list = new List<KeyValuePair<string, float>>(hitchMax);
            list.Sort((x, y) => y.Value.CompareTo(x.Value));
            var sb = new System.Text.StringBuilder("Peak frame " + (int)hitchWorstFrame + "ms | slowest:");
            for (int i = 0; i < list.Count && i < 3; i++)
            {
                if (list[i].Value < 1f) break;
                sb.Append(" " + list[i].Key + " " + (int)list[i].Value);
            }
            hitchText = sb.ToString();
            if (hitchWorstFrame > 120f) GD.Print("HITCH " + hitchText);
            hitchMax.Clear(); hitchWorstFrame = 0f;
        }

        static float StrmDist(Vector3 a, Vector3 b) { float dx = a.X - b.X, dz = a.Z - b.Z; return Mathf.Sqrt(dx * dx + dz * dz); }

        // Called at the end of PfBuildStations. first = index of the first child that the station build added.
        void StrmScenery(int first)
        {
            int last = GetChildCount(); scLeafDone = false; scLeafReg.Clear();
            try { ScUpgradeScenery(); } catch (System.Exception ex) { GD.PrintErr("Scenery upgrade failed: " + ex.Message); }
            try { StrmBuildClusters(); StrmCollect(first, last); StrmUpdate(); } catch (System.Exception ex) { GD.PrintErr("Station streaming failed: " + ex.Message); }
            try { TlsCollect(); } catch (System.Exception ex) { GD.PrintErr("Tile set-up failed: " + ex.Message); }
            try { StrmArm(); } catch (System.Exception ex) { GD.PrintErr("Stream frame hook failed: " + ex.Message); }
        }

        void StrmArm()
        {
            if (strmArmed) return;
            strmArmed = true; strmLast = Time.GetTicksMsec();
            GetTree().ProcessFrame += StrmOnFrame;
        }

        void StrmOnFrame()
        {
            if (!GodotObject.IsInstanceValid(this) || !IsInsideTree()) return;
            ulong now = Time.GetTicksMsec(); float rawMs = now - strmLast; float dt = Mathf.Min(rawMs / 1000f, .25f); strmLast = now;
            if (sc == null || cam == null || playerVis == null) return;
            if (hitchWinMs == 0UL) hitchWinMs = now;
            if (!paused && rawMs > hitchWorstFrame) hitchWorstFrame = rawMs;
            if (now - hitchWinMs >= 4000UL) { HitchSummary(); hitchWinMs = now; }
            strmT += dt;
            if (strmT >= .25f)
            {
                strmT = 0f;
                HitchTime("LOD", () => LodAll());
                HitchTime("Leaves", () => ScRegisterLeaves());
                HitchTime("Stations", () => StrmUpdate());
                HitchTime("Tiles", () => TlsUpdate());
                HitchTime("SecPerf", () => SecPerfUpdate());
            }
        }

        int StrmNearest(Vector3 p)
        {
            int best = -1; float bd = StrmOwn;
            for (int k = 0; k < strmClusters.Count; k++)
                foreach (var q in strmClusters[k].Pts) { float d = StrmDist(p, q); if (d < bd) { bd = d; best = k; } }
            return best;
        }

        void StrmBuildClusters()
        {
            strmClusters.Clear();
            foreach (var st in sc.Graph.Stations)
            {
                if (st == null || st.Edge == null || st.Edge.Virtual) continue;
                Vector3 p = st.Edge.PosAt(Mathf.Clamp(st.Offset, 0f, st.Edge.Length));
                StrmCluster home = null;
                for (int k = 0; k < strmClusters.Count; k++)
                {
                    var cl = strmClusters[k]; bool near = false;
                    foreach (var q in cl.Pts) if (StrmDist(p, q) < StrmJoin) { near = true; break; }
                    if (!near) continue;
                    if (home == null) home = cl;
                    else { home.Pts.AddRange(cl.Pts); home.Nodes.AddRange(cl.Nodes); strmClusters.RemoveAt(k); k--; }
                }
                if (home == null) { home = new StrmCluster(); strmClusters.Add(home); }
                home.Pts.Add(p);
            }
        }

        void StrmCollect(int first, int last)
        {
            if (strmClusters.Count == 0) return;
            for (int i = first; i < last && i < GetChildCount(); i++)
            {
                try
                {
                    var n = GetChild(i);
                    if (n is MultiMeshInstance3D mmi) StrmMM(mmi);
                    else if (n is GeometryInstance3D g && g.VisibilityRangeEnd <= 0f)
                    {
                        var bb = g.GetAabb();
                        if (bb.Size.X > 900f || bb.Size.Z > 900f || bb.Size.LengthSquared() < 1e-6f) continue;     // big pieces (ground, whole-route meshes) stay as they are
                        int k = StrmNearest(g.ToGlobal(bb.GetCenter()));
                        if (k >= 0) strmClusters[k].Nodes.Add(g);
                    }
                }
                catch (System.Exception ex) { GD.PrintErr("Station streaming piece: " + ex.Message); }
            }
        }

        // A MultiMesh without a distance limit is split by station: one MultiMesh per station, the rest (far from every station) stays always on.
        void StrmMM(MultiMeshInstance3D mmi)
        {
            var mm = mmi.Multimesh;
            if (mm == null || mmi.VisibilityRangeEnd > 0f || mm.InstanceCount < 1 || mm.InstanceCount > 30000) return;
            if (mm.TransformFormat != MultiMesh.TransformFormatEnum.Transform3D) return;
            int n = mm.InstanceCount; var tfs = new Transform3D[n];
            var groups = new Dictionary<int, List<int>>();
            for (int i = 0; i < n; i++)
            {
                tfs[i] = mm.GetInstanceTransform(i);
                int k = StrmNearest(tfs[i].Origin);
                List<int> l; if (!groups.TryGetValue(k, out l)) { l = new List<int>(); groups[k] = l; }
                l.Add(i);
            }
            if (groups.Count == 1)
            {
                foreach (var kv in groups) if (kv.Key >= 0) strmClusters[kv.Key].Nodes.Add(mmi);
                return;
            }
            foreach (var kv in groups)
            {
                var idx = kv.Value; bool col = mm.UseColors;
                var nm = new MultiMesh { TransformFormat = MultiMesh.TransformFormatEnum.Transform3D, UseColors = col, Mesh = mm.Mesh, InstanceCount = idx.Count };
                for (int j = 0; j < idx.Count; j++)
                {
                    nm.SetInstanceTransform(j, tfs[idx[j]]);
                    if (col) nm.SetInstanceColor(j, mm.GetInstanceColor(idx[j]));
                }
                var ni = new MultiMeshInstance3D { Multimesh = nm, MaterialOverride = mmi.MaterialOverride, CastShadow = mmi.CastShadow };
                AddChild(ni);
                if (kv.Key >= 0) strmClusters[kv.Key].Nodes.Add(ni);
            }
            mmi.QueueFree();
        }

        void StrmUpdate()
        {
            if (strmClusters.Count == 0 || cam == null) return;
            Vector3 c = cam.GlobalPosition;
            foreach (var cl in strmClusters)
            {
                float d = 1e9f;
                foreach (var q in cl.Pts) d = Mathf.Min(d, StrmDist(c, q));
                bool want = cl.On ? d < StrmOut : d < StrmIn;
                if (want == cl.On) continue;
                cl.On = want;
                foreach (var nd in cl.Nodes) if (GodotObject.IsInstanceValid(nd)) nd.Visible = want;
            }
        }
    }
}
