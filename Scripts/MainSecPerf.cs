using Godot;
using System.Collections.Generic;

namespace TNBCY
{
    // Secunderabad Jn lag fix (local to the station, 2.5 km radius) and a small speed read-out.
    // Inside 2.5 km of Secunderabad the station streaming (MainStreaming.cs) keeps every platform, shed, hoarding, clutter and
    // scenery piece of that station switched on, and each one casts a shadow. That is the heaviest spot on the route.
    // While the camera is within SecPerfRadius of Secunderabad, the pieces that belong to the Secunderabad cluster stop casting shadows.
    // Textures, materials and geometry are not touched. Leaving the zone puts every shadow setting back exactly as it was.
    // Other stations and the open line are never affected. All code runs inside try/catch in the caller.
    //
    // Read-out: when "show fps" is on, a second line under the fps shows what the renderer is doing this frame:
    //   DC = draw calls, Tri = triangles (thousands), Obj = objects drawn, CPU = script time of the frame.
    // It shows where the lag comes from: a high DC / Obj with a low Tri means the CPU is the limit (too many separate objects),
    // a high Tri means the GPU is the limit (too much geometry or MSAA fill).
    // A third line (MainLazyStats.cs) shows what is built: nodes in the scene, lazy track pieces, forest patches and 2 km tiles.
    public partial class Main
    {
        const float SecPerfRadius = 2500f;                 // metres from the Secunderabad station point
        const float SecPerfHyst = 150f;                    // leave the zone only this much beyond the radius (no flicker at the edge)
        readonly List<Vector3> secPerfPts = new List<Vector3>();
        readonly Dictionary<GeometryInstance3D, GeometryInstance3D.ShadowCastingSetting> secPerfSaved = new Dictionary<GeometryInstance3D, GeometryInstance3D.ShadowCastingSetting>();
        bool secPerfReady, secPerfActive;

        void SecPerfFindStations()
        {
            secPerfPts.Clear();
            foreach (var st in sc.Graph.Stations)
            {
                if (st == null || st.Edge == null || st.Edge.Virtual || !RTIsSec(st)) continue;
                secPerfPts.Add(st.Edge.PosAt(Mathf.Clamp(st.Offset, 0f, st.Edge.Length)));
            }
            secPerfReady = true;
        }

        void SecPerfStats()
        {
            if (fpsL == null || !fpsL.Visible) return;
            string t = fpsL.Text; int k = t.IndexOf('\n'); if (k >= 0) t = t.Substring(0, k);
            double dc = Performance.GetMonitor(Performance.Monitor.RenderTotalDrawCallsInFrame);
            double pr = Performance.GetMonitor(Performance.Monitor.RenderTotalPrimitivesInFrame);
            double ob = Performance.GetMonitor(Performance.Monitor.RenderTotalObjectsInFrame);
            double cpu = Performance.GetMonitor(Performance.Monitor.TimeProcess) * 1000.0;
            fpsL.Text = t + "\nDC " + (int)dc + "  Tri " + (int)(pr / 1000.0) + "k  Obj " + (int)ob + "  CPU " + cpu.ToString("0") + "ms" + "\n" + LazyStatsText();
        }

        // Called from the 4-times-a-second tick in StrmOnFrame.
        void SecPerfUpdate()
        {
            if (sc == null || cam == null) return;
            try { SecPerfStats(); } catch (System.Exception ex) { GD.PrintErr("Speed read-out failed: " + ex.Message); }
            if (!secPerfReady) SecPerfFindStations();
            if (secPerfPts.Count == 0) return;

            Vector3 c = cam.GlobalPosition; float d = 1e9f;
            foreach (var q in secPerfPts) d = Mathf.Min(d, StrmDist(c, q));
            bool want = secPerfActive ? d < SecPerfRadius + SecPerfHyst : d < SecPerfRadius;
            if (want == secPerfActive) return;
            secPerfActive = want;

            if (want)
            {
                foreach (var cl in strmClusters)
                {
                    bool isSec = false;
                    foreach (var p in cl.Pts) { foreach (var q in secPerfPts) if (StrmDist(p, q) < 5f) { isSec = true; break; } if (isSec) break; }
                    if (!isSec) continue;
                    foreach (var nd in cl.Nodes)
                    {
                        if (!GodotObject.IsInstanceValid(nd) || secPerfSaved.ContainsKey(nd)) continue;
                        secPerfSaved[nd] = nd.CastShadow;
                        nd.CastShadow = GeometryInstance3D.ShadowCastingSetting.Off;
                    }
                }
            }
            else
            {
                foreach (var kv in secPerfSaved)
                    if (GodotObject.IsInstanceValid(kv.Key)) kv.Key.CastShadow = kv.Value;
                secPerfSaved.Clear();
            }
        }
    }
}
