using Godot;
using System.Collections.Generic;

namespace TNBCY
{
    // v5.90: one train as the traffic planner sees it.
    public sealed class TrafficTrain
    {
        public Train T; public AiDriver Drv; public bool IsPlayer;
        public string Name = "", Category = "", Status = "RUNNING", Place = "", HoldNote = "";
        public int Base, DelayMin;
        public float Eff, WaitS, HeldS, StoppedS, Speed;
        public bool Stalled;                    // stopped where it should not be: the line it stands on is blocked
    }

    // v5.90: two trains that are predicted to want the same piece of track at the same time, and what the planner did about it.
    public sealed class ConflictInfo
    {
        public TrafficTrain Winner, Loser;
        public string Kind = "", Place = "";
        public float InS, Dist;                 // seconds / metres until the waiting train would reach the section
        public string Describe()
        {
            return Loser.Name + " yields to " + Winner.Name + " at " + Place + " (" + Kind + ", in " + Mathf.RoundToInt(InS) + " s)";
        }
    }

    sealed class TpStep { public TEdge Edge, Prev; public float From, To, TIn, TOut; }      // From / To: metres from the front of the train to the start / end of the edge

    sealed class TpPath
    {
        public List<TpStep> Steps = new List<TpStep>();
        public List<float> Pd = new List<float>(), Pt = new List<float>();      // distance ahead of the front -> time the front gets there

        public float TimeAt(float x)
        {
            if (Pd.Count == 0) return 0f;
            if (x <= Pd[0]) return Pt[0];
            for (int i = 1; i < Pd.Count; i++)
            {
                if (x > Pd[i]) continue;
                float span = Pd[i] - Pd[i - 1];
                if (span < 0.001f) return Pt[i - 1];
                return Pt[i - 1] + (Pt[i] - Pt[i - 1]) * (x - Pd[i - 1]) / span;
            }
            return Pt[Pt.Count - 1] + (x - Pd[Pd.Count - 1]) / 8f;
        }
    }

    sealed class TpDetour { public TEdge Edge; public TpDetour Prev; public TNode Node; public int Out; public float Dist; }

    // v5.90: PREDICTIVE CONFLICT DETECTION.
    // Every 0.4 s the planner follows every train (the player's, the other service and every timetable train) along the track its switches lead it over, works out WHEN its front
    // reaches each piece of track and WHEN its rear leaves it (speed limits, acceleration, station stops and waiting times included), and compares all trains pairwise.
    // Two trains that would be on the same rails at the same time (head-on on a two-way track, or merging onto the same track from two sides) are a predicted conflict.
    // The more important train goes first (Data/train_priority.json; a waiting train slowly gains priority); the other one is stopped at the last signal that is still far enough
    // before the shared track. A train that stops where it should not (stalled) blocks its line: the trains behind it are held and, where a free way round exists, sent round it.
    public sealed class TrafficPlanner
    {
        const float HorizonS = 300f;       // how far ahead conflicts are looked for
        const float MarginS = 12f;         // safety gap between one train leaving and the next arriving
        const float MaxHoldS = 180f;       // a train held this long gets a 90 s release so nothing can lock up for good
        const float MaxLookM = 3500f;
        const float StallAiS = 40f, StallPlayerS = 90f;

        Dispatcher d; Scenario sc; ScheduleStore store;
        TrainOption playerOpt, aiOpt;
        float lastSim;
        readonly Dictionary<Train, TrafficTrain> meta = new Dictionary<Train, TrafficTrain>();
        readonly Dictionary<TrafficTrain, TpPath> paths = new Dictionary<TrafficTrain, TpPath>();
        readonly Dictionary<string, string> decided = new Dictionary<string, string>();
        readonly Dictionary<string, float> seen = new Dictionary<string, float>();
        readonly Dictionary<string, float> graceUntil = new Dictionary<string, float>();
        readonly Dictionary<string, ConflictInfo> active = new Dictionary<string, ConflictInfo>();
        readonly Dictionary<TrafficTrain, float> detourAt = new Dictionary<TrafficTrain, float>();

        public readonly List<TrafficTrain> Trains = new List<TrafficTrain>();
        public readonly List<ConflictInfo> Conflicts = new List<ConflictInfo>();
        public int ConflictsSeen, Detours, Stalls;

        public void Begin(Dispatcher disp, Scenario scenario, ScheduleStore schedules, TrainOption player, TrainOption ai)
        {
            d = disp; sc = scenario; store = schedules; playerOpt = player; aiOpt = ai;
            meta.Clear(); paths.Clear(); decided.Clear(); seen.Clear(); graceUntil.Clear(); active.Clear(); detourAt.Clear();
            Trains.Clear(); Conflicts.Clear();
            ConflictsSeen = 0; Detours = 0; Stalls = 0; lastSim = scenario != null ? scenario.SimTime : 0f;
            TrainPriority.Load();
        }

        public void End()
        {
            meta.Clear(); paths.Clear(); decided.Clear(); seen.Clear(); graceUntil.Clear(); active.Clear(); detourAt.Clear();
            Trains.Clear(); Conflicts.Clear();
            sc = null;
        }

        // A loop platform is too short for a train when its rear would stand on the main line (the points). Used to prefer a platform the whole train fits on.
        public static bool Fits(PlatformSlot s, float trainLength)
        {
            if (s == null || !s.IsLoop) return true;
            return s.Offset >= trainLength + 5f;
        }

        static TEdge RailsOf(TEdge e) { return e.Virtual && e.Twin != null ? e.Twin : e; }

        // ================================================================== the planning cycle
        // Fills 'wants' with the signals that must be red (the Dispatcher applies them) and returns a status line for the other train, or null.
        public string Plan(Dictionary<TSignal, string> wants)
        {
            if (d == null) return null;
            sc = d.Sc; if (sc == null) return null;
            float now = sc.SimTime;
            float dt = Mathf.Clamp(now - lastSim, 0f, 5f); lastSim = now;

            Gather();
            foreach (var tt in Trains) UpdateMotion(tt, dt);
            paths.Clear();
            foreach (var tt in Trains) paths[tt] = BuildPath(tt);
            UpdateStalls();
            foreach (var tt in Trains)
            {
                tt.Eff = TrainPriority.Effective(tt.Base, tt.WaitS, tt.DelayMin);
                tt.HoldNote = "";
            }

            var found = new Dictionary<string, ConflictInfo>();
            for (int i = 0; i < Trains.Count; i++)
                for (int j = i + 1; j < Trains.Count; j++)
                {
                    var A = Trains[i]; var B = Trains[j];
                    if (A.Stalled && B.Stalled) continue;
                    TpPath pa = paths[A], pb = paths[B];
                    TpStep ba = null, bb = null; float best = 1e9f; string kind = "";
                    foreach (var sa in pa.Steps)
                        foreach (var sb in pb.Steps)
                        {
                            if (RailsOf(sa.Edge) != RailsOf(sb.Edge)) continue;
                            bool same = sa.Edge == sb.Edge;
                            bool stalled = A.Stalled || B.Stalled;
                            if (same && !stalled && (sa.From <= 0f || sb.From <= 0f || sa.Prev == sb.Prev)) continue;      // following, not meeting
                            if (stalled)
                            {
                                var mv = A.Stalled ? B : A; var sm = A.Stalled ? sb : sa; var st = A.Stalled ? A : B;
                                if (sm.From < 0f && mv.T.FrontSeg.Edge != sm.Edge) continue;                               // the moving train is already past it
                                if (same && mv.T.FrontSeg.Edge == sm.Edge && st.T.FrontSeg.Edge == sm.Edge && st.T.FrontOffset < mv.T.FrontOffset) continue;
                            }
                            float aIn = sa.TIn - MarginS, aOut = sa.TOut + MarginS, bIn = sb.TIn - MarginS, bOut = sb.TOut + MarginS;
                            if (!(aIn < bOut && bIn < aOut)) continue;
                            float early = Mathf.Min(sa.TIn, sb.TIn);
                            if (early > HorizonS || early >= best) continue;
                            best = early; ba = sa; bb = sb;
                            kind = stalled ? "line blocked" : (same ? "merge" : "head-on");
                        }
                    if (ba == null) continue;

                    string key = A.Name + " | " + B.Name;
                    TrafficTrain winner;
                    if (A.Stalled) winner = A;
                    else if (B.Stalled) winner = B;
                    else
                    {
                        bool aOcc = ba.From <= 0f, bOcc = bb.From <= 0f;
                        string prev;
                        decided.TryGetValue(key, out prev);
                        if (aOcc != bOcc) winner = aOcc ? A : B;                                  // the train already on the track keeps it
                        else if (prev != null && (prev == A.Name || prev == B.Name)) winner = prev == A.Name ? A : B;    // no change of mind while the conflict lasts
                        else if (Mathf.Abs(A.Eff - B.Eff) >= 1f) winner = A.Eff > B.Eff ? A : B;  // the more important train
                        else winner = ba.TIn <= bb.TIn ? A : B;                                   // equal: first come, first served
                    }
                    var loser = winner == A ? B : A;
                    var ls = loser == A ? ba : bb;

                    float until;
                    if (graceUntil.TryGetValue(key, out until) && now < until) continue;
                    if (loser.HeldS > MaxHoldS && !winner.Stalled)
                    {
                        graceUntil[key] = now + 90f; loser.HeldS = 0f;
                        d.AddLog("Traffic: " + loser.Name + " has waited too long for " + winner.Name + " - released for 90 s");
                        continue;
                    }
                    decided[key] = winner.Name; seen[key] = now;
                    var ci = new ConflictInfo { Winner = winner, Loser = loser, Kind = kind, Place = PlaceName(ls.Edge), InS = Mathf.Max(0f, ls.TIn), Dist = Mathf.Max(0f, ls.From) };
                    found[key] = ci;
                    if (!active.ContainsKey(key))
                    {
                        ConflictsSeen++;
                        d.AddLog("Conflict predicted: " + ci.Describe() + " - priority " + loser.Eff.ToString("0") + " against " + winner.Eff.ToString("0"));
                        if (loser.IsPlayer) d.Notify("Conflict ahead: " + winner.Name + " goes first at " + ci.Place, false);
                    }
                    active[key] = ci;

                    string why = "yield to " + winner.Name + " at " + ci.Place;
                    if (winner.Stalled && !loser.IsPlayer && TryDetour(loser, winner)) continue;
                    Hold(loser, ls, why, wants);
                }

            Conflicts.Clear();
            foreach (var kv in found) Conflicts.Add(kv.Value);
            Expire(now);

            string note = null;
            foreach (var tt in Trains)
            {
                tt.Status = tt.Stalled ? "STALLED" : (tt.HoldNote.Length > 0 ? "HELD" : (tt.Speed < 0.3f ? "STOPPED" : "RUNNING"));
                if (sc.Ai != null && tt.T == sc.Ai.T && tt.HoldNote.Length > 0) note = tt.HoldNote;
            }
            return note;
        }

        // ================================================================== trains
        void Gather()
        {
            Trains.Clear();
            if (sc.Train != null && !sc.Train.Finished) Trains.Add(Meta(sc.Train, null, true, d.PlayerName, playerOpt));
            if (sc.Ai != null && !sc.Ai.T.Finished) Trains.Add(Meta(sc.Ai.T, sc.Ai, false, d.AiName, aiOpt));
            foreach (var x in sc.Extras)
            {
                if (x.Retired || x.T.Finished) continue;
                Trains.Add(Meta(x.T, x, false, string.IsNullOrEmpty(x.Name) ? "Timetable train" : x.Name, x.Option));
            }
        }

        TrafficTrain Meta(Train t, AiDriver drv, bool player, string name, TrainOption opt)
        {
            TrafficTrain m;
            if (!meta.TryGetValue(t, out m))
            {
                m = new TrafficTrain { T = t, Drv = drv, IsPlayer = player };
                string cat;
                string file = opt != null ? opt.file : "";
                int num = opt != null ? opt.trainNumber : 0;
                string nm = opt != null && !string.IsNullOrEmpty(opt.name) ? opt.name : name;
                m.Base = TrainPriority.Resolve(file, num, nm, out cat);
                m.Category = cat;
                meta[t] = m;
            }
            m.Name = name;
            var entry = opt != null && store != null ? store.EntryFor(opt) : null;
            m.DelayMin = entry != null ? store.Peek(entry).delayMin : 0;
            return m;
        }

        void UpdateMotion(TrafficTrain tt, float dt)
        {
            tt.Speed = tt.T.Speed;
            if (tt.T.Speed < 0.2f) tt.StoppedS += dt; else tt.StoppedS = 0f;
            bool dwelling = tt.Drv != null && (sc.SimTime < tt.Drv.DepartAt || tt.Drv.Dwell > 0f);
            if (tt.T.Speed < 0.3f && !dwelling && !tt.Stalled) tt.WaitS += dt; else tt.WaitS = Mathf.Max(0f, tt.WaitS - dt * 1.5f);
            if (tt.HoldNote.Length > 0) tt.HeldS += dt; else tt.HeldS = Mathf.Max(0f, tt.HeldS - dt * 2f);
            tt.Place = PlaceName(tt.T.FrontSeg.Edge);
        }

        string PlaceName(TEdge e)
        {
            foreach (var st in sc.Graph.Stations)
                if (st.Edge == e || (e.Twin != null && st.Edge == e.Twin)) return st.Name;
            return "line " + (string.IsNullOrEmpty(e.BaseId) ? e.Id : e.BaseId);
        }

        // ================================================================== prediction of one train's way
        bool WillStop(TrafficTrain tt, TStation st)
        {
            if (tt.Drv != null) return !(tt.Drv.Served.Contains(st) || (tt.Drv.Legacy && st.Served));
            return !st.Done;
        }

        float StartDelay(TrafficTrain tt)
        {
            if (tt.Drv != null)
            {
                if (sc.SimTime < tt.Drv.DepartAt) return tt.Drv.DepartAt - sc.SimTime;
                if (tt.Drv.Dwell > 0f) return tt.Drv.Dwell;
                return 0f;
            }
            return tt.T.Speed < 0.5f ? 20f : 0f;
        }

        static void Advance(ref float v, ref float tm, float s, float lim)
        {
            if (s <= 0f) return;
            const float Acc = 0.35f;
            if (v >= lim) { tm += s / lim; v = lim; return; }
            float dAcc = (lim * lim - v * v) / (2f * Acc);
            if (dAcc >= s) { float v2 = Mathf.Sqrt(v * v + 2f * Acc * s); tm += (v2 - v) / Acc; v = v2; }
            else { tm += (lim - v) / Acc + (s - dAcc) / lim; v = lim; }
        }

        TpPath BuildPath(TrafficTrain tt)
        {
            var p = new TpPath(); var T = tt.T;
            float v = T.Speed;
            float delay = tt.Stalled ? 0f : StartDelay(tt);
            float tm = delay > 0.5f ? delay : 0f;
            p.Pd.Add(0f); p.Pt.Add(0f);
            if (delay > 0.5f) { p.Pd.Add(0f); p.Pt.Add(delay); }

            // the track the train covers right now (its rear is still on it)
            for (int i = 0; i < T.Trail.Count - 1; i++)
            {
                var seg = T.Trail[i];
                float from0 = seg.StartOdo - T.Odo, to0 = from0 + seg.Edge.Length;
                if (to0 + T.Length <= 0.5f) continue;
                p.Steps.Add(new TpStep { Edge = seg.Edge, From = from0, To = to0 });
            }

            // the track ahead, along the way the switches are set now
            TEdge e = T.FrontSeg.Edge, prev = null; float fromA = -T.FrontOffset;
            for (int hop = 0; hop < 24 && e != null && fromA < MaxLookM; hop++)
            {
                float toA = fromA + e.Length;
                float lim = Mathf.Max(1f, sc.LimitKmh(e) / 3.6f);
                float cur = Mathf.Max(fromA, 0f);
                if (!tt.Stalled)
                {
                    var marks = new List<TStation>();
                    foreach (var st in sc.Graph.Stations)
                    {
                        if (st.Edge != e || !st.Stop || !WillStop(tt, st)) continue;
                        float md0 = fromA + st.Offset;
                        if (md0 < cur - 1f) continue;
                        if (hop == 0 && T.Speed < 0.5f && md0 - cur < 30f) continue;       // it stands at this platform already
                        marks.Add(st);
                    }
                    marks.Sort((x1, x2) => x1.Offset.CompareTo(x2.Offset));
                    foreach (var st in marks)
                    {
                        float md = fromA + st.Offset;
                        Advance(ref v, ref tm, md - cur, lim);
                        p.Pd.Add(md); p.Pt.Add(tm);
                        tm += v / 0.9f; v = 0f;                                           // braking into the platform
                        p.Pd.Add(md); p.Pt.Add(tm);
                        tm += Mathf.Max(st.Dwell, 20f);                                   // standing at the platform
                        p.Pd.Add(md); p.Pt.Add(tm);
                        cur = md;
                    }
                    Advance(ref v, ref tm, toA - cur, lim);
                    p.Pd.Add(toA); p.Pt.Add(tm);
                }
                p.Steps.Add(new TpStep { Edge = e, Prev = prev, From = fromA, To = toA });
                if (tt.Stalled) break;
                var n = e.To;
                if (n.Outs.Count == 0) break;
                var next = T.PickNext(n);
                if (next == null) break;
                prev = e; e = next; fromA = toA;
            }

            foreach (var s in p.Steps)
            {
                s.TIn = s.From <= 0f ? 0f : p.TimeAt(s.From);
                s.TOut = tt.Stalled ? 1e6f : p.TimeAt(s.To + T.Length);
            }
            return p;
        }

        // ================================================================== a train that stops where it should not
        bool TrainCloseAhead(TrafficTrain tt, float range)
        {
            TpPath p;
            if (!paths.TryGetValue(tt, out p)) return false;
            foreach (var s in p.Steps)
            {
                if (s.To <= 0f || s.From > range) continue;
                float a = Mathf.Max(0f, -s.From), b = Mathf.Min(s.Edge.Length, range - s.From);
                foreach (var o in Trains)
                    if (o != tt && RailTools.Occupies(o.T, s.Edge, a, b)) return true;
            }
            return false;
        }

        // true when the train has a good reason to stand still
        bool Expected(TrafficTrain tt)
        {
            var T = tt.T;
            if (tt.Drv != null)
            {
                if (sc.SimTime < tt.Drv.DepartAt || tt.Drv.Dwell > 0f) return true;
                string s = tt.Drv.Status ?? "";
                if (s.StartsWith("at ", System.StringComparison.Ordinal) || s.StartsWith("waiting", System.StringComparison.Ordinal) || s == "finished" || s == "service ended") return true;
            }
            if (tt.HoldNote.Length > 0) return true;
            foreach (var kv in RailTools.SignalsAhead(sc.Graph, T, 250f)) { if (kv.Key.Stop) return true; break; }
            foreach (var st in sc.Graph.Stations)
                if (st.Edge == T.FrontSeg.Edge && Mathf.Abs(st.Offset - T.FrontOffset) < 90f) return true;
            return TrainCloseAhead(tt, 250f);
        }

        void UpdateStalls()
        {
            foreach (var tt in Trains)
            {
                float limit = tt.IsPlayer ? StallPlayerS : StallAiS;
                bool should = tt.StoppedS > limit && !Expected(tt);
                if (should && !tt.Stalled)
                {
                    tt.Stalled = true; Stalls++;
                    d.AddLog("Recovery: " + tt.Name + " has stopped unexpectedly at " + tt.Place + " - the line is blocked, trains behind are being managed");
                    if (!tt.IsPlayer) d.Notify(tt.Name + " stopped unexpectedly - re-planning the trains behind it", false);
                    paths[tt] = BuildPath(tt);
                }
                else if (tt.Stalled && (tt.T.Speed > 0.5f || (tt.StoppedS > limit && Expected(tt))))
                {
                    tt.Stalled = false;
                    d.AddLog("Recovery: " + tt.Name + " is moving again - line free");
                    paths[tt] = BuildPath(tt);
                }
            }
        }

        // ================================================================== what the planner does about a conflict
        // The waiting train is stopped at the last signal that is still before the shared track and far enough away to stop at.
        void Hold(TrafficTrain loser, TpStep ls, string reason, Dictionary<TSignal, string> wants)
        {
            var t = loser.T; float v = t.Speed;
            float need = loser.IsPlayer ? v * v / 0.9f + 120f : v * v / 0.6f + 100f;
            float entry = Mathf.Max(0f, ls.From);
            TSignal pick = null; float pd = -1f;
            foreach (var kv in RailTools.SignalsAhead(sc.Graph, t, MaxLookM))
            {
                float dist = kv.Value;
                if (entry > 0f && dist > entry - 5f) break;
                if (!d.IsHeld(kv.Key) && dist < need) continue;
                if (entry > 0f) { if (dist > pd) { pd = dist; pick = kv.Key; } }
                else { pick = kv.Key; break; }
            }
            if (pick != null) { wants[pick] = reason; loser.HoldNote = reason; return; }
            // no signal can stop it in time: an AI train is held where it stands once it gets close
            if (loser.Drv != null && entry - need <= 60f)
            {
                loser.Drv.Dwell = Mathf.Max(loser.Drv.Dwell, 2.5f);
                loser.HoldNote = reason + " (held, no signal)";
            }
        }

        // Recovery: send a train round a blocked line when switches allow it (never for the player's train, never over the other line).
        bool TryDetour(TrafficTrain loser, TrafficTrain blocker)
        {
            float now = sc.SimTime, last;
            if (detourAt.TryGetValue(loser, out last) && now - last < 20f) return false;
            detourAt[loser] = now;
            TpPath bp, lp;
            if (!paths.TryGetValue(blocker, out bp) || !paths.TryGetValue(loser, out lp)) return false;
            var blocked = new HashSet<TEdge>();
            foreach (var s in bp.Steps) if (s.TOut > 1e5f) blocked.Add(RailsOf(s.Edge));
            if (blocked.Count == 0) return false;
            float far = 0f;
            foreach (var s in lp.Steps) if (blocked.Contains(RailsOf(s.Edge)) && s.To > far) far = s.To;
            if (far <= 0f) return false;
            var way = FindDetour(loser.T, blocked, far + 100f);
            if (way == null) return false;
            bool changed = false;
            for (int i = 0; i < way.Nodes.Count; i++)
            {
                var n = way.Nodes[i]; int want = way.Sels[i];
                if (n.Sel == want) continue;
                if (way.Dist[i] >= 60f && sc.SwitchBlockReason(n, want) == null)
                {
                    n.Sel = want; changed = true;
                    d.AddLog("Recovery: " + loser.Name + " - switch " + n.Name + " set to " + n.PosLabel(want) + " (way round " + blocker.Name + ")");
                }
            }
            if (changed) { Detours++; sc.Graph.UpdateAspects(); }
            return changed;
        }

        static LinePath FindDetour(Train t, HashSet<TEdge> blocked, float minDist)
        {
            char dir = t.FrontSeg.Edge.Dir;
            var start = t.FrontSeg.Edge;
            var open = new List<TpDetour> { new TpDetour { Edge = start, Dist = Mathf.Max(0f, start.Length - t.FrontOffset) } };
            var done = new HashSet<TEdge>();
            int guard = 0;
            while (open.Count > 0 && guard++ < 800)
            {
                int bi = 0;
                for (int i = 1; i < open.Count; i++) if (open[i].Dist < open[bi].Dist) bi = i;
                var cur = open[bi]; open.RemoveAt(bi);
                if (!done.Add(cur.Edge)) continue;
                if (cur.Prev != null && cur.Dist >= minDist && LineRules.OwnLine(cur.Edge, dir)) return BuildDetourPath(cur);
                if (cur.Dist > 6000f) continue;
                var n = cur.Edge.To;
                for (int i = 0; i < n.Outs.Count; i++)
                {
                    var o = n.Outs[i];
                    if (done.Contains(o) || LineRules.WrongLine(o, dir) || blocked.Contains(RailsOf(o))) continue;
                    if (t.NoCrossover && o.Crossover && !o.Id.StartsWith("xo_SK_", System.StringComparison.Ordinal) && !o.Id.StartsWith("r~xo_SK_", System.StringComparison.Ordinal)) continue;
                    open.Add(new TpDetour { Edge = o, Prev = cur, Node = n, Out = i, Dist = cur.Dist + o.Length });
                }
            }
            return null;
        }

        static LinePath BuildDetourPath(TpDetour goal)
        {
            var rev = new List<TpDetour>();
            for (var s = goal; s != null && s.Prev != null; s = s.Prev) rev.Add(s);
            var p = new LinePath();
            for (int i = rev.Count - 1; i >= 0; i--)
            {
                var st = rev[i];
                if (st.Node.Outs.Count < 2) continue;
                p.Nodes.Add(st.Node); p.Sels.Add(st.Out); p.Dist.Add(st.Prev.Dist);
            }
            return p;
        }

        void Expire(float now)
        {
            var gone = new List<string>();
            foreach (var kv in seen) if (now - kv.Value > 4f) gone.Add(kv.Key);
            foreach (var k in gone)
            {
                ConflictInfo ci;
                if (active.TryGetValue(k, out ci))
                {
                    d.AddLog("Conflict cleared: " + ci.Loser.Name + " and " + ci.Winner.Name);
                    active.Remove(k);
                }
            }
            foreach (var k in gone)
                if (now - seen[k] > 10f) { seen.Remove(k); decided.Remove(k); }
        }
    }
}
