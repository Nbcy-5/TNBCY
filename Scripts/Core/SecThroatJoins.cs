using System.Collections.Generic;
using Godot;

namespace TNBCY
{
    // DRAFT: the Platform 1, 2, 8 and 10 tracks of Secunderabad are joined smoothly to the mains, before the Malkajgiri line splits off:
    //  P1 -> Down main (P3 track) at z -2060, P2 -> Up main (P4 track) at z -2060, crossing the Down main flat on the way.
    //  P8 and P10 -> Up main at node U900 (z -2250): they curve out from their old ends (z -2060). Tight bends (about 135 m and 100 m radius).
    // Added after SecunderabadSketchStation. If anything fails the route data is put back as it was. Enabled = false switches it off.
    // NOT built or run yet.
    public static class SecThroatJoins
    {
        public static bool Enabled = true;
        const float XoKmh = 30f;

        public static void Add(NetworkSpec net)
        {
            if (!Enabled || !SecunderabadSketchStation.Applied || net.edges.Exists(e => e.id == "xo_SK_join_p1")) return;
            var p1 = net.edges.Find(e => e.id == "sk_p1_t"); var p2 = net.edges.Find(e => e.id == "sk_p2_0");
            var p8 = net.edges.Find(e => e.id == "sk_p8_0"); var p10 = net.edges.Find(e => e.id == "sk_p10_0");
            var down = net.edges.Find(e => e.id == "sk_down_link"); var up = net.edges.Find(e => e.id == "sk_up_link");
            if (p1 == null || p2 == null || p8 == null || p10 == null || down == null || up == null) { GD.PrintErr("Secunderabad joins: tracks not found"); return; }

            var nodes0 = new List<NodeSpec>(net.nodes); var edges0 = new List<EdgeSpec>(net.edges); var signals0 = new List<NetSignalSpec>(net.signals);
            // the old dead ends become plain nodes; remember their types in case of a roll back
            var ends = new List<NodeSpec>(); var types = new List<string>();
            try
            {
                var twin1 = net.edges.Find(e => e.id == "r~sk_p1_t"); var twinDown = net.edges.Find(e => e.id == "r~sk_down_link");
                if (twin1 == null || twinDown == null) throw new System.Exception("twin track missing");
                foreach (var id in new[] { p1.toNode, p8.fromNode, p10.fromNode })
                {
                    var nd = net.nodes.Find(n => n.id == id);
                    if (nd == null) throw new System.Exception("end node missing: " + id);
                    ends.Add(nd); types.Add(nd.type); nd.type = "plain";
                }
                // Up-direction graph: from = on the main, to = the old end of the platform track
                Join(net, twinDown.toNode, twin1.fromNode, "xo_SK_join_p1");
                Join(net, up.toNode, p2.fromNode, "xo_SK_join_p2");
                Join(net, up.fromNode, p8.fromNode, "xo_SK_join_p8");
                Join(net, up.fromNode, p10.fromNode, "xo_SK_join_p10");
                GD.Print("Secunderabad joins added: P1 to the Down main, P2, P8 and P10 to the Up main");
            }
            catch (System.Exception ex)
            {
                net.nodes.Clear(); net.nodes.AddRange(nodes0); net.edges.Clear(); net.edges.AddRange(edges0); net.signals.Clear(); net.signals.AddRange(signals0);
                for (int i = 0; i < ends.Count; i++) ends[i].type = types[i];
                GD.PrintErr("Secunderabad joins not added: " + ex.Message);
            }
        }

        // One S-curve and its hidden reverse twin, by the same rules as the crossovers in SecunderabadSketchStation.
        static void Join(NetworkSpec net, string fromId, string toId, string id)
        {
            var graph = TrackGraph.Build(net);
            TNode from, to;
            if (!graph.Nodes.TryGetValue(fromId, out from) || !graph.Nodes.TryGetValue(toId, out to)) throw new System.Exception("node missing (" + fromId + " -> " + toId + ")");
            if (from.Outs.Count < 1 || to.Outs.Count < 1) throw new System.Exception("no through track (" + fromId + " -> " + toId + ")");
            TEdge fromMain = from.Outs[0], toMain = to.Outs[0];
            if (fromMain.Twin == null || toMain.Twin == null) throw new System.Exception("two-way track twin is missing");
            if (to.Pos.Z <= from.Pos.Z + 20f) throw new System.Exception("the join does not run toward the station");

            Vector3 a = from.Pos, b = to.Pos; float chord = a.DistanceTo(b);
            Vector3 m0 = fromMain.DirAt(0f).Normalized() * chord, m1 = toMain.DirAt(0f).Normalized() * chord;
            var via = new List<List<float>>();
            for (int i = 1; i < 20; i++)
            {
                float u = i / 20f, u2 = u * u, u3 = u2 * u;
                Vector3 p = a * (2f * u3 - 3f * u2 + 1f) + m0 * (u3 - 2f * u2 + u) + b * (-2f * u3 + 3f * u2) + m1 * (u3 - u2);
                via.Add(new List<float> { p.X, p.Z });
            }
            var back = new List<List<float>>();
            for (int i = via.Count - 1; i >= 0; i--) back.Add(new List<float>(via[i]));

            TNode fromMirror = fromMain.Twin.To, toMirror = toMain.Twin.To;
            string twinId = "r~" + id;
            net.edges.Add(new EdgeSpec { id = id, fromNode = fromId, toNode = toId, turnout = "R", via = via, gradientPermil = 0f, curveRadiusM = 400f, speedLimitKmh = XoKmh, crossover = true, dir = "U", baseId = id, baseStart = 0f });
            net.edges.Add(new EdgeSpec { id = twinId, fromNode = toMirror.Id, toNode = fromMirror.Id, turnout = "R", via = back, gradientPermil = 0f, curveRadiusM = 400f, speedLimitKmh = XoKmh, virt = true, crossover = true, twinOf = id, dir = "D", baseId = twinId, baseStart = 0f });
            Guard(net, graph, from, fromMain.Dir, id + "-U");
            Guard(net, graph, toMirror, toMain.Twin.Dir, id + "-D");
        }

        // guard signal on the longest plain track that leads into the node, clear of other signals
        static void Guard(NetworkSpec net, TrackGraph graph, TNode node, char dir, string id)
        {
            TEdge approach = null;
            foreach (var e in graph.AllEdges)
            {
                if (e == null || e.To != node || e.Dir != dir || e.Turnout || e.Crossover || e.Length < 18f) continue;
                if (approach == null || e.Length > approach.Length) approach = e;
            }
            if (approach == null) return;
            float setback = Mathf.Min(45f, Mathf.Max(8f, approach.Length * .15f));
            for (int attempt = 0; attempt < 7; attempt++)
            {
                float off = approach.Length - setback - attempt * 24f;
                if (off < 1f) break;
                if (net.signals.Exists(s => s.edge == approach.Id && Mathf.Abs(s.offsetM - off) < 28f)) continue;
                net.signals.Add(new NetSignalSpec { id = id, edge = approach.Id, offsetM = off, held = false, holdSeconds = 20f, dir = dir.ToString(), guard = true });
                return;
            }
        }
    }
}
