using Godot;
using System.Collections.Generic;

namespace TNBCY
{
    // v5.92: the route checker. It only READS the track graph and the timetable (it never moves a switch, a signal or a train),
    // and every part of it is wrapped in try/catch, so a fault in the checker can never stop the game.
    //  1. every timetable train has a legal path from its start to each of its stops and to its final stop (or to the end of the line),
    //  2. a Down train stays on the Down line and an Up train on the Up line (LineRules),
    //  3. a computer-driven train is never forced onto a crossover (only the Secunderabad throat crossovers xo_SK_ are allowed, as in Train.PickNext)
    //     and no train is forced onto the other line,
    //  4. every platform at Secunderabad and Charlapalli connects to the Down main and to the Up main.
    // Which way a train may go is decided by Train.Choose, the same code the trains use, so the checker and the game cannot disagree.
    // It runs when a drive starts (see MainController.CcTick) and on request from Controller Centre > ROUTE CHECK.
    public sealed class RouteCheckItem
    {
        public int Level;                       // 0 = ok, 1 = warning, 2 = fault
        public string Group = "", Text = "";
    }

    public sealed class RouteReport
    {
        public readonly List<RouteCheckItem> Items = new List<RouteCheckItem>();
        public string Clock = "";
        public int Faults, Warnings, Passed;

        public void Add(int level, string group, string text)
        {
            Items.Add(new RouteCheckItem { Level = level, Group = group, Text = text });
            if (level >= 2) Faults++;
            else if (level == 1) Warnings++;
            else Passed++;
        }

        public string Summary()
        {
            if (Faults == 0 && Warnings == 0) return "Route check: all " + Passed + " checks passed";
            return "Route check: " + Faults + (Faults == 1 ? " fault, " : " faults, ") + Warnings + (Warnings == 1 ? " warning, " : " warnings, ") + Passed + " passed";
        }
    }

    // The moves a train can make from every edge, for one kind of driver (computer-driven or not), whatever position the switches are in.
    sealed class RouteFlow
    {
        public readonly Dictionary<TEdge, List<TEdge>> Next = new Dictionary<TEdge, List<TEdge>>();      // legal moves
        public readonly Dictionary<TEdge, List<TEdge>> Prev = new Dictionary<TEdge, List<TEdge>>();      // the same moves seen backwards
        public readonly Dictionary<TEdge, List<TEdge>> Forced = new Dictionary<TEdge, List<TEdge>>();    // moves that break a rule, taken when a train has no legal way out

        public RouteFlow(TrackGraph g, bool ai)
        {
            foreach (var e in g.AllEdges)
            {
                var legal = new List<TEdge>();
                var forced = new List<TEdge>();
                var n = e.To;
                for (int i = 0; i < n.Outs.Count; i++)
                {
                    var r = Train.Choose(n, i, e.Dir, ai);
                    bool bad = LineRules.WrongLine(r, e.Dir) || (ai && !Train.AiMayUse(r));
                    var list = bad ? forced : legal;
                    if (!list.Contains(r)) list.Add(r);
                }
                Next[e] = legal;
                Forced[e] = forced;
                foreach (var r2 in legal)
                {
                    List<TEdge> p;
                    if (!Prev.TryGetValue(r2, out p)) { p = new List<TEdge>(); Prev[r2] = p; }
                    p.Add(e);
                }
            }
        }
    }

    // Everything a train can reach from one edge (nearest first), and how each edge was reached.
    sealed class RouteSearch
    {
        public readonly Dictionary<TEdge, TEdge> From = new Dictionary<TEdge, TEdge>();
        public readonly List<TEdge> Order = new List<TEdge>();
    }

    public static class RouteChecker
    {
        public static RouteReport Last;          // the newest report, shown by the ROUTE CHECK tab

        // Runs every check. Never throws.
        public static RouteReport Run(Scenario sc, ScheduleStore store, Dispatcher disp, List<TrainOption> trains)
        {
            var rep = new RouteReport();
            if (sc == null || sc.Graph == null) { Last = rep; return rep; }
            try { rep.Clock = sc.ClockText(); } catch (System.Exception) { }
            RouteFlow ai = null, player = null;
            try { ai = new RouteFlow(sc.Graph, true); player = new RouteFlow(sc.Graph, false); }
            catch (System.Exception ex) { rep.Add(2, "Route check", "The track could not be read: " + ex.Message); Last = rep; return rep; }
            try { CheckTrains(rep, sc, store, trains, ai); }
            catch (System.Exception ex) { rep.Add(1, "Trains", "The train check stopped: " + ex.Message); }
            try { CheckPlatforms(rep, sc, disp, player); }
            catch (System.Exception ex) { rep.Add(1, "Platforms", "The platform check stopped: " + ex.Message); }
            Last = rep;
            return rep;
        }

        // Runs the checks, writes the result to the log and the Dispatcher log, and shows a short message when something is wrong.
        public static void RunAndReport(Scenario sc, ScheduleStore store, Dispatcher disp, List<TrainOption> trains, System.Action<string> toast)
        {
            var rep = Run(sc, store, disp, trains);
            GD.Print(rep.Summary());
            foreach (var it in rep.Items)
                if (it.Level > 0) GD.Print("  [" + (it.Level >= 2 ? "FAULT" : "WARN") + "] " + it.Group + ": " + it.Text);
            if (disp != null) disp.AddLog(rep.Summary() + (rep.Faults + rep.Warnings > 0 ? " (see Controller Centre > ROUTE CHECK)" : ""));
            if (rep.Faults > 0 && toast != null) toast(rep.Summary() + " - see Controller Centre > ROUTE CHECK");
        }

        // ================================================================== trains
        // Every timetable train must be able to run as a computer-driven train (any of them is one when the player drives another), so the checks use the computer-driven rules.
        static void CheckTrains(RouteReport rep, Scenario sc, ScheduleStore store, List<TrainOption> trains, RouteFlow ai)
        {
            if (trains == null) return;
            var g = sc.Graph;
            var seen = new HashSet<string>();        // forced moves already reported (several trains share the same track)
            foreach (var opt in trains)
            {
                if (opt == null || string.IsNullOrEmpty(opt.file)) continue;
                string who = opt.name + (opt.trainNumber > 0 ? " (" + opt.trainNumber + ")" : "");
                try { CheckOneTrain(rep, g, store, opt, who, ai, seen); }
                catch (System.Exception ex) { rep.Add(1, "Trains", who + ": the check stopped: " + ex.Message); }
            }
        }

        static void CheckOneTrain(RouteReport rep, TrackGraph g, ScheduleStore store, TrainOption opt, string who, RouteFlow ai, HashSet<string> seen)
        {
            TEdge start = StartEdge(g, opt.routeStartEdge);
            if (start == null) { rep.Add(2, "Trains", who + ": its start track '" + opt.routeStartEdge + "' is not in the route"); return; }
            char origin = start.Dir;
            string line = origin == 'D' ? "Down" : "Up";
            ScheduleEntry entry = store != null ? store.EntryFor(opt) : null;

            // where the train must call, in order: its timetable stops, else its final stop, else the end of the line
            var wanted = new List<string>();
            if (entry != null && entry.stops != null && entry.stops.Count > 0)
            {
                foreach (var stp in entry.stops)
                    if (!string.IsNullOrEmpty(stp.station)) wanted.Add(RailTools.BaseName(stp.station));
            }
            else if (entry != null && !string.IsNullOrEmpty(entry.finalStop)) wanted.Add(RailTools.BaseName(entry.finalStop));

            // rules 2 and 3: anywhere on its own line a computer-driven train must always have a legal way on
            ReportForced(rep, Walk(ai, start, origin), ai, who, seen);

            // rule 1: a legal path from the start to every stop, one after the other
            var crossings = new List<string>();
            TEdge cur = start;
            float curOff = opt.routeStartOffsetM;
            bool first = true, ok = true;
            foreach (var b in wanted)
            {
                bool here = first && StopOn(g, b, cur);       // the station it starts at is not a leg
                first = false;
                if (here) continue;

                var byEdge = new Dictionary<TEdge, TStation>();
                foreach (var st in g.Stations)
                    if (st.Stop && st.Edge != null && !byEdge.ContainsKey(st.Edge) && SameBase(st.Name, b)) byEdge[st.Edge] = st;
                if (byEdge.Count == 0) { rep.Add(1, "Trains", who + ": " + b + " has no stop mark on this route"); continue; }

                var sr = Walk(ai, cur, origin);
                TEdge goal = null; TStation at = null;
                foreach (var e1 in sr.Order)
                {
                    TStation hit;
                    if (!byEdge.TryGetValue(e1, out hit)) continue;
                    if (e1 == cur && hit.Offset < curOff - 30f) continue;        // its stop mark is behind the train
                    goal = e1; at = hit; break;
                }
                if (goal == null)
                {
                    bool otherLine = false;
                    foreach (var e2 in Walk(ai, cur, ' ').Order)
                        if (byEdge.ContainsKey(e2)) { otherLine = true; break; }
                    rep.Add(2, "Trains", who + ": " + (otherLine
                        ? "the only way from " + cur.Id + " to " + b + " goes onto the " + (origin == 'D' ? "Up" : "Down") + " line"
                        : "no legal path from " + cur.Id + " to " + b + " (a computer-driven train cannot get there)"));
                    ok = false;
                    break;
                }
                foreach (var pe in PathTo(sr, goal))
                    if (pe.Crossover && !crossings.Contains(pe.Id)) crossings.Add(pe.Id);
                cur = goal; curOff = at.Offset;
            }

            // no timetable stops: it must reach the end of the line in its own direction
            if (ok && wanted.Count == 0)
            {
                var sr2 = Walk(ai, start, origin);
                TEdge end = null;
                foreach (var e3 in sr2.Order)
                    if (e3.To != null && e3.To.Outs.Count == 0 && e3.Dir == origin) { end = e3; break; }
                if (end == null)
                {
                    rep.Add(2, "Trains", who + ": no legal path from " + start.Id + " to the end of the " + line + " line");
                    ok = false;
                }
                else
                {
                    foreach (var pe2 in PathTo(sr2, end))
                        if (pe2.Crossover && !crossings.Contains(pe2.Id)) crossings.Add(pe2.Id);
                }
            }

            if (ok)
            {
                string via = crossings.Count == 0 ? "no crossovers" : "crossovers " + string.Join(", ", crossings);
                string to = wanted.Count > 0 ? string.Join(", ", wanted) : "the end of the line";
                rep.Add(0, "Trains", who + ": legal " + line + " path from " + start.Id + " to " + to + " (" + via + ")");
            }
        }

        // Places on the train's own line where a computer-driven train would be forced onto a crossover or onto the other line.
        static void ReportForced(RouteReport rep, RouteSearch all, RouteFlow ai, string who, HashSet<string> seen)
        {
            foreach (var e in all.Order)
            {
                List<TEdge> forced;
                if (!ai.Forced.TryGetValue(e, out forced)) continue;
                foreach (var r in forced)
                {
                    if (!seen.Add(e.Id + ">" + r.Id)) continue;
                    string node = string.IsNullOrEmpty(e.To.Name) ? e.To.Id : e.To.Name;
                    if (LineRules.WrongLine(r, e.Dir))
                        rep.Add(2, "Lines", who + ": at " + node + " (end of " + e.Id + ") a " + (e.Dir == 'D' ? "Down" : "Up") + " train has no way on except onto the " + (e.Dir == 'D' ? "Up" : "Down") + " line (" + r.Id + ")");
                    else
                        rep.Add(2, "Crossovers", who + ": at " + node + " (end of " + e.Id + ") a computer-driven train has no way on except the crossover " + r.Id);
                }
            }
        }

        // ================================================================== platforms
        // Secunderabad and Charlapalli: each platform must be joined to the Down main and to the Up main (arriving, leaving, or both).
        // Player rules are used here (crossovers allowed), because this is about the track, not about the computer driver.
        static void CheckPlatforms(RouteReport rep, Scenario sc, Dispatcher disp, RouteFlow f)
        {
            var g = sc.Graph;
            var plats = new List<KeyValuePair<string, TEdge>>();
            var covered = new HashSet<TEdge>();
            if (disp != null && disp.Slots != null)
            {
                foreach (var s in disp.Slots)
                {
                    if (s.Edge == null || !InScope(s.Base) || covered.Contains(s.Edge)) continue;
                    covered.Add(s.Edge);
                    if (s.Edge.Twin != null) covered.Add(s.Edge.Twin);
                    plats.Add(new KeyValuePair<string, TEdge>(s.Base + " " + s.Label, s.Edge));
                }
            }
            // platforms that are not stopping places (for example Platform 1 at Secunderabad)
            foreach (var st in g.Stations)
            {
                if (st.Edge == null || covered.Contains(st.Edge) || !InScope(st.Name)) continue;
                if (st.Name.IndexOf("Platform", System.StringComparison.Ordinal) < 0) continue;
                covered.Add(st.Edge);
                if (st.Edge.Twin != null) covered.Add(st.Edge.Twin);
                plats.Add(new KeyValuePair<string, TEdge>(st.Name, st.Edge));
            }
            if (plats.Count == 0) { rep.Add(1, "Platforms", "No platforms of Secunderabad or Charlapalli were found on this route"); return; }

            foreach (var kv in plats)
            {
                var track = new List<TEdge> { kv.Value };
                if (kv.Value.Twin != null) track.Add(kv.Value.Twin);
                bool dLeave = Touches(f.Next, track, true), dArrive = Touches(f.Prev, track, true);
                bool uLeave = Touches(f.Next, track, false), uArrive = Touches(f.Prev, track, false);
                bool down = dLeave || dArrive, up = uLeave || uArrive;
                string detail = "Down main " + Way(dArrive, dLeave) + ", Up main " + Way(uArrive, uLeave);
                if (down && up) rep.Add(0, "Platforms", kv.Key + ": " + detail);
                else if (!down && !up) rep.Add(2, "Platforms", kv.Key + ": not connected to either main (" + detail + ")");
                else rep.Add(1, "Platforms", kv.Key + ": connects only to the " + (down ? "Down" : "Up") + " main (" + detail + ")");
            }
        }

        static bool InScope(string name)
        {
            if (string.IsNullOrEmpty(name)) return false;
            return name.IndexOf("Secunderabad", System.StringComparison.OrdinalIgnoreCase) >= 0 || name.IndexOf("Charlapalli", System.StringComparison.OrdinalIgnoreCase) >= 0;
        }

        static string Way(bool arrive, bool leave)
        {
            if (arrive && leave) return "in and out";
            if (arrive) return "arrivals only";
            if (leave) return "departures only";
            return "none";
        }

        // true when, following the moves in map from the platform track, an edge of the Down main (or the Up main) is reached
        static bool Touches(Dictionary<TEdge, List<TEdge>> map, List<TEdge> from, bool down)
        {
            var seen = new HashSet<TEdge>();
            var q = new Queue<TEdge>();
            foreach (var s0 in from) if (seen.Add(s0)) q.Enqueue(s0);
            while (q.Count > 0)
            {
                var e = q.Dequeue();
                if (down ? LineRules.IsDownLine(e) : LineRules.IsUpLine(e)) return true;
                List<TEdge> nx;
                if (!map.TryGetValue(e, out nx)) continue;
                foreach (var r in nx) if (seen.Add(r)) q.Enqueue(r);
            }
            return false;
        }

        // ================================================================== helpers
        // Breadth-first walk over the legal moves from edge start. A train of direction origin never goes onto the other line (origin ' ' = no such rule).
        static RouteSearch Walk(RouteFlow f, TEdge start, char origin)
        {
            var s = new RouteSearch();
            var q = new Queue<TEdge>();
            s.From[start] = null;
            q.Enqueue(start);
            while (q.Count > 0)
            {
                var e = q.Dequeue();
                s.Order.Add(e);
                List<TEdge> nx;
                if (!f.Next.TryGetValue(e, out nx)) continue;
                foreach (var r in nx)
                {
                    if (s.From.ContainsKey(r) || LineRules.WrongLine(r, origin)) continue;
                    s.From[r] = e;
                    q.Enqueue(r);
                }
            }
            return s;
        }

        static List<TEdge> PathTo(RouteSearch s, TEdge goal)
        {
            var p = new List<TEdge>();
            TEdge e = goal;
            int guard = 0;
            while (e != null && guard++ < 5000)
            {
                p.Add(e);
                TEdge prev;
                if (!s.From.TryGetValue(e, out prev)) break;
                e = prev;
            }
            p.Reverse();
            return p;
        }

        // the start track may be a hidden reverse twin ("r~" + a real edge id); when the twin does not exist the real track is used, as the game does
        static TEdge StartEdge(TrackGraph g, string id)
        {
            if (string.IsNullOrEmpty(id)) return null;
            TEdge e;
            if (g.ById.TryGetValue(id, out e)) return e;
            if (id.StartsWith("r~", System.StringComparison.Ordinal) && g.ById.TryGetValue(id.Substring(2), out e)) return e;
            return null;
        }

        static bool SameBase(string name, string baseName)
        {
            return string.Equals(RailTools.BaseName(name), baseName, System.StringComparison.OrdinalIgnoreCase);
        }

        static bool StopOn(TrackGraph g, string baseName, TEdge e)
        {
            foreach (var st in g.Stations)
                if (st.Stop && st.Edge == e && SameBase(st.Name, baseName)) return true;
            return false;
        }
    }
}
