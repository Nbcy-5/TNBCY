using System.Collections.Generic;
using Godot;

namespace TNBCY
{
    // DRAFT (v5.162 / APK 206): a second, OUTER loop line and a second dead-end siding on each side of the line, between Secunderabad and Moula Ali only.
    // The tracks built before (NewTracks.cs on the Down side, UpTracks.cs on the Up side) are not changed: these only branch off them.
    //
    // WHY: the owner plans bullet / high-speed trains later, and special trains; extra loops and sidings help to hold, overtake or stable trains when traffic is heavy.
    // So these lines are laid with long, gentle switches (450 m / 250 m) and a 60 km/h loop speed that is one number per edge below (raise it when fast trains exist).
    //
    //   Down side (metres to the right of the Down main; negative = left):
    //     main 0 | L3 loop -8.5 | L4 -20 | L5 -26.5 | NEW outer loop -31.3 | NEW siding -35.8 (dead end at km 4.5)
    //   Up side:
    //     Down main 0 | Up main +4.5 | UL3 loop +13 | UL4 siding +20 | NEW outer loop +27 | NEW siding +31.5 (dead end at km 4.5)
    //
    //  - Down: the outer loop leaves the existing loop L3 at node NT_L3_A (km 2.46), swings out over 450 m to -31.3 (it stays outside L4 and L5 the whole way), runs to km 5.04 and then swings back
    //    over 400 m into node D2500 (km 5.44), the same node where L3 joins the Down main. The siding leaves the outer loop at km 3.5 and ends in a dead end at km 4.5 (buffer stop and a stabled rake).
    //  - Up: the outer loop leaves the existing loop UL3 at node NU_L3_A (km 5.22), swings out over 250 m to +27 (it crosses +20 before the siding's dead end at km 5.0), runs to km 2.24 and swings back over 450 m
    //    into node NU_L3_M, where UL3 starts to join the Up main. The siding flows from its dead end at km 4.5 and joins the outer loop at km 3.5 (like UL4 joins UL3).
    // So a train goes main -> existing loop -> outer loop -> back to the main (Down) or back to the existing loop (Up). Every switch defaults to MAIN, so the timetable trains are not changed.
    // Called from ExtraSignals.Add right after UpTracks.Add, on the plain route data. If anything does not fit, nothing is changed and a line is printed. Enabled = false switches it off.
    // NOTE: written without a compiler or a test run: look for "Outer tracks added" or "Outer tracks not added" in the Output panel.
    public static class OuterTracks
    {
        public static bool Enabled = true;
        public const float LatDO = -31.3f, LatDOS = -35.8f, LatUO = 27f, LatUOS = 31.5f;     // metres to the right of the Down main
        public const float OutLen = 450f, UpOutLen = 250f, SOut = 220f, MergeGap = 40f;       // metres along the line
        public const float JKm = 3.5f, SEndKm = 4.5f;                                         // where the sidings leave / end (km posts)

        static float Blend(float s, float a, float b, float from, float to)
        {
            float t = Mathf.Clamp((s - a) / (b - a), 0f, 1f); t = t * t * (3f - 2f * t);
            return from + (to - from) * t;
        }

        static NodeSpec Node(RouteCentre rc, string id, float s, float lat, string type)
        {
            Vector3 p = rc.Off(s, lat);
            return new NodeSpec { id = id, x = p.X, z = p.Z, type = type };
        }

        // an edge that runs from distance sFrom to sTo along the Down main (sTo > sFrom: a Down edge, sTo < sFrom: an Up edge), lat(s) = metres to the right of the Down main
        static EdgeSpec Mk(RouteCentre rc, string id, string from, string to, float sFrom, float sTo, System.Func<float, float> lat, float limit, string turnout, float step, string dir)
        {
            float mid = (sFrom + sTo) * .5f, sign = sTo >= sFrom ? 1f : -1f;
            var es = new EdgeSpec
            {
                id = id, fromNode = from, toNode = to, turnout = turnout, gradientPermil = rc.GradientAt(mid) * sign, curveRadiusM = rc.CurveAt(mid),
                speedLimitKmh = limit, dir = dir, baseId = id, baseStart = 0f
            };
            int n = Mathf.Max(2, Mathf.CeilToInt(Mathf.Abs(sTo - sFrom) / step));
            for (int i = 1; i < n; i++)
            {
                float s = sFrom + (sTo - sFrom) * i / n; Vector3 p = rc.Off(s, lat(s));
                es.via.Add(new List<float> { p.X, p.Z });
            }
            return es;
        }

        // the distance along the Down main at which the point lat metres to the right of it is nearest to target (searched from a to b every 0.5 m)
        static float Near(RouteCentre rc, float lat, NodeSpec target, float a, float b, out float dist)
        {
            float best = 1e30f, bs = a;
            for (float s = a; s <= b; s += .5f)
            {
                Vector3 q = rc.Off(s, lat); float dx = q.X - target.x, dz = q.Z - target.z, d2 = dx * dx + dz * dz;
                if (d2 < best) { best = d2; bs = s; }
            }
            dist = Mathf.Sqrt(best); return bs;
        }

        public static void Add(NetworkSpec net)
        {
            try
            {
                if (!Enabled || net == null || net.nodes == null || net.edges == null) return;
                if (net.edges.Exists(e => e.id == "no_out")) return;
                foreach (var id in new[] { "nt_l3_a", "nt_l3_merge", "nt_l4_run", "nt_l5_run", "ul3_a", "ul3_merge", "ul4_run" })
                    if (!net.edges.Exists(e => e.id == id)) throw new System.Exception("edge " + id + " not found (the earlier new tracks are not in this route)");
                NodeSpec nA = net.nodes.Find(n => n.id == "NT_L3_A"), nUA = net.nodes.Find(n => n.id == "NU_L3_A"), nUM = net.nodes.Find(n => n.id == "NU_L3_M");
                if (nA == null || nUA == null || nUM == null) throw new System.Exception("nodes NT_L3_A / NU_L3_A / NU_L3_M not found");

                var rc = new RouteCentre(TrackGraph.Build(net), "D0", 0f);
                float d900 = rc.NodeS("D900"), s0 = rc.NodeS("D1200"), sNode = rc.NodeS("D2500");
                if (d900 < 100f || s0 < 0f || sNode < 0f) throw new System.Exception("main line nodes D900 / D1200 / D2500 not found");

                float dist;
                float sA = Near(rc, NewTracks.LatL3, nA, s0, s0 + 600f, out dist);
                if (dist > 5f) throw new System.Exception("node NT_L3_A is not where it was expected");
                float sUA = Near(rc, UpTracks.LatL3, nUA, sNode - 600f, sNode, out dist);
                if (dist > 5f) throw new System.Exception("node NU_L3_A is not where it was expected");
                float sMer = Near(rc, UpTracks.LatL3, nUM, d900 + 100f, d900 + 900f, out dist);
                if (dist > 5f) throw new System.Exception("node NU_L3_M is not where it was expected");

                float sJ = JKm * 1000f + NewTracks.Datum, sSE = SEndKm * 1000f + NewTracks.Datum, sMa = NewTracks.EndS + MergeGap;
                if (sA + OutLen + 100f > sJ || sJ + SOut + 100f > sSE || sSE + 60f > sMa || sMa + 150f > sNode || sUA - UpOutLen < sSE + 60f || sMer + OutLen + 100f > sJ)
                    throw new System.Exception("the outer tracks do not fit the route (L3 at " + Mathf.RoundToInt(sA) + " m, D2500 at " + Mathf.RoundToInt(sNode) + " m, UL3 at " + Mathf.RoundToInt(sMer) + " / " + Mathf.RoundToInt(sUA) + " m)");

                float sNA = sA + OutLen, sNM = sMer + OutLen, sUO = sUA - UpOutLen;
                var nodes = new List<NodeSpec>
                {
                    Node(rc, "NT_O_A", sNA, LatDO, "plain"), Node(rc, "NT_O_J", sJ, LatDO, "plain"), Node(rc, "NT_O_M", sMa, LatDO, "plain"),
                    Node(rc, "NT_O_S_A", sJ + SOut, LatDOS, "plain"), Node(rc, "NT_O_S_END", sSE, LatDOS, "buffer"),
                    Node(rc, "NU_O_A", sUO, LatUO, "plain"), Node(rc, "NU_O_J", sJ, LatUO, "plain"), Node(rc, "NU_O_M", sNM, LatUO, "plain"),
                    Node(rc, "NU_O_S_A", sJ + SOut, LatUOS, "plain"), Node(rc, "NU_O_S_END", sSE, LatUOS, "buffer")
                };
                // The order matters: the first edge out of a node is MAIN. NT_L3_A / NU_L3_A: the existing loop first (they are earlier in the list), then the outer loop. NT_O_J / NU_O_J: the outer loop first, then the siding.
                var edges = new List<EdgeSpec>
                {
                    Mk(rc, "no_out", "NT_L3_A", "NT_O_A", sA, sNA, s => Blend(s, sA, sNA, NewTracks.LatL3, LatDO), 40f, "L", 10f, "D"),
                    Mk(rc, "no_a", "NT_O_A", "NT_O_J", sNA, sJ, s => LatDO, 60f, "", 20f, "D"),
                    Mk(rc, "no_b", "NT_O_J", "NT_O_M", sJ, sMa, s => LatDO, 60f, "", 20f, "D"),
                    Mk(rc, "no_s_out", "NT_O_J", "NT_O_S_A", sJ, sJ + SOut, s => Blend(s, sJ, sJ + SOut, LatDO, LatDOS), 40f, "L", 10f, "D"),
                    Mk(rc, "no_s_run", "NT_O_S_A", "NT_O_S_END", sJ + SOut, sSE, s => LatDOS, 40f, "", 20f, "D"),
                    Mk(rc, "no_merge", "NT_O_M", "D2500", sMa, sNode, s => Blend(s, sMa, sNode, LatDO, 0f), 40f, "L", 10f, "D"),

                    Mk(rc, "uo_out", "NU_L3_A", "NU_O_A", sUA, sUO, s => Blend(s, sUA, sUO, UpTracks.LatL3, LatUO), 40f, "L", 10f, "U"),
                    Mk(rc, "uo_a", "NU_O_A", "NU_O_J", sUO, sJ, s => LatUO, 60f, "", 20f, "U"),
                    Mk(rc, "uo_b", "NU_O_J", "NU_O_M", sJ, sNM, s => LatUO, 60f, "", 20f, "U"),
                    Mk(rc, "uo_merge", "NU_O_M", "NU_L3_M", sNM, sMer, s => Blend(s, sNM, sMer, LatUO, UpTracks.LatL3), 40f, "L", 10f, "U"),
                    Mk(rc, "us_run", "NU_O_S_END", "NU_O_S_A", sSE, sJ + SOut, s => LatUOS, 40f, "", 20f, "U"),
                    Mk(rc, "us_out", "NU_O_S_A", "NU_O_J", sJ + SOut, sJ, s => Blend(s, sJ + SOut, sJ, LatUOS, LatUO), 40f, "L", 10f, "U")
                };
                foreach (var n in nodes) if (net.nodes.Exists(x => x.id == n.id)) throw new System.Exception("node " + n.id + " already exists");
                foreach (var e in edges) if (net.edges.Exists(x => x.id == e.id)) throw new System.Exception("edge " + e.id + " already exists");

                net.nodes.AddRange(nodes); net.edges.AddRange(edges);
                GD.Print("Outer tracks added: Down outer loop km " + ((sA - NewTracks.Datum) / 1000f).ToString("0.00", System.Globalization.CultureInfo.InvariantCulture) + " to " + ((sNode - NewTracks.Datum) / 1000f).ToString("0.00", System.Globalization.CultureInfo.InvariantCulture)
                    + ", Up outer loop km " + ((sUA - NewTracks.Datum) / 1000f).ToString("0.00", System.Globalization.CultureInfo.InvariantCulture) + " to " + ((sMer - NewTracks.Datum) / 1000f).ToString("0.00", System.Globalization.CultureInfo.InvariantCulture) + ", a siding on each side to km " + SEndKm);
            }
            catch (System.Exception ex) { GD.PrintErr("Outer tracks not added: " + ex.Message); }
        }
    }
}
