using Godot;
using System.Collections.Generic;

namespace TNBCY
{
    // v5.82: reverse running (rules around it), a detector for a train ahead on the same line, and signal holds for the trains ahead.
    // v5.100: the Train Information panel follows the live traffic: "In Front Train" picks the nearest train ahead on the same line, and
    // "Opposite Train" picks the nearest train coming towards you on the other line, with its distance. When a train has passed or left
    // the game the row shows the next one that comes, or None / Clear.
    // v5.105: the two train rows are refreshed 5 times a second (not every frame) and the list of other trains is reused instead of rebuilt.
    public partial class Main
    {
        Scenario drvSc; float drvT; ulong drvInfoMs;
        readonly List<Train> drvOthers = new List<Train>();                                 // reused list of the computer trains (filled by DriveOthers)
        readonly Dictionary<TSignal, float> drvHeld = new Dictionary<TSignal, float>();      // sim seconds each signal has been held for a train ahead
        readonly HashSet<TSignal> drvNoted = new HashSet<TSignal>();                         // signals already announced to the driver

        // The piece of track that leads into e when backing up. Where several pieces end at the same node (a merge), the straight one with the same
        // direction of travel wins, preferring the one its switch is set to.
        TEdge DrivePrevEdge(TEdge e)
        {
            if (sc == null || e == null) return null;
            TEdge best = null; int bestScore = -1;
            foreach (var c in sc.Graph.AllEdges)
            {
                if (c == null || c == e || c.To != e.From) continue;
                int score = (c.Virtual == e.Virtual ? 16 : 0)
                    + (c.From.Outs.Count > 0 && c.From.Sel < c.From.Outs.Count && c.From.Outs[c.From.Sel] == c ? 8 : 0)
                    + (c.Dir == e.Dir ? 4 : 0) + (c.Turnout ? 0 : 2) + (c.Crossover ? 0 : 1);
                if (score > bestScore) { best = c; bestScore = score; }
            }
            return best;
        }

        // The computer trains. The returned list is reused: callers use it at once and never keep it.
        List<Train> DriveOthers()
        {
            var l = drvOthers; l.Clear();
            if (sc.AiTrain != null) l.Add(sc.AiTrain);
            foreach (var x in sc.ExtraTrains) l.Add(x);
            return l;
        }

        // every frame, after the simulation step
        void DriveUpdate(float dt)
        {
            if (sc == null) return;
            var T = sc.Train;
            if (drvSc != sc) { drvSc = sc; drvHeld.Clear(); drvNoted.Clear(); drvT = 1f; drvOppLock = null; drvOppNoneMs = 0UL; }
            if (T.PrevEdge == null) { T.PrevEdge = DrivePrevEdge; T.TrailKeep = 450f; }      // the player's train remembers 450 m of track behind it so it can back up
            if (T.BackStopped) { T.BackStopped = false; touch.Notch = 0; Toast("End of track behind - cannot reverse any further", false, 4f); }
            if (T.Phys.Dir < 0) { try { DriveReverseRules(T); } catch (System.Exception ex) { GD.PrintErr("Reverse rules stopped: " + ex.Message); } }
            drvT += dt;
            if (drvT >= .25f)
            {
                float step = drvT * sc.TimeScale; drvT = 0f;
                try { DriveHolds(step); } catch (System.Exception ex) { GD.PrintErr("Signal holds stopped: " + ex.Message); }
            }
        }

        // Backing up: a platform you ran past can be stopped at again, and a signal you backed behind counts as not passed yet.
        void DriveReverseRules(Train T)
        {
            var fe = T.FrontSeg.Edge; float off = T.FrontOffset; List<string> served = null;
            foreach (var st in sc.Graph.Stations)
            {
                if (!st.Done || !st.Stop || st.Edge != fe) continue;
                float d = st.Offset - off;
                if (d <= -40f || d >= 200f) continue;
                if (served == null) served = sc.ServedNames();
                if (!served.Contains(st.Name)) st.Done = false;
            }
            foreach (var s in sc.Graph.Signals)
                if (s.Passed && s.Edge == fe && off < s.Offset - 2f) s.Passed = false;
        }

        // Signal hold: a signal shows red while another train stands in the block beyond it (up to the next signal), so the train behind must wait.
        // The computer trains are all treated alike. Guard signals keep their own interlocking. A hold is lifted after 5 minutes so a stuck train can never lock a line for good.
        void DriveHolds(float step)
        {
            var others = DriveOthers(); bool changed = false;
            foreach (var s in sc.Graph.Signals)
            {
                if (s.Guard) continue;
                bool raw = false;
                foreach (var o in others) if (RailTools.BlockBusy(sc.Graph, s, o)) { raw = true; break; }
                float held; drvHeld.TryGetValue(s, out held);
                held = raw ? held + step : 0f;
                drvHeld[s] = held;
                bool hold = raw && held < 300f;
                if (hold != s.Blocked) { s.Blocked = hold; changed = true; }
                if (!hold) drvNoted.Remove(s);
                else if (!drvNoted.Contains(s) && sc.Train.FrontSeg.Edge == s.Edge)
                {
                    float ahead = s.Offset - sc.Train.FrontOffset;
                    if (ahead > 0f && ahead < 400f) { drvNoted.Add(s); Toast("Signal " + s.Id + " held at danger - train ahead", false, 4f); }
                }
            }
            if (changed) sc.Graph.UpdateAspects();
        }

        // where the rear of train o first lies on edge e (offset from the start of e); false when o is not on e
        static bool DriveRearOn(Train o, TEdge e, out float rear)
        {
            rear = 0f;
            if (o == null) return false;
            float tail = o.Odo - o.Length, head = o.Odo, best = 1e9f; bool found = false;
            foreach (var seg in o.Trail)
            {
                if (seg.Edge != e) continue;
                float s0 = seg.StartOdo, s1 = s0 + e.Length;
                float lo = System.Math.Max(tail, s0), hi = System.Math.Min(head, s1);
                if (hi < lo) continue;
                if (lo - s0 < best) best = lo - s0;
                found = true;
            }
            if (found) rear = best;
            return found;
        }

        // The nearest other train on the same line ahead of the front of the player's train, along the way the switches are set now.
        // dist = metres from our front to its rear. v5.100: it looks up to 8 km ahead (it was 5 km).
        Train DriveTrainAhead(out float dist)
        {
            dist = -1f;
            var T = sc.Train; var others = DriveOthers();
            if (others.Count == 0) return null;
            var e = T.FrontSeg.Edge; float acc = -T.FrontOffset;
            for (int hop = 0; hop < 40 && e != null && acc < 8000f; hop++)
            {
                Train best = null; float bestD = 1e9f;
                foreach (var o in others)
                {
                    if (o == null || o.Finished) continue;
                    float rear;
                    if (!DriveRearOn(o, e, out rear)) continue;
                    if (hop == 0 && rear < T.FrontOffset - 0.5f) continue;      // on this edge but behind us
                    float d = acc + rear;
                    if (d < bestD) { bestD = d; best = o; }
                }
                if (best != null) { dist = Mathf.Max(0f, bestD); return best; }
                acc += e.Length;
                e = e.To.Outs.Count > 0 ? e.To.Outs[e.To.Sel] : null;
            }
            return null;
        }

        // v5.117: the oncoming train shown in the "Opposite Train" row is LOCKED: the first oncoming train stays shown until its front has passed the
        // player's front, and only then does the row move to the next oncoming train behind it. Trains are ordered by how far ahead they are along the
        // player's direction of travel (not by straight-line distance), so the row can no longer jump between trains on curves.
        // dist = metres between the two fronts, measured across the ground (the two lines are separate tracks, so there is no single track path between them).
        Train drvOppLock; ulong drvOppNoneMs;

        // true while o is an oncoming train whose front is still ahead of ours; ahead = metres ahead along our direction, len = straight distance
        bool DriveOppValid(Train o, Vector3 pp, Vector3 pd, float headingLimit, out float ahead, out float len)
        {
            ahead = 0f; len = 0f;
            if (o == null || o.Finished) return false;
            Vector3 op, od;
            o.PointAt(o.Odo, out op, out od);
            od.Y = 0f;
            if (od.LengthSquared() < .0001f) return false;
            od = od.Normalized();
            if (od.Dot(pd) > headingLimit) return false;              // not heading towards us
            Vector3 d = op - pp; d.Y = 0f;
            ahead = d.Dot(pd); len = d.Length();
            return ahead >= -2f;                                       // below that its front is already behind our front: it has passed
        }

        Train DriveOppositeTrain(out float dist)
        {
            dist = -1f;
            var T = sc.Train; var others = DriveOthers();
            if (others.Count == 0) { drvOppLock = null; return null; }
            Vector3 pp, pd;
            T.PointAt(T.Odo, out pp, out pd);
            pd.Y = 0f;
            if (pd.LengthSquared() < .0001f) return null;
            pd = pd.Normalized();
            float lockAhead = 1e9f, lockLen = 0f;
            if (drvOppLock != null && !(others.Contains(drvOppLock) && DriveOppValid(drvOppLock, pp, pd, -0.1f, out lockAhead, out lockLen))) drvOppLock = null;
            Train best = null; float bestAhead = 1e9f, bestLen = 0f;
            foreach (var o in others)
            {
                if (o == drvOppLock) continue;
                float ahead, len;
                if (!DriveOppValid(o, pp, pd, -0.3f, out ahead, out len)) continue;
                if (ahead < bestAhead) { bestAhead = ahead; bestLen = len; best = o; }
            }
            // keep the locked train unless another one is clearly closer (more than 100 m nearer along the line)
            if (best != null && (drvOppLock == null || bestAhead < lockAhead - 100f)) { drvOppLock = best; lockLen = bestLen; }
            if (drvOppLock != null) dist = lockLen;
            return drvOppLock;
        }

        void DriveTrainLabel(Train t, out string no, out string name)
        {
            no = ""; name = "Train";
            if (sc.AiTrain == t) { no = hudAiNo; if (!string.IsNullOrEmpty(hudAiName)) name = hudAiName; return; }
            foreach (var x in sc.Extras)
                if (x.T == t)
                {
                    if (x.Option != null && x.Option.trainNumber > 0) no = x.Option.trainNumber.ToString("D5");
                    if (!string.IsNullOrEmpty(x.Name)) name = x.Name;
                    return;
                }
        }

        // fills the "In Front Train" row of the Train Information panel (called after HudUpdatePanels)
        void DriveFrontInfoCore()
        {
            if (hudTrainInfo == null || sc == null) return;
            hudTrainInfo.FrontNo = ""; hudTrainInfo.FrontName = ""; hudTrainInfo.FrontDist = -1f;
            try
            {
                if (sc.Train.Phys.Dir < 0) { hudTrainInfo.FrontTrain = "Reversing"; return; }
                float dist; var ahead = DriveTrainAhead(out dist);
                if (ahead == null) { hudTrainInfo.FrontTrain = "Clear"; return; }
                string no, nm; DriveTrainLabel(ahead, out no, out nm);
                hudTrainInfo.FrontNo = no; hudTrainInfo.FrontName = nm; hudTrainInfo.FrontDist = dist; hudTrainInfo.FrontTrain = nm;
            }
            catch (System.Exception) { hudTrainInfo.FrontTrain = "Clear"; }
        }

        // v5.100: fills the "Opposite Train" row: the nearest oncoming train with its number, name, line and distance (None when no train is coming)
        void DriveOppositeInfo()
        {
            if (hudTrainInfo == null || sc == null) return;
            hudTrainInfo.OppositeDist = -1f;
            try
            {
                float dist; var o = DriveOppositeTrain(out dist);
                ulong now = Time.GetTicksMsec();
                if (o == null)
                {
                    // v5.117: "None" only shows after a full second without an oncoming train, so a short gap can never flicker the row
                    if (drvOppNoneMs == 0UL) drvOppNoneMs = now;
                    if (now - drvOppNoneMs >= 1000UL) { hudTrainInfo.OppositeNo = ""; hudTrainInfo.OppositeName = ""; hudTrainInfo.OppositeLine = ""; }
                    return;
                }
                drvOppNoneMs = 0UL;
                string no, nm; DriveTrainLabel(o, out no, out nm);
                hudTrainInfo.OppositeNo = no; hudTrainInfo.OppositeName = nm;
                hudTrainInfo.OppositeLine = o.FrontSeg.Edge.Dir == 'U' ? "UP" : "DOWN";
                hudTrainInfo.OppositeDist = dist;
            }
            catch (System.Exception) { }
        }

        // called every frame after HudUpdatePanels: both train rows of the Train Information panel.
        // v5.105: the scan walks up to 8 km of track, so it runs 5 times a second; the rows keep their last values in between.
        void DriveFrontInfo()
        {
            ulong now = Time.GetTicksMsec();
            if (now - drvInfoMs < 200UL) return;
            drvInfoMs = now;
            DriveFrontInfoCore();
            DriveOppositeInfo();
        }
    }
}
