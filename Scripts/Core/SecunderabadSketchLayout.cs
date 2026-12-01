using System.Collections.Generic;
using Godot;

namespace TNBCY
{
    // DRAFT (based on main v120): Secunderabad Jn station throat, from the user's hand-drawn sketch, from the platform tracks up to the Down / Up main lines.
    //
    // Sketch (photo 1000272032.jpg, turned 90 degrees):
    //  - 10 platform tracks P1..P10, joined by crossovers that CROSS each other (scissors, X shapes) and then fan in to the Up and Down main lines.
    //  - Down main = P1 track (d0), Up main = P2 track (u17). P3..P10 are the yard tracks A..H in Data/network_demo.json and Scripts/Core/YardExtension.cs.
    //
    // What main already has (v120): a one-way ladder of turnouts (D -> E -> F -> G -> H), the Platform 1 / 2 crossovers to P3..P10, and P3-P4 / P4-P5/6 links.
    // What was missing against the sketch: the opposite-leaning crossovers inside each platform PAIR, so that two crossovers cross each other as an X (scissors).
    // Platforms sit between the pairs, so a crossover only joins the two tracks of one pair (P5/P6 and P9/P10 here) and only inside the throat, before the platforms start.
    //
    // This draft adds the P5/P6 and P9/P10 scissors. Each link is independent and all-or-nothing: if its checks fail it is skipped and the route is left as it was.
    // The rail frogs where the two crossovers cross are drawn by the existing RTCrossoverFrogs() in MainRealTrack.cs, nothing else is needed.
    // Switch the whole add-on off with Enabled = false.
    //
    // NOT built or run yet (no Godot in the chat). Build it and look at Secunderabad's throat before merging.
    public static class SecunderabadSketchLayout
    {
        public static bool Enabled = true;

        sealed class Link { public string From, To, Id; }

        // From = the node nearer the mains (smaller z), To = the node nearer the platforms. Each pair gets one crossover leaning each way.
        static readonly Link[] Links =
        {
            new Link { From = "SC_YARD_C_J1300", To = "SC_YARD_D_J1100", Id = "xo_SC_sketch_p5_p6" },    // P5 -> P6 (200 m)
            new Link { From = "SCY_D",           To = "SC_YARD_C_J1200", Id = "xo_SC_sketch_p6_p5" },    // P6 -> P5 (100 m), crosses the one above
            new Link { From = "SC_YARD_G_J950",  To = "SC_YARD_H_J700",  Id = "xo_SC_sketch_p9_p10" },   // P9 -> P10 (250 m)
            new Link { From = "SCY_H1",          To = "SC_YARD_G_J700",  Id = "xo_SC_sketch_p10_p9" },   // P10 -> P9 (210 m), crosses the one above
        };

        // Call after YardExtension.AddCrossovers(net) (the reverse twins of the yard tracks must exist).
        public static void AddSketchCrossovers(NetworkSpec net)
        {
            try
            {
                if (!Enabled || net == null || net.nodes == null || net.edges == null || net.signals == null) return;
                if (!net.edges.Exists(e => e.id == "sc_yard_e")) return;      // Platforms 7-10 must be there
                int ok = 0;
                foreach (var l in Links) if (Crossover(net, l.From, l.To, l.Id)) ok++;
                GD.Print("Secunderabad sketch scissors: " + ok + " of " + Links.Length + " crossovers in place");
            }
            catch (System.Exception ex) { GD.PrintErr("Secunderabad sketch crossovers stopped safely: " + ex.Message); }
        }

        // ---------------------------------------------------------------- helpers (same rules as the Secunderabad ladder in Scenario.cs / YardExtension.cs)
        static List<List<float>> Spline(Vector3 from, Vector3 to, Vector3 fromDir, Vector3 toDir)
        {
            int steps = 20; float chord = from.DistanceTo(to);
            Vector3 m0 = fromDir.Normalized() * chord, m1 = toDir.Normalized() * chord;
            var points = new List<List<float>>();
            for (int i = 1; i < steps; i++)
            {
                float u = i / (float)steps, u2 = u * u, u3 = u2 * u;
                Vector3 p = from * (2f * u3 - 3f * u2 + 1f) + m0 * (u3 - 2f * u2 + u) + to * (-2f * u3 + 3f * u2) + m1 * (u3 - u2);
                points.Add(new List<float> { p.X, p.Z });
            }
            return points;
        }

        static void ApproachSignal(NetworkSpec net, TrackGraph graph, TNode node, char dir, string id)
        {
            TEdge approach = null;
            foreach (var e in graph.AllEdges)
            {
                if (e == null || e.To != node || e.Dir != dir || e.Turnout || e.Crossover || e.Length < 18f) continue;
                if (approach == null || e.Length > approach.Length) approach = e;
            }
            if (approach == null) { GD.PrintErr("Secunderabad signal " + id + " not added: no clear incoming approach edge"); return; }
            float setback = Mathf.Min(45f, Mathf.Max(8f, approach.Length * .15f));
            for (int attempt = 0; attempt < 7; attempt++)
            {
                float off = approach.Length - setback - attempt * 24f;
                if (off < 1f) break;
                bool crowded = false;
                foreach (var old in net.signals) if (old.edge == approach.Id && Mathf.Abs(old.offsetM - off) < 28f) { crowded = true; break; }
                if (crowded) continue;
                net.signals.Add(new NetSignalSpec { id = id, edge = approach.Id, offsetM = off, held = false, holdSeconds = 20f, dir = dir.ToString(), guard = true });
                return;
            }
            GD.PrintErr("Secunderabad signal " + id + " not added: approach has no free signal spacing");
        }

        static bool Crossover(NetworkSpec net, string fromId, string toId, string id)
        {
            try
            {
                string twinId = "r~" + id;
                if (net.edges.Exists(e => e.id == id) || net.edges.Exists(e => e.id == twinId)) return true;
                var graph = TrackGraph.Build(net);
                TNode from, to;
                if (!graph.Nodes.TryGetValue(fromId, out from) || !graph.Nodes.TryGetValue(toId, out to)) throw new System.Exception("required throat node is missing (" + fromId + " -> " + toId + ")");
                if (from.Outs.Count < 1 || to.Outs.Count < 1 || from.Outs[0].Turnout || from.Outs[0].Crossover || to.Outs[0].Turnout || to.Outs[0].Crossover) throw new System.Exception("junction has no MAIN through track (" + fromId + " -> " + toId + ")");
                TEdge fromMain = from.Outs[0], toMain = to.Outs[0];
                if (fromMain.Twin == null || toMain.Twin == null) throw new System.Exception("two-way track twin is missing");
                if (to.Pos.Z <= from.Pos.Z + 20f) throw new System.Exception("crossover does not progress toward the station");
                Vector3 fromDir = fromMain.DirAt(0f), toDir = toMain.DirAt(0f);
                if (fromDir.Dot(toDir) < 0.35f) throw new System.Exception("throat tracks do not share a compatible running direction");
                TNode fromMirror = fromMain.Twin.To, toMirror = toMain.Twin.To;
                if (fromMirror == null || toMirror == null) throw new System.Exception("reverse junction node is missing");
                var via = Spline(from.Pos, to.Pos, fromDir, toDir);
                var edge = new EdgeSpec { id = id, fromNode = fromId, toNode = toId, turnout = "R", via = via, gradientPermil = 0f, curveRadiusM = 800f, speedLimitKmh = 25f, crossover = true, dir = "U", baseId = id, baseStart = 0f };
                var reverseVia = new List<List<float>>();
                for (int i = via.Count - 1; i >= 0; i--) reverseVia.Add(new List<float>(via[i]));
                bool reverseNeedsStartFrog = true;
                foreach (var incoming in graph.AllEdges) if (incoming.To == to && !incoming.Turnout && incoming != toMain) { reverseNeedsStartFrog = false; break; }
                var reverse = new EdgeSpec { id = twinId, fromNode = toMirror.Id, toNode = fromMirror.Id, turnout = reverseNeedsStartFrog ? "R" : "", via = reverseVia, gradientPermil = 0f, curveRadiusM = 800f, speedLimitKmh = 25f, virt = true, crossover = true, twinOf = id, dir = "D", baseId = twinId, baseStart = 0f };
                net.edges.Add(edge); net.edges.Add(reverse);
                ApproachSignal(net, graph, from, fromMain.Dir, id + "-U");
                ApproachSignal(net, graph, toMirror, toMain.Twin.Dir, id + "-D");
                GD.Print("Secunderabad sketch crossover: " + id + " (" + Mathf.RoundToInt(from.Pos.DistanceTo(to.Pos)) + " m); default MAIN retained");
                return true;
            }
            catch (System.Exception ex) { GD.PrintErr("Secunderabad sketch crossover " + id + " not added: " + ex.Message); return false; }
        }
    }
}
