using Godot;
using System.Collections.Generic;

namespace TNBCY
{
    // The control room: the autopilot switch, what the controller is doing with the other train and with yours, the live traffic board and its log.
    public class ControlRoomModule : ControllerModule
    {
        public override string Id { get { return "room"; } }
        public override string Title { get { return "CONTROL ROOM"; } }
        public override string Hint
        {
            get { return "The controller runs the other trains by itself: it starts them on time, makes them stop at or skip stations, picks their track and platform and holds them at red signals. It looks minutes ahead for trains that would meet on the same track, lets the more important train go first and finds you a free platform before every station."; }
        }

        public override void Build(VBoxContainer host, ControllerContext ctx)
        {
            var d = ctx.Dispatch; var store = ctx.Schedules; var sc = ctx.Sc;
            if (d == null || store == null) { host.AddChild(CcUi.Notice("The controller is not available.")); return; }

            VBoxContainer v; var card = CcUi.Card(out v); host.AddChild(card);
            var top = new HBoxContainer { MouseFilter = Control.MouseFilterEnum.Pass };
            top.AddThemeConstantOverride("separation", 14); v.AddChild(top);
            top.AddChild(CcUi.Text("AUTOPILOT", 24, Colors.White, true));
            bool on = d.Autopilot;
            var state = Ui.MakeLabel(on ? "ON" : "OFF", 24, on ? CcUi.Good : CcUi.Bad, true, HorizontalAlignment.Right);
            state.CustomMinimumSize = new Vector2(100, 0); top.AddChild(state);
            v.AddChild(CcUi.Text(on ? "The controller is guiding the trains." : "Off: the other train drives itself as before, and no platform is chosen for you.", 17, Ui.Dim));
            var toggle = CcUi.Btn(on ? "TURN OFF" : "TURN ON", !on, 190); v.AddChild(toggle);
            toggle.Pressed += () =>
            {
                d.Autopilot = !d.Autopilot; store.SetAutopilot(d.Autopilot);
                ctx.Say(d.Autopilot ? "Autopilot on" : "Autopilot off", true); ctx.Rebuild();
            };

            if (sc == null)
            {
                host.AddChild(CcUi.Notice("Start a drive to see the controller at work: the other train, platforms and signals."));
                return;
            }

            // ---- the other train
            VBoxContainer av; var aiCard = CcUi.Card(out av); host.AddChild(aiCard);
            av.AddChild(CcUi.Text("OTHER TRAIN", 20, Ui.Gold, true));
            if (sc.Ai == null) av.AddChild(CcUi.Text("There is no other train on this route.", 18, Ui.Dim));
            else
            {
                var e = d.AiEntry;
                string num = e != null && e.trainNumber > 0 ? e.trainNumber.ToString("D5") + "   " : "";
                av.AddChild(CcUi.Text(num + d.AiName.ToUpperInvariant(), 22, Colors.White, true));
                if (e != null) av.AddChild(CcUi.Text(e.origin + "  →  " + e.destination, 18, Ui.GoldHi, true));
                av.AddChild(CcUi.Text("Status: " + (d.AiNote != null ? d.AiNote : sc.Ai.Status), 18, d.AiNote != null ? CcUi.Warn : Ui.Ink));
                av.AddChild(CcUi.Text("Next: " + d.AiPlanText(), 18, Ui.Ink));
                if (e != null && store.HasTimetable(e))
                    av.AddChild(CcUi.Text("Timetable: departs " + store.DepartureText(e) + (e.stops != null && e.stops.Count > 0 ? "   ·   stops at " + StopNames(e) : ""), 16, Ui.Dim));
                else av.AddChild(CcUi.Text("No timetable: it leaves a minute after you and stops at every station.", 16, Ui.Dim));
            }

            // ---- your train
            VBoxContainer pv; var plCard = CcUi.Card(out pv); host.AddChild(plCard);
            pv.AddChild(CcUi.Text("YOUR TRAIN", 20, Ui.Gold, true));
            pv.AddChild(CcUi.Text(d.PlayerName.ToUpperInvariant(), 22, Colors.White, true));
            pv.AddChild(CcUi.Text("Next: " + d.PlayerPlanText(), 18, Ui.Ink));

            // ---- v5.90: live traffic: every train on the route
            VBoxContainer tv; var trCard = CcUi.Card(out tv); host.AddChild(trCard);
            tv.AddChild(CcUi.Text("LIVE TRAFFIC", 20, Ui.Gold, true));
            var tp = d.Traffic;
            if (tp == null || tp.Trains.Count == 0) tv.AddChild(CcUi.Text("No trains tracked yet.", 16, Ui.Dim));
            else
            {
                foreach (var t in tp.Trains)
                {
                    Color col = t.Stalled ? CcUi.Bad : (t.HoldNote.Length > 0 ? CcUi.Warn : Ui.Ink);
                    tv.AddChild(CcUi.Text(t.Name.ToUpperInvariant() + (t.IsPlayer ? "  (you)" : ""), 18, Colors.White, true));
                    tv.AddChild(CcUi.Text(t.Category + "  ·  priority " + t.Eff.ToString("0") + "  ·  " + Mathf.RoundToInt(t.Speed * 3.6f) + " km/h  ·  " + t.Status + "  ·  " + t.Place, 15, col));
                    if (t.HoldNote.Length > 0) tv.AddChild(CcUi.Text(t.HoldNote, 15, CcUi.Warn));
                }
                tv.AddChild(CcUi.Text("Conflicts predicted so far: " + tp.ConflictsSeen + "   ·   stalled trains: " + tp.Stalls + "   ·   ways round found: " + tp.Detours, 15, Ui.Dim));
            }
            var refresh = CcUi.Btn("REFRESH", false, 170); tv.AddChild(refresh);
            refresh.Pressed += () => ctx.Rebuild();

            // ---- v5.90: conflicts the controller sees coming
            VBoxContainer cv; var cfCard = CcUi.Card(out cv); host.AddChild(cfCard);
            cv.AddChild(CcUi.Text("PREDICTED CONFLICTS", 20, Ui.Gold, true));
            if (tp == null || tp.Conflicts.Count == 0) cv.AddChild(CcUi.Text("None: no two trains are heading for the same track.", 16, Ui.Dim));
            else
                foreach (var c in tp.Conflicts)
                {
                    cv.AddChild(CcUi.Text(c.Describe(), 16, CcUi.Warn));
                    cv.AddChild(CcUi.Text("Priority " + c.Winner.Eff.ToString("0") + " (" + c.Winner.Category + ") against " + c.Loser.Eff.ToString("0") + " (" + c.Loser.Category + ")", 14, Ui.Dim));
                }

            // ---- log
            VBoxContainer lv; var logCard = CcUi.Card(out lv); host.AddChild(logCard);
            lv.AddChild(CcUi.Text("CONTROLLER LOG", 20, Ui.Gold, true));
            if (d.Log.Count == 0) lv.AddChild(CcUi.Text("Nothing yet.", 16, Ui.Dim));
            else
            {
                var lines = new List<string>();
                for (int i = d.Log.Count - 1; i >= 0 && lines.Count < 14; i--) lines.Add(d.Log[i]);
                lv.AddChild(CcUi.Text(string.Join("\n", lines), 15, Ui.Ink));
            }
        }

        static string StopNames(ScheduleEntry e)
        {
            var names = new List<string>();
            foreach (var s in e.stops) names.Add(RailTools.BaseName(s.station));
            return string.Join(", ", names);
        }
    }
}
