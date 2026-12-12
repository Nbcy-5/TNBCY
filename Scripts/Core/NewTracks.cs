using System.Collections.Generic;
using Godot;

namespace TNBCY
{
    // The real Down main line, followed node by node (so every cut the station limit makes is included), measured the way the km posts are:
    // km N is N * 1000 + 765 m along it (765 m = the start point of the first train). Used by the new-tracks add-on, the embankment and the wall.
    // It starts at node D900 (the end of the Secunderabad throat, the same node in the plain route and in the rebuilt station), which stands NewTracks.BaseS metres from the start of the line.
    public sealed class RouteCentre
    {
        readonly List<TEdge> edges = new List<TEdge>(); readonly List<float> starts = new List<float>();
        readonly Dictionary<string, float> nodeS = new Dictionary<string, float>();
        public float Total;

        public RouteCentre(TrackGraph g) : this(g, "D900", NewTracks.BaseS > 100f ? NewTracks.BaseS : 2250f) { }

        public RouteCentre(TrackGraph g, string startNode, float startS)
        {
            TNode n;
            if (!g.Nodes.TryGetValue(startNode, out n)) throw new System.Exception("node " + startNode + " not found");
            float acc = startS;
            for (int guard = 0; n != null && guard < 600; guard++)
            {
                nodeS[n.Id] = acc;
                TEdge pick = null;
                foreach (var o in n.Outs)
                {
                    if (o == null || o.Virtual || o.Crossover || o.Turnout || o.Dir != 'D') continue;
                    pick = o; break;
                }
                if (pick == null) break;
                edges.Add(pick); starts.Add(acc); acc += pick.Length; n = pick.To;
            }
            if (n != null && !nodeS.ContainsKey(n.Id)) nodeS[n.Id] = acc;
            Total = acc;
            if (edges.Count < 5) throw new System.Exception("the Down main could not be followed");
        }

        // distance along the Down main of a node, -1 when the node is not on it
        public float NodeS(string id) { float s; return nodeS.TryGetValue(id, out s) ? s : -1f; }

        int Find(float s)
        {
            int lo = 0, hi = edges.Count - 1;
            while (lo < hi) { int mid = (lo + hi + 1) / 2; if (starts[mid] <= s) lo = mid; else hi = mid - 1; }
            return lo;
        }

        public void At(float s, out Vector3 p, out Vector3 d)
        {
            int i = Find(s); float off = Mathf.Clamp(s - starts[i], 0f, edges[i].Length);
            p = edges[i].PosAt(off); p.Y = 0f;
            d = edges[i].DirAt(off); d.Y = 0f; d = d.LengthSquared() < 1e-6f ? Vector3.Forward : d.Normalized();
        }

        public float GradientAt(float s) { return edges[Find(s)].Gradient; }
        public float CurveAt(float s) { return edges[Find(s)].CurveR; }

        // a point lat metres to the RIGHT of the Down main (negative = left, the side of the new tracks)
        public Vector3 Off(float s, float lat)
        {
            Vector3 p, d; At(s, out p, out d);
            return p + new Vector3(-d.Z, 0f, d.X) * lat;
        }
    }

    // New tracks beside the Down main out of Secunderabad, from the hand-drawn sketch (photo 1000301321.jpg), laid out on the LEFT of the Down main:
    //
    //   Up main  |  Down main  |  loop track (new)  |  cement wall  |  new Up track  |  new Down track
    //                             L3 (from D1200)                      L4               L5
    //
    //  - L3, the loop track, leaves the Down main at node D1200, runs beside it and joins the Down main again at node D2500 (loop for Down trains only).
    //  - L4 leaves L3, L5 leaves L4. Both run on an embankment to a buffer stop at km 5 (the 5th kilometre from Secunderabad) and are for stabling ICF / LHB rakes.
    //  - A cement basement wall stands between the loop track and L4 (MainNewTracks.cs).
    // Every switch defaults to MAIN (the Down main / the loop track), so nothing changes for the timetable trains.
    // Everything runs inside try / catch: if the main line cannot be followed, the route is left exactly as it was. Enabled = false switches it off.
    public static class NewTracks
    {
        public static bool Enabled = true;
        public static float BaseS;      // distance of node D900 from the start of the line, measured on the plain route (0 = not measured, 2250 m is used)
        public const float LatL3 = -8.5f, LatL4 = -20f, LatL5 = -26.5f, LatWall = -14.5f;     // metres to the right of the Down main (negative = left)
        public const float EndKm = 5f, Datum = 765f;
        public const float L3Out = 220f, J4Gap = 400f, L4Out = 220f, J5Gap = 780f, L5Out = 130f, MergeLen = 250f;   // metres along the Down main from node D1200

        public static float EndS { get { return EndKm * 1000f + Datum; } }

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

        static EdgeSpec Mk(RouteCentre rc, string id, string from, string to, float sa, float sb, System.Func<float, float> lat, float limit, string turnout, float step)
        {
            var es = new EdgeSpec
            {
                id = id, fromNode = from, toNode = to, turnout = turnout, gradientPermil = rc.GradientAt((sa + sb) * .5f), curveRadiusM = rc.CurveAt((sa + sb) * .5f),
                speedLimitKmh = limit, dir = "D", baseId = id, baseStart = 0f
            };
            int n = Mathf.Max(2, Mathf.CeilToInt((sb - sa) / step));
            for (int i = 1; i < n; i++)
            {
                float s = sa + (sb - sa) * i / n; Vector3 p = rc.Off(s, lat(s));
                es.via.Add(new List<float> { p.X, p.Z });
            }
            return es;
        }

        // Called at the very start of the route set-up (before the Secunderabad limit rebuild), on the plain route data.
        public static void Add(NetworkSpec net)
        {
            try
            {
                if (!Enabled || net == null || net.nodes == null || net.edges == null) return;
                if (net.edges.Exists(e => e.id == "nt_l3_out")) return;
                var rc = new RouteCentre(TrackGraph.Build(net), "D0", 0f);
                float d900 = rc.NodeS("D900"); if (d900 > 100f) BaseS = d900;
                float s0 = rc.NodeS("D1200"), sNode = rc.NodeS("D2500"), sEnd = EndS;
                if (s0 < 0f || sNode < 0f) throw new System.Exception("main line nodes D1200 / D2500 not found");
                float sMerge = sNode - MergeLen;
                if (sEnd < s0 + J5Gap + L5Out + 400f || sMerge < sEnd + 20f) throw new System.Exception("the 5 km point does not fit the route (D1200 at " + Mathf.RoundToInt(s0) + " m, D2500 at " + Mathf.RoundToInt(sNode) + " m)");
                float sL3 = s0 + L3Out, sJ4 = s0 + J4Gap, sL4 = sJ4 + L4Out, sJ5 = s0 + J5Gap, sL5 = sJ5 + L5Out;

                var nodes = new List<NodeSpec>
                {
                    Node(rc, "NT_L3_A", sL3, LatL3, "plain"), Node(rc, "NT_J4", sJ4, LatL3, "plain"), Node(rc, "NT_L3_M", sMerge, LatL3, "plain"),
                    Node(rc, "NT_L4_A", sL4, LatL4, "plain"), Node(rc, "NT_J5", sJ5, LatL4, "plain"), Node(rc, "NT_L4_END", sEnd, LatL4, "buffer"),
                    Node(rc, "NT_L5_A", sL5, LatL5, "plain"), Node(rc, "NT_L5_END", sEnd, LatL5, "buffer")
                };
                // The order matters: the first edge out of a node is MAIN. NT_J4: loop track first, then L4. NT_J5: L4 first, then L5.
                var edges = new List<EdgeSpec>
                {
                    Mk(rc, "nt_l3_out", "D1200", "NT_L3_A", s0, sL3, s => Blend(s, s0, sL3, 0f, LatL3), 40f, "L", 10f),
                    Mk(rc, "nt_l3_a", "NT_L3_A", "NT_J4", sL3, sJ4, s => LatL3, 60f, "", 20f),
                    Mk(rc, "nt_l3_b", "NT_J4", "NT_L3_M", sJ4, sMerge, s => LatL3, 60f, "", 20f),
                    Mk(rc, "nt_l4_out", "NT_J4", "NT_L4_A", sJ4, sL4, s => Blend(s, sJ4, sL4, LatL3, LatL4), 40f, "L", 10f),
                    Mk(rc, "nt_l4_a", "NT_L4_A", "NT_J5", sL4, sJ5, s => LatL4, 40f, "", 20f),
                    Mk(rc, "nt_l4_run", "NT_J5", "NT_L4_END", sJ5, sEnd, s => LatL4, 40f, "", 20f),
                    Mk(rc, "nt_l5_out", "NT_J5", "NT_L5_A", sJ5, sL5, s => Blend(s, sJ5, sL5, LatL4, LatL5), 40f, "L", 10f),
                    Mk(rc, "nt_l5_run", "NT_L5_A", "NT_L5_END", sL5, sEnd, s => LatL5, 40f, "", 20f),
                    Mk(rc, "nt_l3_merge", "NT_L3_M", "D2500", sMerge, sNode, s => Blend(s, sMerge, sNode, LatL3, 0f), 40f, "L", 10f)
                };
                foreach (var n in nodes) if (net.nodes.Exists(x => x.id == n.id)) throw new System.Exception("node " + n.id + " already exists");
                net.nodes.AddRange(nodes); net.edges.AddRange(edges);
                GD.Print("New tracks added beside the Down main: loop track + two stabling tracks to km " + EndKm + " (" + Mathf.RoundToInt(sEnd - s0) + " m from D1200)");
            }
            catch (System.Exception ex) { GD.PrintErr("New tracks not added: " + ex.Message); }
        }
    }
}
