using System.Collections.Generic;
using Godot;

namespace TNBCY
{
    // DRAFT (v5.160 / APK 204): a loop line and a dead-end siding beside the UP main, on the right-hand side of the Up trains' direction... that is the EAST side, away from the Down main.
    // Laid out from the owner's request ("from km 1.58 to the 5th km: a loop line for the Up main line, beside it another line that merges into the loop, and the last line ends in a dead end with rail coaches"):
    //
    //   Down main  |  Up main  |  UL3 (loop line)  |  UL4 (siding, dead end at km 5)
    //   lat 0         +4.5        +13.0               +20.0           (metres to the right of the Down main, the same measure as NewTracks.cs)
    //
    //  - UL3 leaves the Up main at node U2500 (km 5.47, 250 m after the Moula Ali loop joins) and runs beside the Up main towards Secunderabad. It joins the Up main again at a NEW node NU_M, which splits edge u16
    //    at one of its own via points (0.45, -2400.25): km 1.63, the nearest such point to the asked km 1.58. u16 keeps its id for the part U1200 -> NU_M (the home signal UA12 stays on it); the 150 m rest is u16b.
    //  - UL4 starts at a buffer stop at km 5.0 (the same chainage as the stabling tracks on the Down side) and runs towards Secunderabad, then joins UL3 at node NU_J4 (the siding "merges into the loop"). The coaches stand at its buffer end
    //    (MainUpTracks.cs). Trains of the timetable never use it: UL4 has no way in from the Up main, only a way out.
    // Every Up switch defaults to MAIN (u12 at U2500), so nothing changes for the timetable trains. The edges are Up edges (dir U) and they flow from the larger chainage to the smaller one, like the Up main.
    // Everything else (embankment width, fences, streets, trackside buildings, the road tunnel at km 3.9, lamps) measures the tracks of the graph, so it follows these tracks without being changed.
    // Called from ExtraSignals.Add right after NewTracks.Add, on the plain route data. If anything does not fit, nothing is changed and a line is printed. Enabled = false switches it off.
    // NOTE: written without a compiler or a test run: build it in Godot and look for "Up tracks added" or "Up tracks not added" in the Output panel.
    public static class UpTracks
    {
        public static bool Enabled = true;
        public const float LatUp = 4.5f, LatL3 = 13f, LatL4 = 20f;          // metres to the right of the Down main (the Up main stands at +4.5)
        public const float L3Out = 220f, MergeLen = 150f, J4Gap = 400f, L4Out = 220f;
        const float MergeX = .45f, MergeZ = -2400.25f;                      // the last via point of edge u16: a point of the Up main at km 1.63

        static float Smooth(float t) { t = Mathf.Clamp(t, 0f, 1f); return t * t * (3f - 2f * t); }

        static NodeSpec Node(RouteCentre rc, string id, float s, float lat, string type)
        {
            Vector3 p = rc.Off(s, lat);
            return new NodeSpec { id = id, x = p.X, z = p.Z, type = type };
        }

        // an Up edge: it runs from distance sFrom DOWN to sTo along the Down main (Up trains go towards Secunderabad), lat(s) = metres to the right of the Down main
        static EdgeSpec Mk(RouteCentre rc, string id, string from, string to, float sFrom, float sTo, System.Func<float, float> lat, float limit, string turnout, float step)
        {
            float mid = (sFrom + sTo) * .5f;
            var es = new EdgeSpec
            {
                id = id, fromNode = from, toNode = to, turnout = turnout, gradientPermil = -rc.GradientAt(mid), curveRadiusM = rc.CurveAt(mid),
                speedLimitKmh = limit, dir = "U", baseId = id, baseStart = 0f
            };
            int n = Mathf.Max(2, Mathf.CeilToInt(Mathf.Abs(sFrom - sTo) / step));
            for (int i = 1; i < n; i++)
            {
                float s = sFrom + (sTo - sFrom) * i / n; Vector3 p = rc.Off(s, lat(s));
                es.via.Add(new List<float> { p.X, p.Z });
            }
            return es;
        }

        public static void Add(NetworkSpec net)
        {
            try
            {
                if (!Enabled || net == null || net.nodes == null || net.edges == null) return;
                if (net.edges.Exists(e => e.id == "ul3_out")) return;
                var u16 = net.edges.Find(e => e.id == "u16");
                if (u16 == null || u16.fromNode != "U1200" || u16.toNode != "U900" || u16.via == null || u16.via.Count != 4
                    || Mathf.Abs(u16.via[3][0] - MergeX) > .2f || Mathf.Abs(u16.via[3][1] - MergeZ) > .5f)
                    throw new System.Exception("edge u16 is not the expected piece of the Up main");
                if (!net.nodes.Exists(x => x.id == "U2500") || !net.edges.Exists(e => e.id == "u12" && e.fromNode == "U2500")) throw new System.Exception("node U2500 / edge u12 not found");

                var rc = new RouteCentre(TrackGraph.Build(net), "D0", 0f);
                float d900 = rc.NodeS("D900"), sU = rc.NodeS("D2500");
                if (d900 < 100f || sU < 0f) throw new System.Exception("main line nodes D900 / D2500 not found");

                // the distance along the Down main of the merge point (where the Down main is abreast of u16's last via point)
                float sM = d900 + 150f, best = 1e9f;
                for (float s = d900 + 50f; s < d900 + 300f; s += .5f)
                {
                    Vector3 q = rc.Off(s, LatUp); float dx = q.X - MergeX, dz = q.Z - MergeZ, d2 = dx * dx + dz * dz;
                    if (d2 < best) { best = d2; sM = s; }
                }
                if (best > 25f) throw new System.Exception("the merge point is not beside the Down main");

                float sMer = sM + MergeLen, sJ4 = sMer + J4Gap, sL4 = sJ4 + L4Out, sEnd = NewTracks.EndS, sA = sU - L3Out;
                if (sL4 + 100f > sEnd || sEnd + 40f > sA)
                    throw new System.Exception("the 5 km point does not fit the route (merge at " + Mathf.RoundToInt(sM) + " m, diverge at " + Mathf.RoundToInt(sU) + " m)");

                var nodes = new List<NodeSpec>
                {
                    new NodeSpec { id = "NU_M", x = u16.via[3][0], z = u16.via[3][1], type = "plain" },
                    Node(rc, "NU_L3_A", sA, LatL3, "plain"), Node(rc, "NU_J4", sJ4, LatL3, "plain"), Node(rc, "NU_L3_M", sMer, LatL3, "plain"),
                    Node(rc, "NU_L4_A", sL4, LatL4, "plain"), Node(rc, "NU_L4_END", sEnd, LatL4, "buffer")
                };
                // The order matters: the first edge out of a node is MAIN. At U2500 that is u12 (it is earlier in the list than these).
                var edges = new List<EdgeSpec>
                {
                    Mk(rc, "ul3_out", "U2500", "NU_L3_A", sU, sA, s => LatUp + (LatL3 - LatUp) * Smooth((sU - s) / L3Out), 40f, "L", 10f),
                    Mk(rc, "ul3_a", "NU_L3_A", "NU_J4", sA, sJ4, s => LatL3, 60f, "", 20f),
                    Mk(rc, "ul3_b", "NU_J4", "NU_L3_M", sJ4, sMer, s => LatL3, 60f, "", 20f),
                    Mk(rc, "ul3_merge", "NU_L3_M", "NU_M", sMer, sM, s => LatUp + (LatL3 - LatUp) * (1f - Smooth((sMer - s) / MergeLen)), 40f, "L", 10f),
                    Mk(rc, "ul4_run", "NU_L4_END", "NU_L4_A", sEnd, sL4, s => LatL4, 40f, "", 20f),
                    Mk(rc, "ul4_out", "NU_L4_A", "NU_J4", sL4, sJ4, s => LatL3 + (LatL4 - LatL3) * (1f - Smooth((sL4 - s) / L4Out)), 40f, "L", 10f)
                };
                foreach (var n in nodes) if (net.nodes.Exists(x => x.id == n.id)) throw new System.Exception("node " + n.id + " already exists");
                if (net.edges.Exists(e => e.id == "u16b")) throw new System.Exception("edge u16b already exists");

                // everything fits: now change the route data (split u16 at its last via point, then add the new nodes and edges)
                var tail = new EdgeSpec
                {
                    id = "u16b", fromNode = "NU_M", toNode = "U900", turnout = u16.turnout, gradientPermil = u16.gradientPermil, curveRadiusM = u16.curveRadiusM,
                    speedLimitKmh = u16.speedLimitKmh, dir = "U", baseId = "u16b", baseStart = 0f
                };
                u16.via.RemoveAt(3); u16.toNode = "NU_M";
                net.nodes.AddRange(nodes); net.edges.Add(tail); net.edges.AddRange(edges);
                GD.Print("Up tracks added beside the Up main: loop line from km " + ((sU - NewTracks.Datum) / 1000f).ToString("0.00", System.Globalization.CultureInfo.InvariantCulture)
                    + " to km " + ((sM - NewTracks.Datum) / 1000f).ToString("0.00", System.Globalization.CultureInfo.InvariantCulture) + ", siding to the dead end at km " + NewTracks.EndKm);
            }
            catch (System.Exception ex) { GD.PrintErr("Up tracks not added: " + ex.Message); }
        }
    }
}
