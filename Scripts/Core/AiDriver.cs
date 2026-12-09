using Godot;
using System.Collections.Generic;

namespace TNBCY
{
    // Computer driver for the AI trains: obeys speed limits, signals (red = stop, yellow = slow), stops at platforms,
    // and (v5.39) stays behind any other train that stands or runs on the track ahead.
    public class AiDriver
    {
        public readonly Train T;
        readonly TrackGraph g;
        readonly float defaultLimit;
        float departAt, dwell;
        public float DepartAt { get { return departAt; } set { departAt = value; } }
        public float Dwell { get { return dwell; } set { dwell = value; } }
        public string Status = "waiting";

        // v5.39: extra AI trains (every timetable service except the player's train and the first AI train)
        public string Name = "";                       // service name
        public TrainOption Option;                     // the timetable service this driver runs
        public bool Legacy = true;                     // the first AI train keeps sharing TStation.Served with the controller; extra trains keep their own list
        public bool Retired;                           // an extra train that has finished its service leaves the game
        public string FinalBase = "";                  // station (without platform) where the service ends
        public float RetireAfterS = 120f;              // how long the train stands at its last station before it leaves the game
        public readonly HashSet<TStation> Served = new HashSet<TStation>();
        public List<Train> Others;                     // every train in the game (shared list, includes this one)

        const float A = 0.30f;     // planning deceleration, m/s^2 (a bit gentler than the real brake)

        public AiDriver(Train t, TrackGraph graph, float departAfter, float defLimitKmh)
        { T = t; g = graph; departAt = departAfter; defaultLimit = defLimitKmh; }

        float Limit(TEdge e) { return (e.LimitKmh > 0f ? e.LimitKmh : defaultLimit) / 3.6f; }
        static float StopSpeed(float d) { return d <= 0f ? 0f : Mathf.Sqrt(2f * A * d); }
        static float LimitAt(float vLim, float d) { return Mathf.Sqrt(vLim * vLim + 2f * A * Mathf.Max(d, 0f)); }

        void Hold() { T.Phys.Throttle = 0f; T.Phys.BrakeHandle = 1f; }

        bool IsServed(TStation st) { return Served.Contains(st) || (Legacy && st.Served); }
        void MarkServed(TStation st) { Served.Add(st); if (Legacy) st.Served = true; }

        // true when the front of the train stands at the stop mark of the station where its service ends
        bool AtFinalStop()
        {
            if (FinalBase.Length == 0) return false;
            var e = T.FrontSeg.Edge; float off = T.FrontOffset;
            foreach (var st in g.Stations)
                if (st.Edge == e && st.Stop && Mathf.Abs(st.Offset - off) < 40f && RailTools.BaseName(st.Name) == FinalBase) return true;
            return false;
        }

        public void Update(float dt, float simTime)
        {
            var P = T.Phys;
            if (Retired) { Hold(); return; }
            if (T.Finished) { Hold(); Status = "finished"; return; }
            if (simTime < departAt) { Hold(); Status = "waiting at origin"; return; }
            if (dwell > 0f)
            {
                dwell -= dt; Hold(); Status = "at platform";
                if (dwell <= 0f && !Legacy && AtFinalStop()) { Retired = true; Status = "service ended"; }
                return;
            }

            float v = P.Speed;
            var e = T.FrontSeg.Edge;
            float acc = -T.FrontOffset;
            float target = Limit(e);
            TStation arriving = null; float arriveD = 0f;
            float lead = 15f + v * 3f;                       // brake early: the air brake builds up slowly
            float look = v * v / (2f * A) + 250f;            // how far ahead another train matters

            for (int hop = 0; hop < 6 && e != null && acc < 3000f; hop++)
            {
                if (hop > 0) target = Mathf.Min(target, LimitAt(Limit(e), acc));
                foreach (var sg in g.Signals)
                {
                    if (sg.Edge != e) continue;
                    float d = acc + sg.Offset;
                    if (d < 0f) continue;
                    if (sg.Aspect == 2) target = Mathf.Min(target, StopSpeed(d - lead));
                    else if (sg.Aspect == 1) target = Mathf.Min(target, LimitAt(60f / 3.6f, d - 20f));
                }
                foreach (var st in g.Stations)
                {
                    if (st.Edge != e || !st.Stop || IsServed(st)) continue;
                    float d = acc + st.Offset;
                    if (d < -8f) { MarkServed(st); continue; }
                    target = Mathf.Min(target, StopSpeed(d - 4f - v * 1.5f));
                    if (arriving == null || d < arriveD) { arriving = st; arriveD = d; }
                }
                // another train on the track ahead: stop well behind its rear
                if (Others != null && acc < look)
                {
                    float x0 = hop == 0 ? T.FrontOffset + 1f : 0f;
                    float x1 = Mathf.Min(e.Length, look - acc);
                    for (float x = x0; x < x1; x += 15f)
                    {
                        float xb = Mathf.Min(x + 15f, x1);
                        bool hit = false;
                        foreach (var o in Others)
                        {
                            if (o == null || o == T) continue;
                            if (RailTools.Occupies(o, e, x, xb)) { hit = true; break; }
                        }
                        if (hit) { target = Mathf.Min(target, StopSpeed(acc + x - 40f - v * 1.0f)); break; }
                    }
                }
                var n = e.To; acc += e.Length;
                if (n.Outs.Count == 0) { target = Mathf.Min(target, StopSpeed(acc - 8f - v * 1.5f)); break; }
                e = T.PickNext(n);       // the same choice the train itself makes (never a crossover)
            }

            if (arriving != null && arriveD < 25f && v < 0.4f)
            {
                MarkServed(arriving); dwell = arriving.Dwell; Hold(); Status = "at " + arriving.Name;
                if (!Legacy && FinalBase.Length > 0 && RailTools.BaseName(arriving.Name) == FinalBase) dwell += RetireAfterS;
                return;
            }

            float err = target - v;
            if (err > 0.5f) { P.Throttle = Mathf.Clamp(err / 4f, 0.2f, 1f); P.BrakeHandle = 0f; Status = "running"; }
            else if (err < -0.5f) { P.Throttle = 0f; P.BrakeHandle = Mathf.Clamp(-err / 3f, 0.2f, 1f); Status = "braking"; }
            else { P.Throttle = 0.15f; P.BrakeHandle = 0f; Status = "running"; }
        }
    }
}
