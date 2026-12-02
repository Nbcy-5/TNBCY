using Godot;
using System;
using System.Collections.Generic;
using System.Text.Json;

namespace TNBCY
{
    // ================================================================================================
    // TRIGGERS (v5.80)
    // A trigger is an INVISIBLE zone on the track (a route-file edge, an offset and a length, 20 m by default).
    // When a train reaches it (mode "enter") or has fully left it (mode "clear") the trigger fires its actions.
    // Triggers are data: add them to Data/triggers.json (or to a file named in its "include" list). No code change is needed.
    //
    // Actions ("type"): signal, switch, message, sound, crossing, scenario, trigger, log.
    // A new kind of action later = one method with the ActionHandler signature + Register("name", method). The engine never changes.
    // Other game code can use TriggerSystem.Fire(id, train) and TriggerSystem.Enable(id, on).
    // Everything here runs inside try/catch: a faulty trigger is stopped and logged, and never stops the drive.
    // ================================================================================================

    public class TriggerActionSpec
    {
        public string type = "";      // signal | switch | message | sound | crossing | scenario | trigger | log
        public string target = "";    // signal id, switch name or node id, crossing id, trigger id, station name
        public string value = "";     // red / green | main / loop / cross | close / open | enable / disable / fire | served / complete / fail | a sound id (sound) | bad (message)
        public string text = "";      // message text; {train}, {trigger} and {time} are replaced
        public string who = "";       // "" = any train, "player" or "ai": run this action only for that kind of train
        public float seconds;         // signal: hold the new state this long, then put the opposite back (0 = keep it)
        public float delayS;          // run this action this many (game) seconds after the trigger fires
    }

    public class TriggerSpec
    {
        public string id = "", name = "", edge = "";   // edge = the id of the edge in the route file; offsetM is measured along it
        public float offsetM, lengthM = 20f;
        public bool enabled = true;
        public string mode = "enter";   // enter = when a train's front reaches the zone; clear = when the whole train has left it
        public string train = "any";    // any | player | ai
        public string dir = "";         // "" = both ways, D = Down trains only, U = Up trains only
        public float minKmh;            // only trains at least this fast
        public bool once;               // fire only the first time
        public float cooldownS;         // minimum game seconds between two firings
        public List<TriggerActionSpec> actions = new List<TriggerActionSpec>();
    }

    public class LevelCrossingSpec
    {
        public string id = "", name = "", edge = "";
        public float offsetM;
        public float roadHalfM = 3.2f;     // half the width of the road, measured along the track
        public float spanLeftM = 7f;       // how far the gates reach to the left of the edge (looking along its direction)
        public float spanRightM = 11.5f;   // ... and to the right (the other main line lies on the right of a Down edge)
    }

    public class TriggerData
    {
        public List<string> include = new List<string>();     // more files in Data/ with the same layout
        public List<LevelCrossingSpec> crossings = new List<LevelCrossingSpec>();
        public List<TriggerSpec> triggers = new List<TriggerSpec>();
    }

    class TrigZone { public TEdge Edge; public float A, B; }

    class TrigPending { public float At; public TriggerActionSpec A; public Train Tr; public TriggerState Src; public int Tries; }

    public class TriggerState
    {
        public TriggerSpec Spec;
        public bool Enabled, Spent, Primed;
        public string Problem = "";                  // why it cannot work (for example: the track is not on this route)
        public int Count; public float LastAt = -1f; public string LastBy = "", LastClock = "";
        internal readonly List<TrigZone> Zones = new List<TrigZone>();
        public readonly HashSet<Train> Inside = new HashSet<Train>();
        public bool Occupied { get { return Inside.Count > 0; } }
        public string Label { get { return string.IsNullOrEmpty(Spec.name) ? Spec.id : Spec.name; } }
    }

    // A level crossing: the gates stay closed while any train holds it (it closed it and has not yet cleared it).
    public class LevelCrossingState
    {
        public LevelCrossingSpec Spec; public string Problem = "";
        public TEdge Edge; public Vector3 Pos, Dir;
        public readonly Dictionary<object, float> Holders = new Dictionary<object, float>();
        public float Level, WarnT, Clock;            // Level 0 = gates up, 1 = gates down
        public const float WarnS = 3f, MoveS = 5f;   // lights flash 3 s before the gates move; the gates take 5 s
        public bool Closed { get { return Holders.Count > 0; } }
        public bool Lamps { get { return Closed || Level > .001f; } }
        public bool FlashA { get { return ((int)(Clock * 2f)) % 2 == 0; } }
        public string Label { get { return string.IsNullOrEmpty(Spec.name) ? Spec.id : Spec.name; } }

        public void Hold(Train tr) { Holders[tr != null ? (object)tr : "manual"] = Clock; }
        public void Release(Train tr) { if (tr == null) Holders.Clear(); else Holders.Remove(tr); }

        public void Purge(List<Train> active)
        {
            List<object> dead = null;
            foreach (var kv in Holders)
            {
                var tr = kv.Key as Train;
                float limit = tr != null ? 600f : 60f;       // safety: a gate never stays shut for ever
                if ((tr != null && !active.Contains(tr)) || Clock - kv.Value > limit)
                {
                    if (dead == null) dead = new List<object>();
                    dead.Add(kv.Key);
                }
            }
            if (dead != null) foreach (var k in dead) Holders.Remove(k);
        }

        public void Tick(float dt)
        {
            Clock += dt;
            if (Closed)
            {
                WarnT += dt;
                if (WarnT >= WarnS) Level = Mathf.MoveToward(Level, 1f, dt / MoveS);
            }
            else
            {
                Level = Mathf.MoveToward(Level, 0f, dt / MoveS);
                if (Level <= .001f) WarnT = 0f;
            }
        }
    }

    public class TriggerSystem
    {
        public const string DataPath = "res://Data/triggers.json";
        public delegate void ActionHandler(TriggerActionSpec a, Train tr, TriggerState src, int tries);

        public readonly List<TriggerState> Triggers = new List<TriggerState>();
        public readonly List<LevelCrossingState> Crossings = new List<LevelCrossingState>();
        public readonly List<string> Log = new List<string>();      // newest last
        public Action<string, bool> Say = (m, ok) => { };            // a message on the driver's screen
        public Func<string, bool> PlaySound = id => false;           // play a one-shot sound from Data/train_sounds.json
        public Action SwitchesChanged = () => { };                   // refresh the 3D switch tags
        public bool Active { get { return sc != null; } }
        public Scenario Sc { get { return sc; } }

        Scenario sc; int depth;
        readonly Dictionary<string, ActionHandler> handlers = new Dictionary<string, ActionHandler>();
        readonly List<TrigPending> pending = new List<TrigPending>();

        public TriggerSystem()
        {
            Register("signal", DoSignal); Register("switch", DoSwitch); Register("message", DoMessage); Register("sound", DoSound);
            Register("crossing", DoCrossing); Register("scenario", DoScenario); Register("trigger", DoTrigger); Register("log", DoLog);
        }

        // Add a new kind of action (for future features): Register("weather", MyHandler);
        public void Register(string type, ActionHandler h)
        {
            if (!string.IsNullOrEmpty(type) && h != null) handlers[type.ToLowerInvariant()] = h;
        }

        // ---------------------------------------------------------------- start / stop
        public void Begin(Scenario s)
        {
            End();
            sc = s;
            try { Load(); }
            catch (Exception ex) { GD.PrintErr("Triggers not loaded: " + ex.Message); }
            GD.Print("Triggers: " + Triggers.Count + " triggers, " + Crossings.Count + " level crossings");
        }

        public void End()
        {
            sc = null; Triggers.Clear(); Crossings.Clear(); pending.Clear(); Log.Clear(); depth = 0;
        }

        static TriggerData Read(string path)
        {
            try
            {
                if (!Godot.FileAccess.FileExists(path)) return null;
                using var f = Godot.FileAccess.Open(path, Godot.FileAccess.ModeFlags.Read);
                return JsonSerializer.Deserialize<TriggerData>(f.GetAsText(), new JsonSerializerOptions
                { IncludeFields = true, PropertyNameCaseInsensitive = true, ReadCommentHandling = JsonCommentHandling.Skip, AllowTrailingCommas = true });
            }
            catch (Exception ex) { GD.PrintErr("Triggers: cannot read " + path + " (" + ex.Message + ")"); return null; }
        }

        void Load()
        {
            var data = Read(DataPath);
            if (data == null) return;
            var all = new List<TriggerData> { data };
            if (data.include != null)
                foreach (var name in data.include)
                {
                    if (string.IsNullOrEmpty(name)) continue;
                    var extra = Read("res://Data/" + name);
                    if (extra != null) all.Add(extra);
                }
            var seenT = new HashSet<string>(); var seenC = new HashSet<string>();
            foreach (var d in all)
            {
                if (d.crossings != null)
                    foreach (var cs in d.crossings)
                    {
                        if (cs == null || string.IsNullOrEmpty(cs.id) || !seenC.Add(cs.id)) continue;
                        Crossings.Add(MakeCrossing(cs));
                    }
                if (d.triggers != null)
                    foreach (var ts in d.triggers)
                    {
                        if (ts == null || string.IsNullOrEmpty(ts.id) || !seenT.Add(ts.id)) continue;
                        var st = new TriggerState { Spec = ts, Enabled = ts.enabled };
                        BuildZones(st);
                        Triggers.Add(st);
                    }
            }
        }

        LevelCrossingState MakeCrossing(LevelCrossingSpec cs)
        {
            var st = new LevelCrossingState { Spec = cs };
            foreach (var e in sc.Graph.AllEdges)
            {
                if (e.Virtual || e.BaseId != cs.edge) continue;
                float local = cs.offsetM - e.BaseStart;
                if (local < 0f || local > e.Length) continue;
                st.Edge = e; st.Pos = e.PosAt(local); st.Dir = e.DirAt(local);
                break;
            }
            if (st.Edge == null) st.Problem = "track '" + cs.edge + "' is not on this route";
            return st;
        }

        // The zone is given along the route-file edge; the game may have cut that edge into pieces (stations, crossovers), so find the pieces it covers.
        // A piece's hidden twin shares the same rails in the other direction, so the zone is also set on the twin (mirrored).
        void BuildZones(TriggerState t)
        {
            var sp = t.Spec;
            float a = sp.offsetM, b = sp.offsetM + Mathf.Max(5f, sp.lengthM);
            foreach (var e in sc.Graph.AllEdges)
            {
                if (e.BaseId != sp.edge) continue;
                float s0 = e.BaseStart, s1 = e.BaseStart + e.Length;
                float lo = Mathf.Max(a, s0), hi = Mathf.Min(b, s1);
                if (hi <= lo) continue;
                t.Zones.Add(new TrigZone { Edge = e, A = lo - s0, B = hi - s0 });
                if (e.Twin != null) t.Zones.Add(new TrigZone { Edge = e.Twin, A = e.Length - (hi - s0), B = e.Length - (lo - s0) });
            }
            if (t.Zones.Count == 0) t.Problem = "track '" + sp.edge + "' is not on this route";
        }

        // ---------------------------------------------------------------- every frame
        public void Update(float dt)
        {
            if (sc == null) return;
            try
            {
                foreach (var c in Crossings) { c.Purge(sc.ActiveTrains); c.Tick(dt); }
                RunPending();
                for (int i = 0; i < Triggers.Count; i++)
                {
                    var t = Triggers[i];
                    if (t.Problem != "") continue;
                    try { Scan(t); }
                    catch (Exception ex) { t.Problem = "error: " + ex.Message; GD.PrintErr("Trigger " + t.Spec.id + " stopped: " + ex); }
                }
            }
            catch (Exception ex) { GD.PrintErr("Triggers: " + ex.Message); }
        }

        bool Presence(TriggerState t, Train tr)
        {
            foreach (var z in t.Zones) if (RailTools.Occupies(tr, z.Edge, z.A, z.B)) return true;
            return false;
        }

        void Scan(TriggerState t)
        {
            // at the very start of a run a train may already stand inside a zone: that is not an arrival
            bool quiet = !t.Primed && sc.SimTime < 2f; t.Primed = true;
            bool clearMode = string.Equals(t.Spec.mode, "clear", StringComparison.OrdinalIgnoreCase);
            var trains = sc.ActiveTrains;
            for (int i = 0; i < trains.Count; i++)
            {
                var tr = trains[i];
                if (tr == null) continue;
                bool inside = Presence(t, tr), was = t.Inside.Contains(tr);
                if (inside == was) continue;
                if (inside) t.Inside.Add(tr); else t.Inside.Remove(tr);
                if (quiet) continue;
                if (inside != clearMode) TryFire(t, tr);       // enter: fires on arriving; clear: fires on leaving
            }
            if (t.Inside.Count > 0) t.Inside.RemoveWhere(x => !trains.Contains(x));
        }

        bool Matches(TriggerSpec sp, Train tr)
        {
            string who = (sp.train ?? "any").ToLowerInvariant();
            if (who == "player" && tr != sc.Train) return false;
            if (who == "ai" && tr == sc.Train) return false;
            if (!string.IsNullOrEmpty(sp.dir) && tr.FrontSeg.Edge.Dir != char.ToUpperInvariant(sp.dir[0])) return false;
            if (sp.minKmh > 0f && tr.Speed * 3.6f < sp.minKmh) return false;
            return true;
        }

        void TryFire(TriggerState t, Train tr)
        {
            if (!t.Enabled || t.Spent || !Matches(t.Spec, tr)) return;
            if (t.Spec.cooldownS > 0f && t.LastAt >= 0f && sc.SimTime - t.LastAt < t.Spec.cooldownS) return;
            FireNow(t, tr);
        }

        void FireNow(TriggerState t, Train tr)
        {
            var sp = t.Spec; float now = sc.SimTime;
            t.Count++; t.LastAt = now; t.LastClock = sc.ClockText(); t.LastBy = NameOf(tr);
            if (sp.once) t.Spent = true;
            AddLog(t.Label + " fired by " + t.LastBy);
            if (sp.actions == null) return;
            foreach (var a in sp.actions)
            {
                if (a == null) continue;
                if (a.delayS > 0f) pending.Add(new TrigPending { At = now + a.delayS, A = a, Tr = tr, Src = t });
                else RunAction(a, tr, t, 0);
            }
        }

        void RunPending()
        {
            if (pending.Count == 0) return;
            float now = sc.SimTime;
            var due = new List<TrigPending>();
            foreach (var p in pending) if (p.At <= now) due.Add(p);
            if (due.Count == 0) return;
            pending.RemoveAll(p => p.At <= now);
            foreach (var p in due) RunAction(p.A, p.Tr, p.Src, p.Tries);
        }

        void RunAction(TriggerActionSpec a, Train tr, TriggerState src, int tries)
        {
            if (a == null) return;
            string who = (a.who ?? "").ToLowerInvariant();
            if (tr != null && who == "player" && tr != sc.Train) return;
            if (tr != null && who == "ai" && tr == sc.Train) return;
            ActionHandler h;
            if (!handlers.TryGetValue((a.type ?? "").ToLowerInvariant(), out h)) { AddLog("Unknown action '" + a.type + "'"); return; }
            try { h(a, tr, src, tries); }
            catch (Exception ex) { AddLog("Action " + a.type + " failed: " + ex.Message); GD.PrintErr("Trigger action " + a.type + ": " + ex); }
        }

        // ---------------------------------------------------------------- public API
        public TriggerState Find(string id) { return Triggers.Find(x => x.Spec.id == id); }
        public LevelCrossingState FindCrossing(string id) { return Crossings.Find(x => x.Spec.id == id); }

        // Fire a trigger by hand (tests, or other game code). who may be null.
        public bool Fire(string id, Train who)
        {
            if (sc == null || depth >= 4) return false;
            var t = Find(id);
            if (t == null) return false;
            depth++;
            try { FireNow(t, who); } finally { depth--; }
            return true;
        }

        public void Enable(string id, bool on)
        {
            var t = Find(id);
            if (t == null) return;
            t.Enabled = on;
            if (on) t.Spent = false;
        }

        public void AddLog(string msg)
        {
            Log.Add((sc != null ? sc.ClockText() : "--:--:--") + "  " + msg);
            if (Log.Count > 60) Log.RemoveRange(0, Log.Count - 60);
        }

        string NameOf(Train tr)
        {
            if (tr == null) return "manual test";
            if (tr == sc.Train) return "your train";
            if (sc.Ai != null && sc.Ai.T == tr) return string.IsNullOrEmpty(sc.Ai.Name) ? "the opposing train" : sc.Ai.Name;
            foreach (var x in sc.Extras) if (x.T == tr) return string.IsNullOrEmpty(x.Name) ? "another train" : x.Name;
            return "a train";
        }

        string Fmt(string text, Train tr, TriggerState src)
        {
            return (text ?? "").Replace("{train}", NameOf(tr)).Replace("{trigger}", src != null ? src.Label : "").Replace("{time}", sc.ClockText());
        }

        // ---------------------------------------------------------------- actions
        void DoSignal(TriggerActionSpec a, Train tr, TriggerState src, int tries)
        {
            var s = sc.Graph.Signals.Find(x => x.Id == a.target);
            if (s == null) { AddLog("Signal " + a.target + " not found"); return; }
            string v = (a.value ?? "").ToLowerInvariant();
            bool toRed;
            if (v == "red" || v == "stop") toRed = true;
            else if (v == "green" || v == "clear" || v == "release") toRed = false;
            else { AddLog("Signal action '" + a.value + "' unknown (use red or green)"); return; }
            s.Red = toRed; s.Started = false; s.Timer = 0f;
            sc.Graph.UpdateAspects();
            AddLog("Signal " + s.Id + (toRed ? " set to red" : " cleared"));
            if (a.seconds > 0f)
                pending.Add(new TrigPending
                {
                    At = sc.SimTime + a.seconds, Tr = tr, Src = src,
                    A = new TriggerActionSpec { type = "signal", target = a.target, value = toRed ? "green" : "red" }
                });
        }

        void DoSwitch(TriggerActionSpec a, Train tr, TriggerState src, int tries)
        {
            TNode n = sc.Graph.Switches.Find(x => string.Equals(x.Name, a.target, StringComparison.OrdinalIgnoreCase) || x.Id == a.target);
            if (n == null) { AddLog("Switch " + a.target + " not found"); return; }
            int to = -1;
            for (int i = 0; i < n.Outs.Count; i++)
                if (string.Equals(n.PosLabel(i), a.value, StringComparison.OrdinalIgnoreCase)) { to = i; break; }
            if (to < 0 && int.TryParse(a.value ?? "", out int k) && k >= 0 && k < n.Outs.Count) to = k;
            if (to < 0) { AddLog("Switch position '" + a.value + "' unknown for " + n.Name); return; }
            if (n.Sel == to) return;
            string why = sc.SwitchBlockReason(n, to);
            if (why != null)
            {
                // a train is on it or too close: try again every 2 seconds for half a minute
                if (tries < 15) pending.Add(new TrigPending { At = sc.SimTime + 2f, A = a, Tr = tr, Src = src, Tries = tries + 1 });
                else AddLog("Switch " + n.Name + " stayed locked (" + why + ")");
                return;
            }
            n.Sel = to; sc.Graph.UpdateAspects(); SwitchesChanged();
            AddLog("Switch " + n.Name + " set " + n.SelLabel);
        }

        void DoMessage(TriggerActionSpec a, Train tr, TriggerState src, int tries)
        {
            Say(Fmt(a.text, tr, src), (a.value ?? "").ToLowerInvariant() != "bad");
        }

        void DoSound(TriggerActionSpec a, Train tr, TriggerState src, int tries)
        {
            if (!PlaySound(a.value ?? "")) AddLog("Sound '" + a.value + "' not played (unknown or still cooling down)");
        }

        void DoLog(TriggerActionSpec a, Train tr, TriggerState src, int tries)
        {
            AddLog(Fmt(a.text, tr, src));
        }

        void DoCrossing(TriggerActionSpec a, Train tr, TriggerState src, int tries)
        {
            var c = FindCrossing(a.target);
            if (c == null || c.Problem != "") { AddLog("Level crossing " + a.target + " is not available"); return; }
            string v = (a.value ?? "").ToLowerInvariant();
            if (v == "close") { bool was = c.Closed; c.Hold(tr); if (!was) AddLog(c.Label + ": lights flashing, gates closing"); }
            else if (v == "open") { c.Release(tr); if (!c.Closed) AddLog(c.Label + ": gates opening"); }
            else AddLog("Crossing action '" + a.value + "' unknown (use close or open)");
        }

        void DoScenario(TriggerActionSpec a, Train tr, TriggerState src, int tries)
        {
            string v = (a.value ?? "").ToLowerInvariant();
            if (v == "served")
            {
                var names = sc.ServedNames();
                if (!names.Contains(a.target)) { names.Add(a.target); sc.SetServed(names); }
                AddLog(a.target + " counted as served");
            }
            else if (v == "complete" || v == "fail")
            {
                if (sc.Ended) return;
                string msg = !string.IsNullOrEmpty(a.text) ? Fmt(a.text, tr, src) : (v == "complete" ? "Route complete" : "Scenario failed");
                int el = (int)sc.SimTime;
                sc.Ended = true; sc.EndMessage = msg + (v == "complete" ? "\nTrip time " + (el / 60) + ":" + (el % 60).ToString("00") : "");
                AddLog("Scenario ended: " + msg);
            }
            else AddLog("Scenario action '" + a.value + "' unknown (use served, complete or fail)");
        }

        void DoTrigger(TriggerActionSpec a, Train tr, TriggerState src, int tries)
        {
            var t = Find(a.target);
            if (t == null) { AddLog("Trigger " + a.target + " not found"); return; }
            string v = (a.value ?? "").ToLowerInvariant();
            if (v == "enable") Enable(a.target, true);
            else if (v == "disable") Enable(a.target, false);
            else if (v == "fire") Fire(a.target, tr);
            else AddLog("Trigger action '" + a.value + "' unknown (use enable, disable or fire)");
        }
    }
}
