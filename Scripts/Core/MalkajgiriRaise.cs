using System.Collections.Generic;
using Godot;

namespace TNBCY
{
    // v5.192 / APK 236: the Malkajgiri station area stands at flyover height (MalkajgiriLine.DeckY) on a solid earth embankment, and the extension slopes gently
    // from there down to the ground before it joins the Moula Ali mains. Runs after MalkajgiriEast: it only changes heights (the third number of the via points and
    // the height of the mk_ nodes, read by TrackGraph.Build) and the gradient of the two sloping edges. Enabled = false puts everything back on the ground.
    // NOTE: written without a compiler or a test run: look for "Malkajgiri raised" in the Output panel.
    public static class MalkajgiriRaise
    {
        public static bool Enabled = true;
        public static bool Raised;
        static readonly Dictionary<string, float> NodeY = new Dictionary<string, float>();
        static Vector3 solidFrom, solidDir;

        static readonly string[] StationEdges = { "d_mk_p1", "dl_mk_loop_a", "dl_mk_loop", "dl_mk_loop_b", "r~dl_mk_loop", "mk_u_x1", "mk_u_x2", "mk_d_out", "mk_u_in", "u_mk_p2" };
        static readonly string[] StationNodes = { "MK_D_S", "MK_U_S", "MK_D_E", "MK_U_E", "MK_D_X2", "MK_U_X2", "MK_L_W", "MK_L_E", "MK_R_W", "MK_R_E" };

        public static float NodeHeight(string id) { float y; return id != null && NodeY.TryGetValue(id, out y) ? y : 0f; }
        public static bool IsStationEdge(string id) { return Raised && System.Array.IndexOf(StationEdges, id) >= 0; }
        // beyond the flyover, on the station side: solid embankment instead of a bridge deck
        public static bool Solid(Vector3 p) { Vector3 d = p - solidFrom; d.Y = 0f; return Raised && d.Dot(solidDir) > 0f; }

        static float Sm(float t) { t = Mathf.Clamp(t, 0f, 1f); return t * t * (3f - 2f * t); }

        static void SetY(List<float> v, float y) { if (v.Count > 2) v[2] = y; else v.Add(y); }

        public static void Add(NetworkSpec net)
        {
            Raised = false; NodeY.Clear();
            if (!Enabled || !MalkajgiriLine.Ready || net == null || net.edges == null) return;
            float H = MalkajgiriLine.DeckY;
            EdgeSpec dr = net.edges.Find(e => e.id == "mk_d_run"), ur = net.edges.Find(e => e.id == "mk_u_run");
            if (dr == null || ur == null || dr.via == null || ur.via == null) { GD.PrintErr("Malkajgiri not raised: the running lines are missing"); return; }

            // the running lines: keep the climb and the flyover, then stay at flyover height as far as the station
            int top = -1, last = -1;
            for (int i = 0; i < dr.via.Count; i++)
            {
                var v = dr.via[i]; float y = v.Count > 2 ? v[2] : 0f;
                if (top < 0 && y >= H - .05f) top = i;
                if (top >= 0 && MalkajgiriLine.InFlyover(new Vector3(v[0], y, v[1]))) last = i;
            }
            if (top < 0 || last < 0 || last + 1 >= dr.via.Count) { GD.PrintErr("Malkajgiri not raised: the flyover was not found"); return; }
            int utop = -1;
            for (int i = ur.via.Count - 1; i >= 0; i--)
                if (ur.via[i].Count > 2 && ur.via[i][2] >= H - .05f) { utop = i; break; }
            if (utop < 0) { GD.PrintErr("Malkajgiri not raised: the Up flyover was not found"); return; }

            solidFrom = new Vector3(dr.via[last][0], 0f, dr.via[last][1]);
            solidDir = new Vector3(dr.via[last + 1][0], 0f, dr.via[last + 1][1]) - solidFrom; solidDir = solidDir.Normalized();
            for (int i = top; i < dr.via.Count; i++) SetY(dr.via[i], H);
            for (int i = utop; i >= 0; i--) SetY(ur.via[i], H);        // the Up line runs from the station back to the west

            foreach (var e in net.edges)
                if (System.Array.IndexOf(StationEdges, e.id) >= 0 && e.via != null)
                    foreach (var v in e.via) SetY(v, H);
            foreach (var id in StationNodes) NodeY[id] = H;

            Slope(net, "mk_d_ext", H, false);     // from the station (start of the edge) down to the join
            Slope(net, "mk_u_ext", H, true);      // the Up edge runs from the join up to the station
            Raised = true;
            GD.Print("Malkajgiri raised to " + H + " m");
        }

        static void Slope(NetworkSpec net, string id, float H, bool fromJoin)
        {
            EdgeSpec e = net.edges.Find(x => x.id == id);
            if (e == null || e.via == null || e.via.Count < 2) return;
            var at = new float[e.via.Count]; float len = 0f;
            for (int k = 0; k < e.via.Count; k++)
            {
                int i = fromJoin ? e.via.Count - 1 - k : k;       // always measured from the station end
                if (k > 0)
                {
                    int prev = fromJoin ? i + 1 : i - 1;
                    float dx = e.via[i][0] - e.via[prev][0], dz = e.via[i][1] - e.via[prev][1];
                    len += Mathf.Sqrt(dx * dx + dz * dz);
                }
                at[i] = len;
            }
            float down = Mathf.Max(1000f, len - 600f);            // on the ground well before the join
            for (int i = 0; i < e.via.Count; i++) SetY(e.via[i], H * (1f - Sm(at[i] / down)));
            e.gradientPermil = (fromJoin ? 1f : -1f) * H / Mathf.Max(len, down) * 1000f;      // positive = uphill in the direction of travel
        }
    }
}
