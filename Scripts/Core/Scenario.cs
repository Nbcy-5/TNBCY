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
        public float SimTime, TimeScale = 1f; public bool Ended; public string EndMessage = "";
        public System.Action<string, string> OnEvent;   // (message, "ok" | "bad")
        readonly HashSet<string> served = new HashSet<string>();

        public Scenario(NetworkSpec net, ConsistSpec consist, ConsistSpec aiConsist = null, List<ExtraAiSpec> extras = null)
        {
            Net = net;
            // v5.29: expand the route's "limits" (stations, loops, halts) into reverse-direction track, crossovers and signals. A fault here must never stop the game.
            try { LimitBuilder.Expand(net); } catch (System.Exception ex) { GD.PrintErr("Limits not applied: " + ex.Message); }
            try { AddYardLinks(net); } catch (System.Exception ex) { GD.PrintErr("Yard link not added: " + ex.Message); }
            Graph = TrackGraph.Build(net);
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

        // v5.63: a train that runs south out of a Secunderabad platform track ends up at the south end of the Up main's hidden reverse twin
        // (node D~r~U900), where nothing led on. This hidden link (never drawn) carries it on to the Down main, so every platform can send trains south
        // while Down trains keep to the Down main and Up trains to the Up main.
        static void AddYardLinks(NetworkSpec net)
        {
            if (net == null || net.nodes == null || net.edges == null) return;
            const string id = "xo_SC_yard_south";
            if (net.edges.Exists(e => e.id == id)) return;
            NodeSpec a = net.nodes.Find(n => n.id == "D~r~U900"), b = net.nodes.Find(n => n.id == "D900");
            if (a == null || b == null) return;
            net.edges.Add(new EdgeSpec { id = id, fromNode = a.id, toNode = b.id, virt = true, dir = "D", speedLimitKmh = 25f });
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

        // A guard (limit / crossover) signal is held red while a train runs towards it on the rails ahead: opposing trains never meet head-on inside a limit.
        bool GuardBlocked(TSignal s)
        {
            var e = s.Edge; float acc = -s.Offset;
            for (int hop = 0; hop < 5 && e != null && acc < 700f; hop++)
            {
                if (OpposingOn(e)) return true;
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
