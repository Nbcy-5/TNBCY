using Godot;
using System.Collections.Generic;

namespace TNBCY
{
    // Secunderabad Jn lag fix (local to the station, 2.5 km radius).
    // Inside 2.5 km of Secunderabad the station streaming (MainStreaming.cs) keeps every platform, shed, hoarding, clutter and
    // scenery piece of that station switched on, and each one casts a shadow. That is the heaviest spot on the route.
    // While the camera is within SecPerfRadius of Secunderabad, the pieces that belong to the Secunderabad cluster stop casting shadows.
    // Textures, materials and geometry are not touched. Leaving the zone puts every shadow setting back exactly as it was.
    // Other stations and the open line are never affected. All code runs inside try/catch in the caller.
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

        // Called from the 4-times-a-second tick in StrmOnFrame.
        void SecPerfUpdate()
        {
            if (sc == null || cam == null) return;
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
