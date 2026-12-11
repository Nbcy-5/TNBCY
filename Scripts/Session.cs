using Godot;
using System.Collections.Generic;
using System.Text.Json;
using System.Threading.Tasks;

namespace TNBCY
{
    public class SessTrain
    {
        public List<string> edges = new List<string>(); public List<float> starts = new List<float>();
        public float odo, speed, throttle, brakeHandle, brakeLevel; public bool emergency;
    }
    public class SessSignal { public string id = ""; public bool red, started, passed; public float timer; }

    public class SessionData
    {
        public int version = 1;
        public string route = "", consist = "", title = "", sub = "", clock = "", saved = "";
        public float simTime, aiDwell;
        public SessTrain player = new SessTrain(), ai;
        public Dictionary<string, int> switches = new Dictionary<string, int>();
        public List<SessSignal> signals = new List<SessSignal>();
        public List<bool> stDone = new List<bool>(), stServed = new List<bool>();
        public List<string> served = new List<string>();
        public int notch, brakeStep, reverser; public bool panto, breaker;
        // v5.39: the extra AI trains (older sessions have none)
        public List<SessTrain> extras = new List<SessTrain>();
        public List<float> extraDwell = new List<float>();
        public List<bool> extraRetired = new List<bool>();
        public List<List<int>> extraServed = new List<List<int>>();
    }

    // Saves the running game to user://session.json so "Resume session" can carry on exactly where you stopped.
    public static class Session
    {
        const string FilePath = "user://session.json";
        static readonly JsonSerializerOptions Opt = new JsonSerializerOptions { IncludeFields = true, PropertyNameCaseInsensitive = true };
        static Task writer = Task.CompletedTask;      // performance: the file is written off the game thread, one write after another

        // waits for a write still in progress, so reading and deleting always see the finished file
        static void Flush() { try { writer.Wait(2000); } catch (System.Exception ex) { GD.PrintErr("Session write failed: " + ex.Message); } }

        public static bool Exists() { Flush(); return Godot.FileAccess.FileExists(FilePath); }

        public static void Delete()
        {
            if (!Exists()) return;
            using (var d = DirAccess.Open("user://")) { if (d != null) d.Remove("session.json"); }
        }

        public static void Save(SessionData d)
        {
            try
            {
                string json = JsonSerializer.Serialize(d, Opt);      // made here, while the game state cannot change
                writer = writer.ContinueWith(_ => Write(json), TaskScheduler.Default);
            }
            catch (System.Exception ex) { GD.PrintErr("Session save failed: " + ex.Message); }
        }

        static void Write(string json)
        {
            try
            {
                using var f = Godot.FileAccess.Open(FilePath, Godot.FileAccess.ModeFlags.Write);
                if (f == null) return;
                f.StoreString(json);
            }
            catch (System.Exception ex) { GD.PrintErr("Session save failed: " + ex.Message); }
        }

        public static SessionData Load()
        {
            try
            {
                if (!Exists()) return null;
                using var f = Godot.FileAccess.Open(FilePath, Godot.FileAccess.ModeFlags.Read);
                if (f == null) return null;
                var d = JsonSerializer.Deserialize<SessionData>(f.GetAsText(), Opt);
                return (d != null && d.version == 1 && d.player != null && d.player.edges.Count > 0) ? d : null;
            }
            catch (System.Exception ex) { GD.PrintErr("Session load failed: " + ex.Message); return null; }
        }

        static SessTrain CaptureTrain(Train t)
        {
            var s = new SessTrain { odo = t.Odo, speed = t.Phys.Speed, throttle = t.Phys.Throttle, brakeHandle = t.Phys.BrakeHandle, brakeLevel = t.Phys.BrakeLevel, emergency = t.Phys.Emergency };
            foreach (var seg in t.Trail) { s.edges.Add(seg.Edge.Id); s.starts.Add(seg.StartOdo); }
            return s;
        }

        public static SessionData Capture(Scenario sc, TouchControls t, string route, string consist, string consistName, string routeName)
        {
            var d = new SessionData { route = route, consist = consist, simTime = sc.SimTime, title = consistName, sub = routeName, clock = sc.ClockText(), saved = Time.GetDatetimeStringFromSystem(false, true) };
            d.player = CaptureTrain(sc.Train);
            if (sc.Ai != null) { d.ai = CaptureTrain(sc.Ai.T); d.aiDwell = sc.Ai.Dwell; }
            foreach (var x in sc.Extras)
            {
                d.extras.Add(CaptureTrain(x.T)); d.extraDwell.Add(x.Dwell); d.extraRetired.Add(x.Retired);
                var idx = new List<int>();
                for (int i = 0; i < sc.Graph.Stations.Count; i++) if (x.Served.Contains(sc.Graph.Stations[i])) idx.Add(i);
                d.extraServed.Add(idx);
            }
            foreach (var n in sc.Graph.Switches) d.switches[n.Id] = n.Sel;
            foreach (var s in sc.Graph.Signals) d.signals.Add(new SessSignal { id = s.Id, red = s.Red, started = s.Started, passed = s.Passed, timer = s.Timer });
            foreach (var st in sc.Graph.Stations) { d.stDone.Add(st.Done); d.stServed.Add(st.Served); }
            d.served = sc.ServedNames();
            d.notch = t.Notch; d.brakeStep = t.BrakeStep; d.reverser = t.Reverser; d.panto = t.PantoUp; d.breaker = t.Breaker;
            return d;
        }

        // true when every edge the saved train used still exists in this route (checked before anything is changed)
        static bool TrainFits(Scenario sc, SessTrain s)
        {
            if (s == null || s.edges.Count == 0 || s.edges.Count != s.starts.Count) return false;
            foreach (var id in s.edges) if (sc.Graph.EdgeById(id) == null) return false;      // v5.29: includes the hidden reverse-direction edges of a limit
            return true;
        }

        static bool RestoreTrain(Scenario sc, Train T, SessTrain s)
        {
            if (s == null || s.edges.Count == 0 || s.edges.Count != s.starts.Count) return false;
            var trail = new List<PathSeg>();
            for (int i = 0; i < s.edges.Count; i++)
            {
                TEdge e = sc.Graph.EdgeById(s.edges[i]); if (e == null) return false;
                trail.Add(new PathSeg { Edge = e, StartOdo = s.starts[i] });
            }
            for (int i = 0; i + 1 < trail.Count; i++) trail[i].Edge.To.PassedOdo = trail[i + 1].StartOdo;
            T.Restore(trail, s.odo);
            var P = T.Phys; P.Speed = s.speed; P.Throttle = s.throttle; P.BrakeHandle = s.brakeHandle; P.BrakeLevel = s.brakeLevel; P.Emergency = s.emergency;
            return true;
        }

        // false = the saved data does not fit this route any more (the caller then starts fresh)
        public static bool Restore(Scenario sc, SessionData d, TouchControls t)
        {
            try
            {
                if (d.signals.Count != sc.Graph.Signals.Count || d.stDone.Count != sc.Graph.Stations.Count || d.stServed.Count != sc.Graph.Stations.Count) return false;
                // check that everything fits BEFORE changing the running game, so a failed restore leaves a clean new run
                if (!TrainFits(sc, d.player)) return false;
                if (sc.Ai != null && d.ai != null && !TrainFits(sc, d.ai)) return false;
                for (int i = 0; i < d.signals.Count; i++) if (sc.Graph.Signals[i].Id != d.signals[i].id) return false;
                // v5.39: the extra AI trains are restored only when the saved run had the same ones; otherwise they simply start fresh
                bool extrasFit = d.extras != null && d.extras.Count == sc.Extras.Count && d.extraDwell.Count == d.extras.Count && d.extraRetired.Count == d.extras.Count && d.extraServed.Count == d.extras.Count;
                if (extrasFit) for (int i = 0; i < d.extras.Count; i++) if (!TrainFits(sc, d.extras[i])) { extrasFit = false; break; }
                if (!RestoreTrain(sc, sc.Train, d.player)) return false;
                if (sc.Ai != null && d.ai != null) { if (!RestoreTrain(sc, sc.Ai.T, d.ai)) return false; sc.Ai.Dwell = d.aiDwell; }
                if (extrasFit)
                    for (int i = 0; i < sc.Extras.Count; i++)
                    {
                        var x = sc.Extras[i];
                        if (!RestoreTrain(sc, x.T, d.extras[i])) continue;
                        x.Dwell = d.extraDwell[i];
                        foreach (var si in d.extraServed[i]) if (si >= 0 && si < sc.Graph.Stations.Count) x.Served.Add(sc.Graph.Stations[si]);
                        if (d.extraRetired[i]) { x.Retired = true; sc.ActiveTrains.Remove(x.T); }
                    }
                foreach (var n in sc.Graph.Switches) { int v; if (d.switches.TryGetValue(n.Id, out v) && v >= 0 && v < n.Outs.Count) n.Sel = v; }
                for (int i = 0; i < d.signals.Count; i++)
                {
                    var s = sc.Graph.Signals[i]; var x = d.signals[i]; if (s.Id != x.id) return false;
                    s.Red = x.red; s.Started = x.started; s.Passed = x.passed; s.Timer = x.timer;
                }
                for (int i = 0; i < d.stDone.Count; i++) { sc.Graph.Stations[i].Done = d.stDone[i]; sc.Graph.Stations[i].Served = d.stServed[i]; }
                sc.SimTime = d.simTime; sc.SetServed(d.served);
                sc.Graph.UpdateAspects();
                t.Notch = d.notch; t.BrakeStep = d.brakeStep; t.Reverser = d.reverser; t.PantoUp = d.panto; t.Breaker = d.breaker;
                t.Emergency = sc.Train.Phys.Emergency;
                return true;
            }
            catch (System.Exception ex) { GD.PrintErr("Session restore failed: " + ex.Message); return false; }
        }
    }
}
