using Godot;
using System.Collections.Generic;

namespace TNBCY
{
    // Triggers: a live view of every trigger zone and level crossing of the route (Data/triggers.json).
    // The zones are invisible in the game; this is the only place they are shown.
    public class TriggerModule : ControllerModule
    {
        public override string Id { get { return "triggers"; } }
        public override string Title { get { return "TRIGGERS"; } }
        public override string Hint { get { return "Invisible zones on the track. When a train reaches one, it can change signals and switches, close level crossings, play sounds and messages, or start other triggers. They are set in Data/triggers.json. Tap REFRESH to update this screen."; } }

        static string ActionText(TriggerActionSpec a)
        {
            string s = a.type;
            if (!string.IsNullOrEmpty(a.target)) s += " " + a.target;
            if (!string.IsNullOrEmpty(a.value) && a.type != "message") s += " " + a.value;
            if (a.delayS > 0f) s += " (after " + Mathf.RoundToInt(a.delayS) + " s)";
            return s;
        }

        static string WhenText(TriggerSpec sp)
        {
            string when = string.Equals(sp.mode, "clear", System.StringComparison.OrdinalIgnoreCase) ? "when the train has cleared it" : "when a train arrives";
            string who = (sp.train ?? "any").ToLowerInvariant() == "player" ? "your train only" : ((sp.train ?? "any").ToLowerInvariant() == "ai" ? "computer trains only" : "any train");
            string dir = string.IsNullOrEmpty(sp.dir) ? "" : (char.ToUpperInvariant(sp.dir[0]) == 'D' ? "  ·  Down direction" : "  ·  Up direction");
            return when + "  ·  " + who + dir + (sp.once ? "  ·  once" : "");
        }

        public override void Build(VBoxContainer host, ControllerContext ctx)
        {
            var sc = ctx.Sc; var tg = ctx.Triggers;
            if (sc == null || tg == null || !tg.Active) { host.AddChild(CcUi.Notice("Triggers are shown here during a drive.")); return; }

            int armed = 0;
            foreach (var t in tg.Triggers) if (t.Enabled && t.Problem == "") armed++;
            var top = CcUi.Flow(); host.AddChild(top);
            top.AddChild(Ui.MakeLabel(tg.Triggers.Count + " triggers  ·  " + armed + " switched on  ·  " + tg.Crossings.Count + " level crossings", 20, Colors.White, true));
            var refresh = CcUi.Btn("REFRESH", false, 160); top.AddChild(refresh);
            refresh.Pressed += () => ctx.Rebuild();

            if (tg.Crossings.Count > 0) host.AddChild(Ui.MakeLabel("LEVEL CROSSINGS", 22, Ui.Gold, true));
            foreach (var c in tg.Crossings)
            {
                var cc = c;
                HBoxContainer h; var row = CcUi.Row(out h); host.AddChild(row);
                var info = new VBoxContainer { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill, MouseFilter = Control.MouseFilterEnum.Pass };
                h.AddChild(info);
                info.AddChild(Ui.MakeLabel(cc.Label, 24, Colors.White, true));
                info.AddChild(CcUi.Text(cc.Spec.edge + " at " + Mathf.RoundToInt(cc.Spec.offsetM) + " m  ·  " + cc.Holders.Count + " train(s) holding it closed", 15, Ui.Dim));
                string st; Color col;
                if (cc.Problem != "") { st = "NO TRACK"; col = CcUi.Bad; }
                else if (cc.Closed && cc.Level >= .99f) { st = "CLOSED"; col = CcUi.Bad; }
                else if (cc.Closed) { st = "CLOSING"; col = CcUi.Warn; }
                else if (cc.Level > .01f) { st = "OPENING"; col = CcUi.Warn; }
                else { st = "OPEN"; col = CcUi.Good; }
                var state = Ui.MakeLabel(st, 20, col, true, HorizontalAlignment.Right);
                state.CustomMinimumSize = new Vector2(130, 0); state.VerticalAlignment = VerticalAlignment.Center; h.AddChild(state);
                if (cc.Problem == "")
                {
                    var close = CcUi.Btn("CLOSE", false, 110); h.AddChild(close);
                    close.Pressed += () => { cc.Hold(null); tg.AddLog(cc.Label + ": closed by hand"); ctx.Say(cc.Label + " closing", true); ctx.Rebuild(); };
                    var open = CcUi.Btn("OPEN", false, 110); h.AddChild(open);
                    open.Pressed += () => { cc.Release(null); tg.AddLog(cc.Label + ": opened by hand"); ctx.Say(cc.Label + " opening", true); ctx.Rebuild(); };
                }
            }

            if (tg.Triggers.Count > 0) host.AddChild(Ui.MakeLabel("TRIGGER ZONES", 22, Ui.Gold, true));
            foreach (var t in tg.Triggers)
            {
                var tt = t; var sp = t.Spec;
                HBoxContainer h; var row = CcUi.Row(out h); host.AddChild(row);
                var info = new VBoxContainer { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill, MouseFilter = Control.MouseFilterEnum.Pass };
                h.AddChild(info);
                info.AddChild(Ui.MakeLabel(tt.Label, 24, Colors.White, true));
                info.AddChild(CcUi.Text(sp.edge + " at " + Mathf.RoundToInt(sp.offsetM) + " m  ·  " + Mathf.RoundToInt(sp.lengthM) + " m zone  ·  " + WhenText(sp), 15, Ui.Dim));
                var acts = new List<string>();
                if (sp.actions != null) foreach (var a in sp.actions) if (a != null) acts.Add(ActionText(a));
                info.AddChild(CcUi.Text("Does: " + (acts.Count > 0 ? string.Join("  ·  ", acts) : "nothing"), 15, Ui.Dim));
                if (tt.Problem != "") info.AddChild(CcUi.Text(tt.Problem, 15, CcUi.Bad, true));
                else if (tt.Count > 0) info.AddChild(CcUi.Text("Last fired " + tt.LastClock + " by " + tt.LastBy + "  ·  " + tt.Count + " time(s)", 15, CcUi.Good));

                string st; Color col;
                if (tt.Problem != "") { st = "NOT USABLE"; col = CcUi.Bad; }
                else if (!tt.Enabled) { st = "OFF"; col = Ui.Dim; }
                else if (tt.Spent) { st = "USED"; col = Ui.Dim; }
                else if (tt.Occupied) { st = "TRAIN INSIDE"; col = CcUi.Warn; }
                else { st = "READY"; col = CcUi.Good; }
                var state = Ui.MakeLabel(st, 20, col, true, HorizontalAlignment.Right);
                state.CustomMinimumSize = new Vector2(150, 0); state.VerticalAlignment = VerticalAlignment.Center; h.AddChild(state);
                if (tt.Problem == "")
                {
                    var toggle = CcUi.Btn(tt.Enabled ? "SWITCH OFF" : "SWITCH ON", false, 150); h.AddChild(toggle);
                    toggle.Pressed += () => { tg.Enable(sp.id, !tt.Enabled); ctx.Say(tt.Label + (tt.Enabled ? " switched on" : " switched off"), true); ctx.Rebuild(); };
                    var test = CcUi.Btn("TEST", false, 100); h.AddChild(test);
                    test.Pressed += () => { tg.Fire(sp.id, null); ctx.Say("Test fired: " + tt.Label, true); ctx.Rebuild(); };
                }
            }

            VBoxContainer v; var card = CcUi.Card(out v); host.AddChild(card);
            v.AddChild(Ui.MakeLabel("RECENT ACTIVITY", 20, Ui.Gold, true));
            if (tg.Log.Count == 0) v.AddChild(CcUi.Text("Nothing has fired yet.", 16, Ui.Dim));
            for (int i = tg.Log.Count - 1, n = 0; i >= 0 && n < 14; i--, n++) v.AddChild(CcUi.Text(tg.Log[i], 16, Colors.White));
        }
    }
}
