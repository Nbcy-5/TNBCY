using Godot;
using System.Collections.Generic;

namespace TNBCY
{
    // Draft: top speed (km/h) of each train category of Data/train_priority.json. Used only to PREDICT who will catch up with whom
    // (the real speed of a train is still set by its loco and the line limits). A category that is not in the table runs at DefaultKmh.
    public static class TrainSpeeds
    {
        static readonly Dictionary<string, float> Table = new Dictionary<string, float>(System.StringComparer.OrdinalIgnoreCase)
        {
            { "Accident Relief Train (ART)", 100f }, { "VVIP / Presidential Special", 130f }, { "Rajdhani Express", 130f }, { "Vande Bharat Express", 160f },
            { "Shatabdi Express", 130f }, { "Duronto Express", 130f }, { "Superfast Express", 110f }, { "Garib Rath Express", 110f },
            { "Tejas Express", 130f }, { "Humsafar Express", 130f }, { "Premium Special Express", 110f }, { "Fast Express", 100f },
            { "Mail / Express", 110f }, { "Intercity Express", 110f }, { "Jan Shatabdi Express", 110f }, { "Double Decker Express", 110f },
            { "Passenger Express", 90f }, { "MEMU", 100f }, { "DEMU", 100f }, { "Local Passenger", 75f }, { "Suburban Local", 80f },
            { "Military Special", 75f }, { "Parcel Express", 100f }, { "Goods / Freight Train", 65f }, { "Empty Rake Movement", 60f },
            { "Departmental / Maintenance Train", 40f }, { "Shunting Movement", 15f }
        };
        public const float DefaultKmh = 80f;

        public static float Kmh(string category)
        {
            float v;
            if (!string.IsNullOrEmpty(category) && Table.TryGetValue(category, out v)) return v;
            return DefaultKmh;
        }
    }

    // Draft: OVERTAKING AT A LOOP.
    // When a faster, more important train runs behind a slower, less important one, and a free loop line lies ahead of the slow train (at a station the slow train
    // does not stop at, long enough for the whole train), the controller sends the slow train into the loop. The slow train stops there (the traffic planner's
    // merge rule and the hold below keep it from rejoining the main line), the fast train passes on the main line, then the slow train rejoins and the switch
    // is put back as soon as the slow train's tail has cleared it. If no suitable loop exists nothing changes: the fast train simply follows the slow one.
    // When the SLOW train is the player's, nothing is switched: the player gets a message to take the loop platform.
    // Every step is wrapped in try/catch by the caller, so a fault here only leaves the feature out.
    public sealed class OvertakePlanner
    {
        sealed class Pass
        {
            public Train Slow, Fast; public AiDriver SlowDrv;
            public string SlowName = "", FastName = "", Place = "";
            public PlatformSlot Slot; public TEdge MainEdge;
            public readonly List<TNode> Nodes = new List<TNode>();
            public readonly List<int> Want = new List<int>(), Orig = new List<int>();
            public readonly List<float> NodeOdo = new List<float>();
            public readonly List<bool> Restored = new List<bool>();
            public bool Entered, FastSeen, Locked;
            public float Age, LoopT;
        }

        const float MaxGapM = 4500f;        // how far behind the slow train a faster one is looked for
        const float LookEveryS = 1.0f;      // how often new overtakes are looked for
        const float StepEveryS = 0.5f;      // how often running overtakes are managed
        const float MarginS = 45f;          // the fast train must reach the loop switch this much later than the slow train's tail leaves it
        const float MinSetM = 90f;          // the loop switch must still be this far ahead of the slow train when the overtake is planned
        const float MaxAgeS = 900f;         // an overtake that lasts this long is dropped
        const float MaxLoopS = 420f;        // the slow train waits in the loop at most this long
        const float AdviseEveryS = 150f;

        Scenario sc; Dispatcher d; float lastSim, stepT, lookT;
        readonly System.Action switchesChanged;
        readonly List<Pass> passes = new List<Pass>();
        readonly Dictionary<string, float> advised = new Dictionary<string, float>();
        public int Started, Completed;

        public OvertakePlanner(System.Action switchesChangedFn) { switchesChanged = switchesChangedFn; }

        public int Active { get { return passes.Count; } }

        public void Begin(Scenario scenario, Dispatcher disp)
        {
            passes.Clear(); advised.Clear();
            sc = scenario; d = disp; Started = 0; Completed = 0;
            stepT = 0f; lookT = 0f; lastSim = scenario != null ? scenario.SimTime : 0f;
        }

        public void End()
        {
            try { CancelAll("drive ended"); }
            catch (System.Exception ex) { GD.PrintErr("Overtake not stopped cleanly: " + ex.Message); }
            passes.Clear(); advised.Clear();
            sc = null; d = null;
        }

        void CancelAll(string why)
        {
            for (int k = passes.Count - 1; k >= 0; k--) Finish(passes[k], why);
        }

        public void Update(float dt)
        {
            if (sc == null || d == null) return;
            if (sc.Ended || !d.Autopilot) { if (passes.Count > 0) CancelAll("controller off"); return; }
            stepT += dt; lookT += dt;
            if (stepT < StepEveryS) return;
            stepT = 0f;
            float now = sc.SimTime;
            float step = Mathf.Clamp(now - lastSim, 0f, 5f); lastSim = now;
            try { Manage(step); }
            catch (System.Exception ex) { GD.PrintErr("Overtake (manage): " + ex.Message); try { CancelAll("fault"); } catch (System.Exception) { } }
            if (lookT >= LookEveryS)
            {
                lookT = 0f;
                try { Look(now); }
                catch (System.Exception ex) { GD.PrintErr("Overtake (look): " + ex.Message); }
            }
        }

        // ================================================================== running overtakes
        void Manage(float step)
        {
            for (int k = passes.Count - 1; k >= 0; k--)
            {
                var p = passes[k];
                p.Age += step;
                if (p.Slow == null || p.Fast == null || p.Slow.Finished || p.Fast.Finished || p.Age > MaxAgeS) { Finish(p, "ended"); continue; }
                var loop = p.Slot.Edge;
                bool onLoop = p.Slow.FrontSeg.Edge == loop;

                if (!p.Entered)
                {
                    if (onLoop) p.Entered = true;
                    else if (p.MainEdge != null && RailTools.Occupies(p.Slow, p.MainEdge, 0f, 15f)) { Finish(p, "the slow train stayed on the main line"); continue; }
                    else if (!SetSwitches(p)) { Finish(p, "too late to set the switches"); continue; }
                }

                if (p.MainEdge != null && RailTools.Occupies(p.Fast, p.MainEdge, 0f, p.MainEdge.Length)) p.FastSeen = true;
                bool fastPassed = p.FastSeen && p.MainEdge != null && p.Fast.FrontSeg.Edge != p.MainEdge
                                  && !RailTools.Occupies(p.Fast, p.MainEdge, 0f, p.MainEdge.Length);

                if (!p.Entered) continue;
                RestoreSwitches(p);
                if (onLoop)
                {
                    p.LoopT += step;
                    // hold the slow train in the loop until the fast train has gone by: brake early enough that its tail stays clear of the switch
                    if (!fastPassed && p.LoopT < MaxLoopS && p.SlowDrv != null)
                    {
                        float v = p.Slow.Speed;
                        if (p.Slow.FrontOffset >= p.Slot.Offset - v * v - 5f) p.SlowDrv.Dwell = Mathf.Max(p.SlowDrv.Dwell, 2.5f);
                    }
                }
                else if (!RailTools.Occupies(p.Slow, loop, 0f, loop.Length)) { Finish(p, "loop cleared"); continue; }
            }
        }

        // sets the switches that lead the slow train into the loop; false when it is too late for one of them
        bool SetSwitches(Pass p)
        {
            bool changed = false;
            for (int i = 0; i < p.Nodes.Count; i++)
            {
                var n = p.Nodes[i]; int want = p.Want[i];
                if (n.Sel == want) continue;
                float dist = p.NodeOdo[i] - p.Slow.Odo;
                if (dist < 60f) return false;
                if (sc.SwitchBlockReason(n, want) != null || NodeBusy(n, p.Slow, 90f)) continue;       // not now: try again in half a second
                n.Sel = want; changed = true;
                d.AddLog("Overtake: switch " + n.Name + " set to " + n.PosLabel(want) + " (" + p.SlowName + " into the loop at " + p.Place + ")");
            }
            if (changed) { sc.Graph.UpdateAspects(); if (switchesChanged != null) switchesChanged(); }
            return true;
        }

        // puts every switch back as soon as the slow train's tail is past it
        void RestoreSwitches(Pass p)
        {
            bool changed = false;
            for (int i = 0; i < p.Nodes.Count; i++)
            {
                if (p.Restored[i]) continue;
                if (p.Slow.Odo - p.Slow.Length <= p.NodeOdo[i] + 8f) continue;          // the tail has not cleared it yet
                var n = p.Nodes[i]; int orig = p.Orig[i];
                if (n.Sel == orig) { p.Restored[i] = true; continue; }
                if (sc.SwitchBlockReason(n, orig) != null || NodeBusy(n, p.Slow, 15f)) continue;
                n.Sel = orig; p.Restored[i] = true; changed = true;
                d.AddLog("Overtake: switch " + n.Name + " back to " + n.PosLabel(orig));
            }
            if (changed) { sc.Graph.UpdateAspects(); if (switchesChanged != null) switchesChanged(); }
        }

        void Finish(Pass p, string why)
        {
            passes.Remove(p);
            if (p.Locked && d != null) d.RouteLocked.Remove(p.Slow);
            if (sc != null && d != null)
            {
                bool changed = false;
                if (!p.Entered)                                                         // the slow train never went in: put back what was changed
                    for (int i = 0; i < p.Nodes.Count; i++)
                    {
                        var n = p.Nodes[i]; int orig = p.Orig[i];
                        if (n.Sel == orig || sc.SwitchBlockReason(n, orig) != null || NodeBusy(n, p.Slow, 15f)) continue;
                        n.Sel = orig; changed = true;
                    }
                if (changed) { sc.Graph.UpdateAspects(); if (switchesChanged != null) switchesChanged(); }
                d.AddLog("Overtake at " + p.Place + " finished: " + p.SlowName + " / " + p.FastName + " (" + why + ")");
            }
            Completed++;
        }

        // true when a train other than 'ignore' is about to reach the switch (within approachM) or stands just after it
        bool NodeBusy(TNode n, Train ignore, float approachM)
        {
            foreach (var tt in d.Traffic.Trains)
            {
                var t = tt.T;
                if (t == null || t == ignore || t.Finished) continue;
                var seg = t.FrontSeg;
                if (seg.Edge.To == n && seg.Edge.Length - t.FrontOffset < approachM) return true;
                foreach (var o in n.Outs) if (RailTools.Occupies(t, o, 0f, 12f)) return true;
            }
            return false;
        }

        // ================================================================== looking for new overtakes
        Pass PassOfSlow(Train t) { foreach (var p in passes) if (p.Slow == t) return p; return null; }
        Pass PassOfSlot(PlatformSlot s) { foreach (var p in passes) if (p.Slot.Key == s.Key) return p; return null; }

        float Want(TrafficTrain tt)
        {
            float cat = TrainSpeeds.Kmh(tt.Category);
            float lim = sc.LimitKmh(tt.T.FrontSeg.Edge);
            if (lim > 1f && lim < cat) cat = lim;
            return cat / 3.6f;
        }

        // metres from the front of 'fast' to the rear of 'slow' along the way fast's switches lead it; -1 when slow is not on that way within maxD
        static float GapBehind(Train fast, Train slow, float maxD)
        {
            var e = fast.FrontSeg.Edge; float acc = -fast.FrontOffset;
            for (int hop = 0; hop < 24 && e != null && acc < maxD; hop++)
            {
                float from = hop == 0 ? fast.FrontOffset + 1f : 0f;
                if (from < e.Length && RailTools.Occupies(slow, e, from, e.Length))
                {
                    float x = from;
                    while (x < e.Length && !RailTools.Occupies(slow, e, x, System.Math.Min(x + 10f, e.Length))) x += 10f;
                    return System.Math.Max(0f, acc + x);
                }
                acc += e.Length;
                var n = e.To;
                if (n.Outs.Count == 0) break;
                e = n.Outs[n.Sel];
            }
            return -1f;
        }

        // true when this train still has to stop at the station of the loop platform
        bool StopsAt(TrafficTrain tt, PlatformSlot loop)
        {
            foreach (var s in d.Slots)
            {
                if (s.IsLoop || s.Real == null || s.Base != loop.Base) continue;
                var st = s.Real;
                if (tt.Drv != null) { if (!(tt.Drv.Served.Contains(st) || (tt.Drv.Legacy && st.Served))) return true; }
                else if (!st.Done) return true;
            }
            return false;
        }

        void Look(float now)
        {
            var all = new List<TrafficTrain>(d.Traffic.Trains);
            if (all.Count < 2) return;
            foreach (var slow in all)
            {
                if (slow.T == null || slow.T.Finished || slow.Stalled || slow.T.Speed < 0.5f) continue;
                if (PassOfSlow(slow.T) != null) continue;
                foreach (var fast in all)
                {
                    if (fast == slow || fast.T == null || fast.T.Finished || fast.Stalled) continue;
                    if (fast.Eff < slow.Eff + 1f) continue;                              // only a more important train is let through
                    float gap = GapBehind(fast.T, slow.T, MaxGapM);
                    if (gap < 0f) continue;
                    float wf = Want(fast), ws = Want(slow);
                    if (wf < ws + 2.7f) continue;                                         // at least about 10 km/h faster
                    if (gap > 1500f && gap / (wf - ws) > 600f) continue;                  // it would not catch up soon
                    if (TryLoop(slow, fast, gap, wf, ws, now)) break;
                }
            }
        }

        bool TryLoop(TrafficTrain slow, TrafficTrain fast, float gap, float wf, float ws, float now)
        {
            var routes = RailTools.Ahead(d.Slots, slow.T, MaxGapM);
            foreach (var r in routes)
            {
                var s = r.Slot;
                if (!s.IsLoop || r.Nodes.Count == 0) continue;
                if (PassOfSlot(s) != null) continue;
                bool crossover = false;
                for (int i = 0; i < r.Nodes.Count; i++)
                {
                    var n = r.Nodes[i];
                    if (r.Sels[i] < 0 || r.Sels[i] >= n.Outs.Count || n.Outs[r.Sels[i]].Crossover) crossover = true;
                }
                if (crossover) continue;
                if (!slow.IsPlayer && StopsAt(slow, s)) continue;                         // a train that stops there needs the main platform
                string who;
                if (d.SlotState(s, out who) != "FREE") continue;
                if (LoopBusy(s.Edge)) continue;

                float dEntry = r.NodeDist[r.NodeDist.Count - 1];
                float firstSet = 1e9f;
                for (int i = 0; i < r.Nodes.Count; i++) if (r.Nodes[i].Sel != r.Sels[i]) { firstSet = r.NodeDist[i]; break; }
                if (firstSet < MinSetM) continue;

                float vs = System.Math.Max(slow.T.Speed, 0.6f * ws), vf = System.Math.Max(fast.T.Speed, 0.7f * wf);
                float lim = sc.LimitKmh(s.Edge); float vLoop = lim > 1f ? lim / 3.6f : ws;
                float tSlowClear = dEntry / vs + slow.T.Length / System.Math.Max(System.Math.Min(vs, vLoop), 3f);
                float tFast = (gap + slow.T.Length + dEntry) / vf;
                if (tFast < tSlowClear + MarginS) continue;                              // the fast train would be too close behind
                if (s.Offset - vLoop * vLoop < slow.T.Length + 5f) continue;             // the whole train must fit in the loop and stop with its tail clear

                if (slow.IsPlayer) { Advise(slow, fast, s, now); return true; }
                if (slow.Drv == null) continue;

                var p = new Pass { Slow = slow.T, Fast = fast.T, SlowDrv = slow.Drv, SlowName = slow.Name, FastName = fast.Name, Slot = s, Place = s.Base + " " + s.Label };
                foreach (var alt in s.Edge.From.Outs) if (alt != s.Edge && alt.To == s.Edge.To) { p.MainEdge = alt; break; }
                for (int i = 0; i < r.Nodes.Count; i++)
                {
                    p.Nodes.Add(r.Nodes[i]); p.Want.Add(r.Sels[i]); p.Orig.Add(r.Nodes[i].Sel);
                    p.NodeOdo.Add(slow.T.Odo + r.NodeDist[i]); p.Restored.Add(false);
                }
                if (sc.AiTrain != null && slow.T == sc.AiTrain) { d.RouteLocked.Add(slow.T); p.Locked = true; }
                passes.Add(p); Started++;
                d.AddLog("Overtake: " + p.SlowName + " (priority " + slow.Eff.ToString("0") + ") goes into the loop at " + p.Place + " to let " + p.FastName + " (priority " + fast.Eff.ToString("0") + ") pass");
                if (fast.IsPlayer) d.Notify(p.SlowName + " will wait in the loop at " + s.Base + " - you pass on the main line", true);
                SetSwitches(p);
                return true;
            }
            return false;
        }

        bool LoopBusy(TEdge e)
        {
            foreach (var tt in d.Traffic.Trains)
                if (tt.T != null && !tt.T.Finished && RailTools.Occupies(tt.T, e, 0f, e.Length)) return true;
            return false;
        }

        // the player's train is the slow one: nothing is switched, the player is told to take the loop platform
        void Advise(TrafficTrain slow, TrafficTrain fast, PlatformSlot s, float now)
        {
            string key = fast.Name + "|" + s.Key; float last;
            if (advised.TryGetValue(key, out last) && now - last < AdviseEveryS) return;
            advised[key] = now;
            d.Notify(fast.Name + " (faster) is catching up - take the loop platform at " + s.Base + " to let it pass", false);
            d.AddLog("Overtake: " + fast.Name + " is catching up with you - loop platform " + s.Label + " at " + s.Base + " is free");
        }
    }
}
