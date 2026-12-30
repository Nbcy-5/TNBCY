using Godot;
using System.Collections.Generic;

namespace TNBCY
{
    // v5.116: tiny autoload node, the same idea as FarFix. Twice a second it asks the game screen (Main) to place the hedge bushes (MainBushes.cs).
    // Does nothing once they are placed, and any fault is caught, so it can never stop the game.
    // v5.146: also calls EmbExtraTick (MainEmbankLook.cs): poles on the ground, bushes on the slope.
    // v5.148: also calls SoTickSliced (MainSecOldWallsSteps.cs): old brick walls, road and street lamps at Secunderabad.
    // v5.149: also calls EmbLook2Tick (MainEmbankBlend.cs, before EmbExtraTick) and SecFenceTick (MainSecFences.cs).
    // v5.154: also calls ScnTick (MainScnRules.cs): the between-the-tracks rule, streets and lamps in the building areas, night lights.
    // v5.156: also calls KmMarkTick (MainKmMarks.cs): km posts, station beacons and the km readout (a review aid, switched in the pause menu).
    // v5.160: also calls UtTick (MainUpTracks.cs): buffer stop and stabled rake on the siding beside the Up main.
    // v5.162: also calls OtTick (MainOuterTracks.cs): buffer stops and stabled rakes on the two outer sidings.
    // v5.164: also calls CorTick (MainSecCorridor.cs): service road and street lamps from km 2.5 to the road tunnel.
    // v5.166: also calls CutTick (MainCutting.cs): the rail cutting on the approach to Moula Ali.
    // v5.169: also calls LmkTickSliced (MainLandmarkSteps.cs): factory, party office, memorial hall and 4-5 storey blocks from Secunderabad to the road tunnel.
    // v5.170: every step now runs on its own (Step): before, all the calls were in one try block, so ONE step that threw an error every tick stopped every step after it, for ever.
    //         The first error of each step is written to the log and shown on the screen, together with a scenery status line (ScnStatusText, MainScnStatus.cs).
    // v5.173: the status line stays on the screen all the time (it used to hide 30 s after every step was ok, so a screenshot taken later showed nothing), with the build number and the landmark note.
    // v5.175: also calls MfoTick (MainMetroFlyover.cs): metro flyover with a steel span over the tracks at km 0, a metro station on the left and a viaduct on pillars on the right.
    // DRAFT: also calls SecWallBigTick (MainSecWallsBig.cs): taller walls and smooth fences at Secunderabad.
    // DRAFT: also calls SpPreTick (MainSecThroatSteps.cs): the throat scenery built over several frames.
    // Houses and taller walls are spread over frames: while one of them is unfinished, the steps after it wait, so the order stays the same.
    // The status line also shows the scenery step that held one frame the longest (only when it took 50 ms or more), so the remaining freezes can be found.
    public partial class BushAuto : Node
    {
        double acc, seenAt = -1, clock;
        Label lbl; CanvasLayer layer;
        readonly Dictionary<string, string> errs = new Dictionary<string, string>();
        string slowName = ""; ulong slowUsec; Main slowOwner;

        void Step(string name, System.Action a)
        {
            ulong t0 = Time.GetTicksUsec();
            try { a(); }
            catch (System.Exception ex)
            {
                if (!errs.ContainsKey(name)) { errs[name] = ex.Message; GD.PrintErr("BushAuto " + name + ": " + ex.Message); }
            }
            ulong used = Time.GetTicksUsec() - t0;
            if (used > slowUsec) { slowUsec = used; slowName = name; }
        }

        void RunSteps(Main m)
        {
            Step("Embankment", () => m.BushEmbStep());
            Step("Bush", () => m.BushTickSliced());
            Step("Houses", () => m.TsbTick());
            if (m.TsbBusy) return;
            Step("Embankment look 2", () => m.EmbLook2Tick());
            Step("Embankment extras", () => m.EmbExtraTick());
            Step("Old walls", () => m.SoTickSliced());
            Step("Fences", () => m.SecFenceTick());
            Step("Taller walls", () => m.SecWallBigTick());
            if (m.WbBusy) return;
            Step("Streets", () => m.ScnTick());
            Step("Corridor road", () => m.CorTick());
            Step("Km marks", () => m.KmMarkTick());
            Step("Up siding", () => m.UtTick());
            Step("Outer sidings", () => m.OtTick());
            Step("Cutting", () => m.CutTick());
            Step("Landmarks", () => m.LmkTickSliced());
            Step("Metro flyover", () => m.MfoTick());
            Step("Throat build", () => m.SpPreTick());
        }

        void ShowStatus(Main m)
        {
            try
            {
                if (lbl == null)
                {
                    layer = new CanvasLayer { Layer = 80 };
                    lbl = new Label { MouseFilter = Control.MouseFilterEnum.Ignore, HorizontalAlignment = HorizontalAlignment.Center, AutowrapMode = TextServer.AutowrapMode.WordSmart };
                    lbl.AnchorLeft = .22f; lbl.AnchorRight = .78f; lbl.AnchorTop = .075f; lbl.AnchorBottom = .075f;
                    lbl.OffsetLeft = 0f; lbl.OffsetRight = 0f; lbl.OffsetTop = 0f; lbl.OffsetBottom = 0f;
                    lbl.GrowVertical = Control.GrowDirection.End;
                    lbl.AddThemeFontSizeOverride("font_size", 14);
                    lbl.AddThemeColorOverride("font_color", new Color(1f, .95f, .6f));
                    lbl.AddThemeColorOverride("font_outline_color", new Color(0f, 0f, 0f, 1f));
                    lbl.AddThemeConstantOverride("outline_size", 4);
                    layer.AddChild(lbl); AddChild(layer);
                }
                if (m == null) { lbl.Visible = false; seenAt = -1; return; }
                if (seenAt < 0) seenAt = clock;
                bool done; string t = m.ScnStatusText(out done);
                lbl.Visible = true;
                if (slowUsec >= 50000) t += "\nSlowest scenery step: " + slowName + " " + (slowUsec / 1000) + " ms";
                foreach (var kv in errs) { string msg = kv.Value; if (msg.Length > 70) msg = msg.Substring(0, 70); t += "\nERROR in " + kv.Key + ": " + msg; }
                lbl.Text = t;
            }
            catch (System.Exception ex) { GD.PrintErr("BushAuto status: " + ex.Message); if (lbl != null) { lbl.Visible = true; lbl.Text = "TNBCY build " + Updater.ApkVersion + "\nstatus error: " + ex.Message; } }
        }

        public override void _Process(double delta)
        {
            acc += delta; clock += delta;
            if (acc < .5) return;
            acc = 0;
            Main main = null;
            try
            {
                var tree = GetTree();
                if (tree == null) return;
                main = tree.CurrentScene as Main;
                if (main == null && tree.Root != null)
                    foreach (Node ch in tree.Root.GetChildren()) { main = ch as Main; if (main != null) break; }
            }
            catch (System.Exception ex) { GD.PrintErr("BushAuto: " + ex.Message); }
            if (main != null)
            {
                if (!ReferenceEquals(slowOwner, main)) { slowOwner = main; slowUsec = 0; slowName = ""; }      // a new drive starts a new measurement
                RunSteps(main);
            }
            ShowStatus(main);
        }
    }
}
