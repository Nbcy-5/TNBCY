using Godot;
using System.Collections.Generic;

namespace TNBCY
{
    // v5.39: one more computer-driven train (every timetable service except the player's train and the first AI train).
    public class ExtraAiSpec
    {
        public ConsistSpec Consist; public string Edge = "", Name = ""; public float OffsetM, DepartAfterS = 60f; public TrainOption Option;
    }

    // Game rules on top of the track graph: time scale, switches, signal aspects, station stops, the AI trains.
    public class Scenario
    {
        public readonly NetworkSpec Net; public readonly TrackGraph Graph; public readonly Train Train;
        public readonly AiDriver Ai;
        public readonly List<AiDriver> Extras = new List<AiDriver>();      // v5.39: the other timetable services, all driven by the computer
        public readonly List<Train> ActiveTrains = new List<Train>();      // every train that is still in the game
        public readonly List<Diamond> Diamonds = new List<Diamond>();      // v5.79: every diamond crossing, each with its crossing lock
        public float SimTime, TimeScale = 1f; public bool Ended; public string EndMessage = "";
        public System.Action<string, string> OnEvent;   // (message, "ok" | "bad")
        readonly HashSet<string> served = new HashSet<string>();

        public Scenario(NetworkSpec net, ConsistSpec consist, ConsistSpec aiConsist = null, List<ExtraAiSpec> extras = null)
        {
            Net = net;
            // v5.29: expand the route's "limits" (stations, loops, halts) into reverse-direction track, crossovers and signals. A fault here must never stop the game.
            try { LimitBuilder.Expand(net); } catch (System.Exception ex) { GD.PrintErr("Limits not applied: " + ex.Message); }
            try { AddYardLinks(net); } catch (System.Exception ex) { GD.PrintErr("Yard link not added: " + ex.Message); }
            try { AddYardLadders(net); } catch (System.Exception ex) { GD.PrintErr("Yard ladders not added: " + ex.Message); }
            // v5.79: find every diamond crossing and put a guard signal in front of the crossed tracks. A fault here only leaves the lock out.
            List<DiamondRef> diamondRefs = null;
            try { diamondRefs = AddDiamondSignals(net); } catch (System.Exception ex) { GD.PrintErr("Diamond signals not added: " + ex.Message); }
            Graph = TrackGraph.Build(net);
            try { ResolveDiamonds(diamondRefs); } catch (System.Exception ex) { GD.PrintErr("Diamond crossings not locked: " + ex.Message); }
            // v64: a train always starts ON its platform. If the route's start point is not at the platform of the non-stopping start station
            // on that edge (e.g. the platform was moved), the start is snapped to that platform's stop mark.
            float startOff = PlatformStart(net.start.edge, net.start.offsetM);
            float aiOff = net.ai != null ? PlatformStart(net.ai.edge, net.ai.offsetM) : 0f;
            Train = new Train(consist, StartEdge(net.start.edge), startOff);
            TimeScale = Mathf.Max(0.1f, net.timeScale);
            if (net.ai != null && net.ai.enabled && HasEdge(net.ai.edge))
                Ai = new AiDriver(new Train(aiConsist ?? consist, StartEdge(net.ai.edge), aiOff), Graph, net.ai.departAfterS, net.defaultLimitKmh);
            if (Ai != null) Ai.T.NoCrossover = true;
            // v5.59: no two trains may start on top of each other (two Secunderabad services were both snapped to the Platform 1 mark on d0).
            // A later train that would overlap a train already placed on the same track is moved back behind it, with a gap.
            ActiveTrains.Add(Train);
            // v5.63: a train that starts on a reverse-direction platform track has already left the stop marks behind its front: they are not "passed" later.
            if (Train.FrontSeg.Edge.Virtual)
                foreach (var ps in Graph.Stations) if (ps.Stop && ps.Edge == Train.FrontSeg.Edge && ps.Offset < startOff - 1f) ps.Done = true;
            bool aiMoved = false;
            if (Ai != null) { float aiBefore = Ai.T.Odo; KeepClear(Ai.T); aiMoved = Mathf.Abs(Ai.T.Odo - aiBefore) > .5f; }
            // Long trains start further along the platform: move the start platforms to where the fronts really are.
            foreach (var st in Graph.Stations)
            {
                if (st.Stop) continue;
                if (st.Edge == Train.FrontSeg.Edge && Mathf.Abs(st.Offset - startOff) < 20f) st.Offset = Train.Odo;
                if (Ai != null && !aiMoved && st.Edge == Ai.T.FrontSeg.Edge && Mathf.Abs(st.Offset - aiOff) < 20f) st.Offset = Ai.T.Odo;
            }

            // v5.39: every train in the game, so the computer-driven trains can keep clear of each other
            if (Ai != null) { ActiveTrains.Add(Ai.T); Ai.Others = ActiveTrains; }
            if (extras != null)
                foreach (var spec in extras)
                {
                    try
                    {
                        TEdge xe;
                        if (spec == null || spec.Consist == null || !Graph.ById.TryGetValue(spec.Edge, out xe)) continue;
                        float xo = PlatformStart(spec.Edge, spec.OffsetM);
                        var xt = new Train(spec.Consist, xe, xo);
                        xt.NoCrossover = true;
                        float xBefore = xt.Odo; KeepClear(xt); bool xMoved = Mathf.Abs(xt.Odo - xBefore) > .5f;
                        var drv = new AiDriver(xt, Graph, spec.DepartAfterS, net.defaultLimitKmh) { Name = spec.Name, Option = spec.Option, Legacy = false, Others = ActiveTrains };
                        foreach (var st in Graph.Stations)
                        {
                            if (st.Edge != xe) continue;
                            if (!st.Stop) { if (!xMoved && Mathf.Abs(st.Offset - xo) < 20f) st.Offset = xt.Odo; }
                            else if (Mathf.Abs(st.Offset - xt.Odo) < 30f) drv.Served.Add(st);      // the platform it starts on: no stop there
                            else if (xe.Virtual && st.Offset < xo - 1f) drv.Served.Add(st);       // v5.63: stop marks behind a train that starts on a reverse-direction track
                        }
                        Extras.Add(drv); ActiveTrains.Add(xt);
                    }
                    catch (System.Exception ex) { GD.PrintErr("Extra AI train not added: " + ex.Message); }
                }
        }

        // v5.63: a start point may be on a hidden reverse-direction track ("r~" + the platform track's id), so a service can start southbound from any Secunderabad platform.
        bool HasEdge(string id) { return !string.IsNullOrEmpty(id) && Graph.ById.ContainsKey(id); }

        TEdge StartEdge(string id)
        {
            TEdge e;
            if (Graph.ById.TryGetValue(id, out e)) return e;
            if (id.StartsWith("r~") && Graph.ById.TryGetValue(id.Substring(2), out e)) return e;      // limits were not applied: use the real track instead
            return Graph.Edges[id];
        }

        // v5.68: the platform tracks' reverse twins converge at D~r~U900.
        // Continue from there to the Down main with a REAL, drawn S-curve (not a hidden 4.5 m virtual edge).
        // The join is 120 m into d1, giving both ends a proper parallel-track tangent and a visible merge/frog.
        static List<List<float>> YardTrackSamples(TEdge edge, float from, float to, float maxStep = 10f)
        {
            int steps = Mathf.Max(2, Mathf.CeilToInt(Mathf.Abs(to - from) / maxStep));
            var points = new List<List<float>>();
            for (int i = 1; i < steps; i++)
            {
                Vector3 p = edge.PosAt(Mathf.Lerp(from, to, i / (float)steps));
                points.Add(new List<float> { p.X, p.Z });
            }
            return points;
        }

        static List<List<float>> YardCrossoverSpline(Vector3 from, Vector3 to, Vector3 fromDir, Vector3 toDir)
        {
            int steps = 20;
            float chord = from.DistanceTo(to);
            Vector3 m0 = fromDir.Normalized() * chord, m1 = toDir.Normalized() * chord;
            var points = new List<List<float>>();
            for (int i = 1; i < steps; i++)
            {
                float u = i / (float)steps, u2 = u * u, u3 = u2 * u;
                Vector3 p = from * (2f * u3 - 3f * u2 + 1f)
                    + m0 * (u3 - 2f * u2 + u)
                    + to * (-2f * u3 + 3f * u2)
                    + m1 * (u3 - u2);
                points.Add(new List<float> { p.X, p.Z });
            }
            return points;
        }

        static void AddYardLinks(NetworkSpec net)
        {
            if (net == null || net.nodes == null || net.edges == null || net.signals == null) return;
            const string id = "xo_SC_yard_south";
            if (net.edges.Exists(e => e.id == id)) return;

            var graph = TrackGraph.Build(net);
            TEdge down, yardReverse;
            EdgeSpec downSpec = net.edges.Find(e => e.id == "d1");
            NodeSpec fromNode = net.nodes.Find(n => n.id == "D~r~U900");
            if (downSpec == null || fromNode == null || !graph.ById.TryGetValue("d1", out down)
                || !graph.ById.TryGetValue("r~sc_yard_entry", out yardReverse))
            {
                GD.PrintErr("Secunderabad Down crossover not added: required platform/Down track is missing");
                return;
            }
            if (yardReverse.To == null || yardReverse.To.Id != fromNode.id || down.Length < 240f)
            {
                GD.PrintErr("Secunderabad Down crossover not added: junction geometry is not safe");
                return;
            }

            const float joinOffset = 120f;
            const string joinNodeId = "SC_DOWN_XO_JOIN";
            const string tailId = "d1_sc_yard_tail";
            if (net.nodes.Exists(n => n.id == joinNodeId) || net.edges.Exists(e => e.id == tailId)) return;

            string oldDownTo = downSpec.toNode;
            Vector3 join = down.PosAt(joinOffset);
            net.nodes.Add(new NodeSpec { id = joinNodeId, x = join.X, z = join.Z, type = "plain" });

            // Split d1 without changing its route geometry; remap any signals/stops beyond the new point.
            float oldBaseStart = downSpec.baseStart;
            string oldBaseId = string.IsNullOrEmpty(downSpec.baseId) ? downSpec.id : downSpec.baseId;
            var prefixVia = YardTrackSamples(down, 0f, joinOffset);
            var tailVia = YardTrackSamples(down, joinOffset, down.Length);
            downSpec.toNode = joinNodeId;
            downSpec.via = prefixVia;

            var tail = new EdgeSpec
            {
                id = tailId, fromNode = joinNodeId, toNode = oldDownTo, turnout = downSpec.turnout,
                via = tailVia, gradientPermil = downSpec.gradientPermil, curveRadiusM = downSpec.curveRadiusM,
                speedLimitKmh = downSpec.speedLimitKmh, baseId = oldBaseId, baseStart = oldBaseStart + joinOffset,
                dir = string.IsNullOrEmpty(downSpec.dir) ? "D" : downSpec.dir
            };
            net.edges.Add(tail);

            foreach (var sg in net.signals) if (sg.edge == "d1" && sg.offsetM > joinOffset) { sg.edge = tailId; sg.offsetM -= joinOffset; }
            foreach (var st in net.stations) if (st.edge == "d1" && st.offsetM > joinOffset) { st.edge = tailId; st.offsetM -= joinOffset; }
            if (net.start != null && net.start.edge == "d1" && net.start.offsetM > joinOffset) { net.start.edge = tailId; net.start.offsetM -= joinOffset; }
            if (net.ai != null && net.ai.edge == "d1" && net.ai.offsetM > joinOffset) { net.ai.edge = tailId; net.ai.offsetM -= joinOffset; }

            Vector3 start = graph.Nodes[fromNode.id].Pos;
            Vector3 startDir = yardReverse.DirAt(yardReverse.Length);
            Vector3 endDir = down.DirAt(joinOffset);
            net.edges.Add(new EdgeSpec
            {
                id = id, fromNode = fromNode.id, toNode = joinNodeId, turnout = "R",
                via = YardCrossoverSpline(start, join, startDir, endDir),
                gradientPermil = 0f, curveRadiusM = 800f, speedLimitKmh = 25f,
                crossover = true, dir = "D", baseId = id, baseStart = 0f
            });

            if (!net.signals.Exists(s => s.id == "SC-YARD-DOWN-ENTRY"))
                net.signals.Add(new NetSignalSpec { id = "SC-YARD-DOWN-ENTRY", edge = "r~sc_yard_entry", offsetM = Mathf.Max(5f, yardReverse.Length - 45f), held = false, holdSeconds = 20f, dir = "D", guard = true });
            if (!net.signals.Exists(s => s.id == "SC-YARD-DOWN-EXIT"))
                net.signals.Add(new NetSignalSpec { id = "SC-YARD-DOWN-EXIT", edge = tailId, offsetM = 20f, held = false, holdSeconds = 20f, dir = "D", guard = true });

            GD.Print("Secunderabad: removed hidden shortcut; real " + Mathf.RoundToInt(start.DistanceTo(join)) + " m Down crossover joins d1");
        }

        // v5.70: complete the six-platform Secunderabad throat ladder. All new legs are outside the platform limits.
        // Existing through edges stay first in each node's Outs list, so every switch defaults to MAIN.
        // v5.70: find a throat node while preserving the first outgoing edge as MAIN.
        // A node may already have another crossover route; extra ladder legs are added after MAIN.
        static TNode YardNodeNear(TrackGraph graph, string prefix, float targetZ)
        {
            TNode best = null; float bestDist = float.MaxValue;
            foreach (var n in graph.Nodes.Values)
            {
                if (n == null || n.Outs == null || n.Outs.Count < 1) continue;
                if (n.Outs[0] == null || n.Outs[0].Turnout || n.Outs[0].Crossover) continue;
                if (!n.Id.StartsWith(prefix, System.StringComparison.Ordinal)) continue;
                if (n.Pos.Z > -1500f || n.Pos.Z < -2200f) continue;
                float d = Mathf.Abs(n.Pos.Z - targetZ);
                if (d < bestDist) { best = n; bestDist = d; }
            }
            return best;
        }

        // Put each crossover's guard signal on the incoming approach, not on the crossing rails.
        static void AddYardApproachSignal(NetworkSpec net, TrackGraph graph, TNode node, char dir, string id)
        {
            TEdge approach = null;
            foreach (var e in graph.AllEdges)
            {
                if (e == null || e.To != node || e.Dir != dir || e.Turnout || e.Crossover || e.Length < 18f) continue;
                if (approach == null || e.Length > approach.Length) approach = e;
            }
            if (approach == null)
            {
                GD.PrintErr("Secunderabad signal " + id + " not added: no clear incoming approach edge");
                return;
            }

            float setback = Mathf.Min(45f, Mathf.Max(8f, approach.Length * .15f));
            bool placed = false;
            for (int attempt = 0; attempt < 7; attempt++)
            {
                float off = approach.Length - setback - attempt * 24f;
                if (off < 1f) break;
                bool crowded = false;
                foreach (var old in net.signals)
                    if (old.edge == approach.Id && Mathf.Abs(old.offsetM - off) < 28f) { crowded = true; break; }
                if (crowded) continue;
                net.signals.Add(new NetSignalSpec { id = id, edge = approach.Id, offsetM = off, held = false, holdSeconds = 20f, dir = dir.ToString(), guard = true });
                placed = true;
                break;
            }
            if (!placed) GD.PrintErr("Secunderabad signal " + id + " not added: approach has no free signal spacing");
        }

        static bool AddYardCrossover(NetworkSpec net, string fromId, string toId, string id)
        {
            try
            {
                string twinId = "r~" + id;
                if (net.edges.Exists(e => e.id == id) || net.edges.Exists(e => e.id == twinId)) return true;
                var graph = TrackGraph.Build(net);
                TNode from, to;
                if (!graph.Nodes.TryGetValue(fromId, out from) || !graph.Nodes.TryGetValue(toId, out to))
                    throw new System.Exception("required throat node is missing (" + fromId + " -> " + toId + ")");
                if (from.Outs.Count < 1 || to.Outs.Count < 1 || from.Outs[0].Turnout || from.Outs[0].Crossover || to.Outs[0].Turnout || to.Outs[0].Crossover)
                    throw new System.Exception("junction has no MAIN through track (" + fromId + " -> " + toId + ")");
                TEdge fromMain = from.Outs[0], toMain = to.Outs[0];
                if (fromMain.Twin == null || toMain.Twin == null)
                    throw new System.Exception("two-way track twin is missing (" + fromId + " -> " + toId + ")");
                if (to.Pos.Z <= from.Pos.Z + 20f)
                    throw new System.Exception("crossover does not progress toward the station (" + fromId + " -> " + toId + ")");
                Vector3 fromDir = fromMain.DirAt(0f), toDir = toMain.DirAt(0f);
                if (fromDir.Dot(toDir) < 0.35f)
                    throw new System.Exception("throat tracks do not share a compatible running direction (" + id + ")");
                TNode fromMirror = fromMain.Twin.To, toMirror = toMain.Twin.To;
                if (fromMirror == null || toMirror == null)
                    throw new System.Exception("reverse junction node is missing (" + id + ")");
                var via = YardCrossoverSpline(from.Pos, to.Pos, fromDir, toDir);
                var edge = new EdgeSpec
                {
                    id = id, fromNode = fromId, toNode = toId, turnout = "R", via = via,
                    gradientPermil = 0f, curveRadiusM = 800f, speedLimitKmh = 25f,
                    crossover = true, dir = "U", baseId = id, baseStart = 0f
                };
                var reverseVia = new List<List<float>>();
                for (int i = via.Count - 1; i >= 0; i--) reverseVia.Add(new List<float>(via[i]));
                // At a physical merge the reverse edge joins the existing track: the forward merge-end
                // frog already serves it, so do not invent a second reverse start frog there.
                bool reverseNeedsStartFrog = true;
                foreach (var incoming in graph.AllEdges)
                    if (incoming.To == to && !incoming.Turnout && incoming != toMain) { reverseNeedsStartFrog = false; break; }
                var reverse = new EdgeSpec
                {
                    id = twinId, fromNode = toMirror.Id, toNode = fromMirror.Id,
                    turnout = reverseNeedsStartFrog ? "R" : "", via = reverseVia,
                    gradientPermil = 0f, curveRadiusM = 800f, speedLimitKmh = 25f,
                    virt = true, crossover = true, twinOf = id, dir = "D", baseId = twinId, baseStart = 0f
                };
                net.edges.Add(edge);
                net.edges.Add(reverse);
                AddYardApproachSignal(net, graph, from, fromMain.Dir, id + "-U");
                AddYardApproachSignal(net, graph, toMirror, toMain.Twin.Dir, id + "-D");
                float chord = from.Pos.DistanceTo(to.Pos);
                GD.Print("Secunderabad station ladder: " + id + " (" + Mathf.RoundToInt(chord) + " m); default MAIN retained");
                return true;
            }
            catch (System.Exception ex) { GD.PrintErr("Secunderabad crossover " + id + " not added: " + ex.Message); return false; }
        }

        static void AddYardLadders(NetworkSpec net)
        {
            if (net == null || net.nodes == null || net.edges == null || net.signals == null) return;
            try
            {
                // P1 reaches P3, P4 and the P5/P6 throat; reverse twins provide the return moves.
                AddYardCrossover(net, "U~r~D~d0@2030", "SC_YARD_A_J1700", "xo_SC_yard_p1_p3");
                AddYardCrossover(net, "U~r~D~d0@2000", "SC_YARD_B_J1600", "xo_SC_yard_p1_p4");
                AddYardCrossover(net, "U~r~D900", "SC_YARD_C_J1300", "xo_SC_yard_p1_p5_p6");

                // P2 -> P1 (Down main through the Platform 1 track), plus a separate P2 -> P4 route.
                var g = TrackGraph.Build(net);
                TNode p2ToP1 = YardNodeNear(g, "U~u17@", -2030f);
                if (p2ToP1 != null)
                    AddYardCrossover(net, "U~r~D900", p2ToP1.Id, "xo_SC_yard_p2_p1");
                else GD.PrintErr("Secunderabad P2-to-P1 crossover not added: Up-main throat node missing");

                g = TrackGraph.Build(net);
                TNode p2ToP4 = YardNodeNear(g, "U~u17@", -1900f);
                if (p2ToP4 != null) AddYardCrossover(net, p2ToP4.Id, "SC_YARD_B_J1400", "xo_SC_yard_p2_p4");
                else GD.PrintErr("Secunderabad Platform 2 to P4 crossover not added: Up-main throat node missing");

                // v5.74: Platform 2 also reaches P5 (Track C, at its throat) and P6 (Track D, at its first node), from the same Up-main node as P2-P4,
                // just before the platforms start. Each is a separate guarded crossover; every switch still defaults to MAIN.
                g = TrackGraph.Build(net);
                TNode p2ToP56 = YardNodeNear(g, "U~u17@", -1900f);
                if (p2ToP56 != null)
                {
                    AddYardCrossover(net, p2ToP56.Id, "SC_YARD_C_J1300", "xo_SC_yard_p2_p5");
                    AddYardCrossover(net, p2ToP56.Id, "SCY_D", "xo_SC_yard_p2_p6");
                }
                else GD.PrintErr("Secunderabad Platform 2 to P5/P6 crossovers not added: Up-main throat node missing");

                // Platform 3 directly reaches P4 and the shared P5/P6 ladder; P4 also connects to P5/P6.
                AddYardCrossover(net, "SC_YARD_A_J1700", "SC_YARD_B_J1400", "xo_SC_yard_p3_p4");
                AddYardCrossover(net, "SC_YARD_A_J1700", "SC_YARD_C_J1300", "xo_SC_yard_p3_p5_p6");
                AddYardCrossover(net, "SC_YARD_B_J1600", "SC_YARD_C_J1300", "xo_SC_yard_p4_p5_p6");
            }
            catch (System.Exception ex) { GD.PrintErr("Secunderabad throat ladder setup stopped safely: " + ex.Message); }
        }

        // v5.79: find every diamond crossing and put one guard signal in front of the first diamond on each crossed track (each real track and its hidden reverse twin).
        // A crossover already has guard signals at its points, so only the tracks that cross it get new ones. Returns the diamonds by track id.
        static List<DiamondRef> AddDiamondSignals(NetworkSpec net)
        {
            var refs = new List<DiamondRef>();
            if (net == null || net.edges == null || net.signals == null) return refs;
            var g = TrackGraph.Build(net);
            var found = DiamondFinder.Find(g);
            foreach (var d in found) refs.Add(new DiamondRef { A = d.A.Id, B = d.B.Id, AOff = d.AOff, BOff = d.BOff });
            var first = new Dictionary<TEdge, float>();       // edge -> distance to the first diamond along that edge's direction of travel
            foreach (var d in found)
                for (int gi = 0; gi < 2; gi++)
                {
                    TEdge te = d.EdgeOf(gi); float doff = d.OffOf(gi);
                    if (te.Crossover) continue;
                    float prev;
                    if (!first.TryGetValue(te, out prev) || doff < prev) first[te] = doff;
                    if (te.Twin != null)
                    {
                        float tw = te.Length - doff;
                        if (!first.TryGetValue(te.Twin, out prev) || tw < prev) first[te.Twin] = tw;
                    }
                }
            int added = 0;
            foreach (var kv in first)
            {
                TEdge se = kv.Key;
                if (se.Length < 12f) continue;
                string sid = "DX-" + se.Id;
                if (net.signals.Exists(s => s.id == sid)) continue;
                float start = Mathf.Min(Mathf.Max(5f, kv.Value - Diamond.Zone - 250f), se.Length - 2f);
                bool placed = false;
                for (int attempt = 0; attempt < 6 && !placed; attempt++)
                {
                    float o = start - attempt * 25f;
                    if (o < 1f) break;
                    bool crowded = false;
                    foreach (var other in net.signals)
                        if (other.edge == se.Id && Mathf.Abs(other.offsetM - o) < 20f) { crowded = true; break; }
                    if (crowded) continue;
                    net.signals.Add(new NetSignalSpec { id = sid, edge = se.Id, offsetM = o, held = false, holdSeconds = 20f, dir = se.Dir.ToString(), guard = true });
                    placed = true; added++;
                }
            }
            GD.Print("Diamond crossings: " + found.Count + ", guard signals added: " + added);
            return refs;
        }

        // Look the diamonds up again in the final track graph.
        void ResolveDiamonds(List<DiamondRef> refs)
        {
            if (refs == null) return;
            foreach (var r in refs)
            {
                TEdge ea, eb;
                if (!Graph.Edges.TryGetValue(r.A, out ea) || !Graph.Edges.TryGetValue(r.B, out eb)) continue;
                Diamonds.Add(new Diamond { A = ea, AOff = r.AOff, B = eb, BOff = r.BOff });
            }
        }

        // v5.59: a train never starts on top of another one. If t overlaps a train that is already placed on the same edge, t is moved back so that
        // its front stands 45 m behind the other train's rear; when there is no room behind, it is moved ahead of the other train instead.
        void KeepClear(Train t)
        {
            const float gap = 45f;
            var edge = t.FrontSeg.Edge;
            for (int pass = 0; pass < 4; pass++)
            {
                bool moved = false;
                foreach (var o in ActiveTrains)
                {
                    if (o == null || o == t || o.FrontSeg.Edge != edge) continue;
                    float oF = o.Odo - o.FrontSeg.StartOdo, oR = oF - o.Length;     // the other train: front and rear on this edge
                    float tF = t.Odo - t.FrontSeg.StartOdo, tR = tF - t.Length;     // this train
                    if (tF < oR - gap || tR > oF + gap) continue;                   // already clear of it
                    float behind = oR - gap;                                        // where the front would stand just behind the other train
                    if (behind - t.Length >= 2f) t.Odo = t.FrontSeg.StartOdo + behind;
                    else
                    {
                        float ahead = oF + gap + t.Length;                          // no room behind: stand ahead of it, if the edge is long enough
                        if (ahead < edge.Length - 5f) t.Odo = t.FrontSeg.StartOdo + ahead;
                    }
                    moved = true;
                }
                if (!moved) break;
            }
        }

        // Stop mark of the non-stopping (start) station on this edge that lies within one platform length of the given offset; the offset itself when there is none.
        float PlatformStart(string edgeId, float off)
        {
            float best = off, bd = 700f;
            foreach (var st in Graph.Stations)
            {
                if (st.Stop || st.Edge.Id != edgeId) continue;
                float d = Mathf.Abs(st.Offset - off);
                if (d < bd) { bd = d; best = st.Offset; }
            }
            return best;
        }
        public List<string> ServedNames() { return new List<string>(served); }
        public void SetServed(IEnumerable<string> names) { served.Clear(); foreach (var n in names) served.Add(n); }
        public Train AiTrain { get { return Ai == null ? null : Ai.T; } }
        // the extra AI trains that are still in the game
        public IEnumerable<Train> ExtraTrains { get { foreach (var x in Extras) if (!x.Retired) yield return x.T; } }
        public float LimitKmh(TEdge e) { return e.LimitKmh > 0f ? e.LimitKmh : Net.defaultLimitKmh; }
        void Emit(string m, bool good) { if (OnEvent != null) OnEvent(m, good ? "ok" : "bad"); }
        public float ElapsedReal { get { return SimTime / TimeScale; } }

        public string ClockText()
        {
            int h = 9, m = 0;
            if (!string.IsNullOrEmpty(Net.clockStart) && Net.clockStart.Length >= 5)
            { int.TryParse(Net.clockStart.Substring(0, 2), out h); int.TryParse(Net.clockStart.Substring(3, 2), out m); }
            int t = (int)SimTime + h * 3600 + m * 60;
            return (t / 3600 % 24).ToString("00") + ":" + (t / 60 % 60).ToString("00") + ":" + (t % 60).ToString("00");
        }

        public void Update(float dt)
        {
            if (Ended) return;
            float remain = dt * TimeScale;
            while (remain > 0f && !Ended) { float h = Mathf.Min(0.05f, remain); remain -= h; Step(h); }
        }

        void Step(float h)
        {
            SimTime += h;
            Train.Update(h);
            if (Ai != null) Ai.Update(h, SimTime);
            if (Ai != null) Ai.T.Update(h);
            for (int i = 0; i < Extras.Count; i++)
            {
                var x = Extras[i];
                if (x.Retired) continue;
                x.Update(h, SimTime);
                if (x.Retired) { ActiveTrains.Remove(x.T); continue; }
                x.T.Update(h);
            }
            UpdateSignals(h); UpdateStations();
            if (!Ended && Train.Finished) End();
        }

        bool Near(Train t, TSignal s)
        {
            if (t == null || t.FrontSeg.Edge != s.Edge) return false;
            float ahead = s.Offset - t.FrontOffset; return ahead < 400f && ahead > 0f;
        }

        bool NearExtras(TSignal s)
        {
            foreach (var x in Extras) if (!x.Retired && Near(x.T, s)) return true;
            return false;
        }

        void UpdateSignals(float dt)
        {
            float off = Train.FrontOffset;
            // v5.79: refresh the crossing lock of every diamond before the guard signals are decided
            if (Diamonds.Count > 0)
            {
                try { var all = new List<Train>(AllTrains()); foreach (var dm in Diamonds) dm.Update(all); }
                catch (System.Exception) { }
            }
            foreach (var s in Graph.Signals)
            {
                if (s.Guard) { try { s.Blocked = GuardBlocked(s); } catch (System.Exception) { s.Blocked = false; } }
                if (s.Held && s.Red && !s.Started && (Near(Train, s) || Near(AiTrain, s) || NearExtras(s))) s.Started = true;
                if (s.Started && s.Red)
                {
                    s.Timer += dt;
                    if (s.Timer >= s.HoldSeconds) { s.Red = false; if (Near(Train, s) || Train.FrontSeg.Edge == s.Edge) Emit("Signal " + s.Id + " cleared", true); }
                }
                if (!s.Passed && Train.FrontSeg.Edge == s.Edge && off >= s.Offset)
                {
                    s.Passed = true;
                    if (s.Stop) Emit("SIGNAL PASSED AT DANGER (" + s.Id + ")", false);
                }
            }
            Graph.UpdateAspects();
        }

        void MarkServed(string name)
        {
            served.Add(name);
            foreach (var st in Graph.Stations) if (st.Name == name && st.Edge.From.Id[0] == Train.FrontSeg.Edge.From.Id[0]) st.Done = true;
        }

        void UpdateStations()
        {
            float off = Train.FrontOffset;
            foreach (var st in Graph.Stations)
            {
                if (st.Done || Train.FrontSeg.Edge != st.Edge) continue;
                float d = st.Offset - off;
                if (!st.Stop) { if (d < -40f) st.Done = true; continue; }
                if (d <= 80f && d >= -40f && Train.Speed < 0.3f)
                {
                    float ad = Mathf.Abs(d);
                    MarkServed(st.Name); st.Done = true;
                    Emit("Stopped at " + st.Name + (ad <= 6f ? "" : " (" + Mathf.RoundToInt(ad) + " m from the mark)"), true);
                    if (st.Edge.To.Outs.Count == 0 && st.Edge.To.Type != "buffer") { Complete("Route complete"); return; }
                }
                else if (d < -40f)
                {
                    st.Done = true;
                    if (!served.Contains(st.Name)) Emit("Passed " + st.Name + " without stopping", false);
                }
            }
        }

        void Complete(string msg)
        {
            Ended = true; int el = (int)SimTime;
            EndMessage = msg + "\nTrip time " + (el / 60) + ":" + (el % 60).ToString("00");
        }

        void End()
        {
            if (Train.EndKind == 2) { Ended = true; EndMessage = "Ran into the buffer stop!"; }
            else if (Train.EndSpeed > 3f) { Ended = true; EndMessage = "Overran the end of the line"; }
            else Complete("Route complete");
        }

        // ---- switches ----
        public TNode NextSwitch(out float dist)
        {
            dist = 0f; var e = Train.FrontSeg.Edge; float acc = -Train.FrontOffset;
            for (int hop = 0; hop < 8 && e != null; hop++)
            {
                acc += e.Length; var n = e.To;
                if (n.IsSwitch) { dist = acc; return n; }
                e = n.Outs.Count > 0 ? n.Outs[n.Sel] : null;
            }
            return null;
        }
        // ---- track occupancy (v5.29): an edge and its hidden twin are the same rails, so a train on either one occupies both ----
        IEnumerable<Train> AllTrains()
        {
            yield return Train;
            if (Ai != null) yield return Ai.T;
            foreach (var x in Extras) if (!x.Retired) yield return x.T;
        }

        public bool EdgeOccupied(TEdge e)
        {
            foreach (var t in AllTrains()) if (t.OnEdge(e) || (e.Twin != null && t.OnEdge(e.Twin))) return true;
            return false;
        }

        // True when a train is on the rails of e running the OTHER way (on its twin).
        bool OpposingOn(TEdge e)
        {
            if (e.Twin == null) return false;
            foreach (var t in AllTrains()) if (t.OnEdge(e.Twin)) return true;
            return false;
        }

        // Any train on the track from o onwards (about 900 m, along the way the switches are set)?
        bool TrackAheadBusy(TEdge o)
        {
            var e = o; float acc = 0f;
            for (int hop = 0; hop < 6 && e != null && acc < 900f; hop++)
            {
                if (EdgeOccupied(e)) return true;
                acc += e.Length; var n = e.To; e = n.Outs.Count > 0 ? n.Outs[n.Sel] : null;
            }
            return false;
        }

        // v5.79: true when a diamond on edge e (acc = distance from the signal to the start of e) is claimed by a train on the other track.
        bool DiamondBlocked(TEdge e, float acc)
        {
            foreach (var d in Diamonds)
            {
                float off; int g = d.GroupOf(e, out off);
                if (g < 0) continue;
                float ahead = acc + off;                           // metres from the signal to the crossing
                if (ahead < -Diamond.Zone || ahead > 400f) continue;
                if (d.Blocked[g]) return true;
            }
            return false;
        }

        // A guard (limit / crossover / diamond) signal is held red while a train runs towards it on the rails ahead: opposing trains never meet head-on inside a limit,
        // and (v5.79) no train enters a diamond crossing that a train of the other track is using or has claimed.
        bool GuardBlocked(TSignal s)
        {
            var e = s.Edge; float acc = -s.Offset;
            for (int hop = 0; hop < 5 && e != null && acc < 700f; hop++)
            {
                if (OpposingOn(e)) return true;
                if (DiamondBlocked(e, acc)) return true;
                acc += e.Length; var n = e.To; e = n.Outs.Count > 0 ? n.Outs[n.Sel] : null;
            }
            return false;
        }

        // Why switch n cannot be set to position 'to' right now (null = it can). Covers every train, and the head-on rule for crossovers.
        public string SwitchBlockReason(TNode n, int to)
        {
            try
            {
                foreach (var t in AllTrains())
                {
                    string who = t == Train ? "your train" : "the opposing train";
                    foreach (var o in n.Outs) if (t.OnEdge(o)) return who + " is on it";
                    var f = t.FrontSeg; float lead = t == Train ? 40f : 60f;
                    if (f.Edge.To == n && f.Edge.Length - t.FrontOffset < lead) return who + " is too close";
                    foreach (var seg in t.Trail) if (seg.Edge.To == n && t.OnEdge(seg.Edge)) return who + " is still passing it";
                }
                if (to >= 0 && to < n.Outs.Count && n.Outs[to].Crossover && TrackAheadBusy(n.Outs[to])) return "the track ahead is occupied";
            }
            catch (System.Exception) { }
            return null;
        }
        public bool SwitchLocked(TNode n) { return SwitchBlockReason(n, -1) != null; }

        public void ToggleSwitch()
        {
            var n = NextSwitch(out float d);
            if (n == null) { Emit("No switch ahead", false); return; }
            int to = (n.Sel + 1) % n.Outs.Count;
            string why = SwitchBlockReason(n, to);
            if (why != null) { Emit(n.Name + " is locked (" + why + ")", false); return; }
            n.Sel = to;
            Graph.UpdateAspects();
            Emit(n.Name + " set " + n.SelLabel, true);
        }
    }
}
