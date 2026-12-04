using Godot;
using System.Collections.Generic;

namespace TNBCY
{
    // v5.92: Controller Centre tab ROUTE CHECK. Shows the newest route check (faults first) and runs it again on request. It only reads the route.
    public sealed class RouteCheckModule : ControllerModule
    {
        readonly System.Func<List<TrainOption>> trains;

        public RouteCheckModule(System.Func<List<TrainOption>> trainsFn) { trains = trainsFn; }

        public override string Id { get { return "routecheck"; } }
        public override string Title { get { return "ROUTE CHECK"; } }
        public override string Hint
        {
            get
            {
                return "Looks for mistakes in the track and the timetable: a legal path for every train, Down trains on the Down line and Up trains on the Up line, "
                    + "no forced crossovers for computer-driven trains, and both mains reachable from the platforms at Secunderabad and Charlapalli. "
                    + "It runs by itself when a drive starts. It only reads the route and changes nothing.";
            }
        }

        public override void Build(VBoxContainer host, ControllerContext ctx)
        {
            if (ctx.Sc == null) { host.AddChild(CcUi.Notice("Start a drive first. The check reads the track of the running route.")); return; }

            var run = CcUi.Btn("RUN CHECK NOW", true, 280, 20);
            host.AddChild(run);
            run.Pressed += () =>
            {
                RouteChecker.Run(ctx.Sc, ctx.Schedules, ctx.Dispatch, trains != null ? trains() : null);
                ctx.Rebuild();
            };

            var rep = RouteChecker.Last;
            if (rep == null) { host.AddChild(CcUi.Notice("The check has not run yet. Press RUN CHECK NOW.")); return; }

            VBoxContainer card;
            var panel = CcUi.Card(out card);
            host.AddChild(panel);
            Color head = rep.Faults > 0 ? CcUi.Bad : (rep.Warnings > 0 ? CcUi.Warn : CcUi.Good);
            card.AddChild(CcUi.Text(rep.Summary() + (string.IsNullOrEmpty(rep.Clock) ? "" : "   (clock " + rep.Clock + ")"), 22, head, true));

            const int cap = 70;
            int shown = 0;
            for (int lvl = 2; lvl >= 0; lvl--)
            {
                foreach (var it in rep.Items)
                {
                    if (it.Level != lvl) continue;
                    if (shown >= cap) break;
                    Color col = lvl == 2 ? CcUi.Bad : (lvl == 1 ? CcUi.Warn : CcUi.Good);
                    string tag = lvl == 2 ? "FAULT  " : (lvl == 1 ? "WARN  " : "OK  ");
                    card.AddChild(CcUi.Text(tag + it.Group + ": " + it.Text, 17, col));
                    shown++;
                }
            }
            if (rep.Items.Count > shown) card.AddChild(CcUi.Text("... and " + (rep.Items.Count - shown) + " more", 17, Ui.Dim));
        }
    }
}
