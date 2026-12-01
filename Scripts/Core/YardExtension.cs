using System.Collections.Generic;
using Godot;

namespace TNBCY
{
    // v5.75: Secunderabad Platforms 7, 8, 9 and 10 (yard tracks E, F, G and H, east of Platform 6).
    //  - AddTracks (before the limits are expanded): the four tracks hang off the yard entry ladder (D -> E -> F -> G -> H), so the Up main reaches every one of them,
    //    and their hidden reverse twins lead back down the same ladder to the Down main. All of them join the "SC" limit as extra edges.
    //    They run north and merge (F into E, G into F, H into G) into one exit line that ends at SCY_E_END.
    //  - AddCrossovers (after the limits are expanded): every new track also gets crossovers from the Down main (Platform 1) and the Up main (Platform 2).
    // Everything is all-or-nothing: if anything goes wrong the route is left exactly as it was.
    public static class YardExtension
    {
        sealed class Trk { public string L; public float X, Z1, ZJ1, ZJ2, ZEnd, StopOff; public string Parent, EndType, Side; public int Pf; }

        static readonly Trk[] Tracks =
        {
            new Trk { L = "e", X = 42.45f, Parent = "SCY_D",  Z1 = -1200f, ZJ1 = -1150f, ZJ2 = -800f, ZEnd = 260f,  EndType = "end",   StopOff = 100f, Side = "R", Pf = 7 },
            new Trk { L = "f", X = 46.95f, Parent = "SCY_E1", Z1 = -1110f, ZJ1 = -1060f, ZJ2 = -700f, ZEnd = 120f,  EndType = "plain", StopOff = 410f, Side = "L", Pf = 8 },
            new Trk { L = "g", X = 57.35f, Parent = "SCY_F1", Z1 = -1000f, ZJ1 = -950f,  ZJ2 = -700f, ZEnd = -30f,  EndType = "plain", StopOff = 410f, Side = "R", Pf = 9 },
            new Trk { L = "h", X = 61.85f, Parent = "SCY_G1", Z1 = -910f,  ZJ1 = -860f,  ZJ2 = -700f, ZEnd = -200f, EndType = "plain", StopOff = 410f, Side = "L", Pf = 10 },
        };

        static string U(string l) { return l.ToUpperInvariant(); }
        static string N1(Trk t) { return "SCY_" + U(t.L) + "1"; }
        static string NJ1(Trk t) { return "SC_YARD_" + U(t.L) + "_J" + (-(int)t.ZJ1); }
        static string NJ2(Trk t) { return "SC_YARD_" + U(t.L) + "_J" + (-(int)t.ZJ2); }
        static string NEnd(Trk t) { return "SCY_" + U(t.L) + "_END"; }

        // Smooth S-curve between two parallel tracks: it leaves and joins both of them in line with the rails.
        static List<List<float>> SCurve(float x0, float z0, float x1, float z1)
        {
            int n = Mathf.Max(2, Mathf.CeilToInt(Mathf.Abs(z1 - z0) / 14f));
            var pts = new List<List<float>>();
            for (int i = 1; i < n; i++)
            {
                float u = i / (float)n, w = u * u * (3f - 2f * u);
                pts.Add(new List<float> { x0 + (x1 - x0) * w, z0 + (z1 - z0) * u });
            }
            return pts;
        }

        static EdgeSpec Edge(string id, string from, string to, string turnout, List<List<float>> via, float dx, float dz)
        {
            float r = Mathf.Abs(dx) > 0.01f ? dz * dz / (4f * Mathf.Abs(dx)) : 0f;
            return new EdgeSpec { id = id, fromNode = from, toNode = to, turnout = turnout, via = via ?? new List<List<float>>(), gradientPermil = 0f, curveRadiusM = r, speedLimitKmh = 25f };
        }

        public static void AddTracks(NetworkSpec net)
        {
            try
            {
                if (net == null || net.nodes == null || net.edges == null || net.signals == null || net.stations == null || net.limits == null) return;
                if (net.edges.Exists(e => e.id == "sc_yard_e")) return;
                LimitSpec lim = net.limits.Find(l => l.id == "SC");
                if (lim == null || lim.extraEdges == null || !net.nodes.Exists(n => n.id == "SCY_D") || !net.edges.Exists(e => e.id == "sc_yard_d")) return;

                var nodes = new List<NodeSpec>(); var edges = new List<EdgeSpec>(); var sigs = new List<NetSignalSpec>(); var sts = new List<NetStationSpec>(); var extra = new List<string>();
                float px = 32.05f, pz = -1300f;                       // SCY_D
                foreach (var t in Tracks)
                {
                    string l = t.L, n1 = N1(t), j1 = NJ1(t), j2 = NJ2(t), ne = NEnd(t);
                    nodes.Add(new NodeSpec { id = n1, x = t.X, z = t.Z1, type = "plain" });
                    nodes.Add(new NodeSpec { id = j1, x = t.X, z = t.ZJ1, type = "plain" });
                    nodes.Add(new NodeSpec { id = j2, x = t.X, z = t.ZJ2, type = "plain" });
                    nodes.Add(new NodeSpec { id = ne, x = t.X, z = t.ZEnd, type = t.EndType });
                    // main track pieces first so MAIN stays the first way out of every switch
                    string eEntry = "sc_yard_" + l + "_entry", eA = "sc_yard_" + l, eB = "sc_yard_" + l + "_seg1", eC = "sc_yard_" + l + "_seg2";
                    edges.Add(Edge(eEntry, t.Parent, n1, "L", SCurve(px, pz, t.X, t.Z1), t.X - px, t.Z1 - pz));
                    edges.Add(Edge(eA, n1, j1, "", null, 0f, 0f));
                    edges.Add(Edge(eB, j1, j2, "", null, 0f, 0f));
                    edges.Add(Edge(eC, j2, ne, "", null, 0f, 0f));
                    extra.Add(eEntry); extra.Add(eA); extra.Add(eB); extra.Add(eC);
                    px = t.X; pz = t.Z1;
                }
                // merge chain: H into G, G into F, F into E (turnout flagged like the existing yard merges)
                for (int i = Tracks.Length - 1; i >= 1; i--)
                {
                    Trk a = Tracks[i], b = Tracks[i - 1];
                    string mid = "sc_yard_" + a.L + "_merge";
                    edges.Add(Edge(mid, NEnd(a), NEnd(b), "L", SCurve(a.X, a.ZEnd, b.X, b.ZEnd), b.X - a.X, b.ZEnd - a.ZEnd));
                    extra.Add(mid);
                }
                // stop marks and starter signals (same pattern as the existing platforms)
                foreach (var t in Tracks)
                {
                    string eC = "sc_yard_" + t.L + "_seg2"; float len = t.ZEnd - t.ZJ2;
                    string name = "Secunderabad Jn (SC) Platform " + t.Pf;
                    sts.Add(new NetStationSpec { name = name, edge = eC, offsetM = t.StopOff, stop = true, side = t.Side, dwellS = 15f });
                    sts.Add(new NetStationSpec { name = name, edge = "r~" + eC, offsetM = len - t.StopOff, stop = true, side = t.Side, dwellS = 15f });
                    sigs.Add(new NetSignalSpec { id = "SC-P" + t.Pf + "-START-U", edge = eC, offsetM = t.StopOff + 35f, held = false, holdSeconds = 20f, dir = "U" });
                    sigs.Add(new NetSignalSpec { id = "SC-P" + t.Pf + "-START-D", edge = "r~" + eC, offsetM = len - t.StopOff + 35f, held = false, holdSeconds = 20f, dir = "D" });
                }
                net.nodes.AddRange(nodes); net.edges.AddRange(edges); net.signals.AddRange(sigs); net.stations.AddRange(sts); lim.extraEdges.AddRange(extra);
                GD.Print("Secunderabad Platforms 7-10 added: " + edges.Count + " tracks");
            }
            catch (System.Exception ex) { GD.PrintErr("Platforms 7-10 not added: " + ex.Message); }
        }

        // ---------------------------------------------------------------- crossovers (copies of the Secunderabad ladder helpers in Scenario.cs)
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

        static TNode NodeNear(TrackGraph graph, string prefix, float targetZ)
        {
            TNode best = null; float bestDist = float.MaxValue;
            foreach (var n in graph.Nodes.Values)
            {
                if (n == null || n.Outs == null || n.Outs.Count < 1 || n.Outs[0] == null || n.Outs[0].Turnout || n.Outs[0].Crossover) continue;
                if (!n.Id.StartsWith(prefix, System.StringComparison.Ordinal) || n.Pos.Z > -1500f || n.Pos.Z < -2200f) continue;
                float d = Mathf.Abs(n.Pos.Z - targetZ);
                if (d < bestDist) { best = n; bestDist = d; }
            }
            return best;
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
                GD.Print("Secunderabad station ladder: " + id + " (" + Mathf.RoundToInt(from.Pos.DistanceTo(to.Pos)) + " m); default MAIN retained");
                return true;
            }
            catch (System.Exception ex) { GD.PrintErr("Secunderabad crossover " + id + " not added: " + ex.Message); return false; }
        }

        // Platforms 1 and 2 (the Down and Up mains) reach every new track just before its platform starts.
        public static void AddCrossovers(NetworkSpec net)
        {
            try
            {
                if (net == null || net.nodes == null || net.edges == null || net.signals == null) return;
                if (!net.edges.Exists(e => e.id == "sc_yard_e")) return;
                string[] p1From = { "U~r~D~d0@2030", "U~r~D~d0@2000", "U~r~D900", "U~r~D~d0@2030" };
                var g = TrackGraph.Build(net);
                TNode p2a = NodeNear(g, "U~u17@", -2030f), p2b = NodeNear(g, "U~u17@", -1900f);
                string[] p2From = { p2a != null ? p2a.Id : null, p2a != null ? p2a.Id : null, p2b != null ? p2b.Id : null, p2b != null ? p2b.Id : null };
                for (int i = 0; i < Tracks.Length; i++)
                {
                    string to = NJ1(Tracks[i]); int pf = Tracks[i].Pf;
                    Crossover(net, p1From[i], to, "xo_SC_yard_p1_p" + pf);
                    if (p2From[i] != null) Crossover(net, p2From[i], to, "xo_SC_yard_p2_p" + pf);
                    else GD.PrintErr("Secunderabad Platform 2 to P" + pf + " crossover not added: Up-main throat node missing");
                }
            }
            catch (System.Exception ex) { GD.PrintErr("Platforms 7-10 crossovers stopped safely: " + ex.Message); }
        }
    }
}
