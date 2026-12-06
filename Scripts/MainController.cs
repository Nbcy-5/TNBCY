using Godot;

namespace TNBCY
{
    // Controller Centre hook-up. The centre and the dispatcher live in Scripts/Controller/.
    // Opened from the home screen (CONTROLLER CENTRE button) and, during a drive, from the pause screen (CONTROLLER button, top right).
    public partial class Main
    {
        ControllerCentre ccCentre; ScheduleStore ccSchedules; Dispatcher ccDispatch; PlatformPrompt ccPrompt; TriggerSystem ccTriggers;
        OvertakePlanner ccOvertake;                          // draft: a slow train waits in a free loop while a faster, more important train passes
        Button ccButton; Scenario ccSeen; TrainOption ccPendingAi; float ccOrderT;

        // Called once by ControllerHost (a child node in Main.tscn) after Main._Ready has built the menu and the HUD.
        public void InstallControllerCentre()
        {
            if (ccCentre != null) return;
            ccSchedules = new ScheduleStore(trainsList);
            ccSchedules.Load(); ccSchedules.ApplyToGame();       // cancelled trains disappear from SELECT TRAIN

            // the "choose your platform" panel (above the HUD, below the Controller Centre)
            var promptLayer = new CanvasLayer { Layer = 8 }; AddChild(promptLayer);
            ccPrompt = new PlatformPrompt(); promptLayer.AddChild(ccPrompt); ccPrompt.Setup();

            // the automatic controller
            ccDispatch = new Dispatcher(ccSchedules, ccPrompt,
                (m, ok) => Toast(m, ok, 4f),
                () => { if (sc != null) RefreshSwitchTags(); },
                () => paused);
            ccDispatch.Autopilot = ccSchedules.Autopilot;
            ccPrompt.OnChoose = key => ccDispatch.Pick(key);
            ccPrompt.OnChange = () => ccDispatch.Change();

            // draft: overtaking at loops (a fault here only leaves the feature out)
            ccOvertake = new OvertakePlanner(() => { if (sc != null) RefreshSwitchTags(); });

            // v5.80: the trigger system - invisible zones on the track that start actions when a train reaches them (Data/triggers.json)
            ccTriggers = new TriggerSystem
            {
                Say = (m, ok) => Toast(m, ok, 4f),
                PlaySound = id => sounds != null && sounds.Play(id),
                SwitchesChanged = () => { if (sc != null) RefreshSwitchTags(); }
            };

            var ctx = new ControllerContext
            {
                GetScenario = () => sc,
                SwitchesChanged = () => { if (sc != null) RefreshSwitchTags(); },
                Schedules = ccSchedules,
                Dispatch = ccDispatch,
                Triggers = ccTriggers
            };

            var layer = new CanvasLayer { Layer = 10 }; AddChild(layer);
            ccCentre = new ControllerCentre(); layer.AddChild(ccCentre);
            // To add a new Controller Centre module later, register it here.
            ccCentre.AddModule(new ControlRoomModule());
            ccCentre.AddModule(new TrainScheduleModule());
            ccCentre.AddModule(new PlatformModule());
            ccCentre.AddModule(new SignalModule());
            ccCentre.AddModule(new SwitchModule());
            ccCentre.AddModule(new TriggerModule());
            ccCentre.AddModule(new WeatherModule());       // v5.82: time of day, season, weather
            ccCentre.AddModule(new RouteCheckModule(() => trainsList));       // v5.92: route checker
            ctx.Say = ccCentre.Say;
            ccCentre.Setup(ctx);
            ccCentre.Tick = CcTick;

            // Shortcut while the game is paused (above the pause screen, top right).
            var btnLayer = new CanvasLayer { Layer = 9 }; AddChild(btnLayer);
            ccButton = Ui.MakeButton("CONTROLLER", 22, false, new Vector2(230, 56));
            btnLayer.AddChild(ccButton); Ui.Place(ccButton, 1, 0, 1, 0, -260, 24, -30, 80);
            ccButton.Visible = false;
            ccButton.Pressed += () => ccCentre.Open();

            frontEnd.AddControllerButton(() => ccCentre.Open());

            // The controller chooses which train runs as the other service: put it first in the list just before the game picks it.
            var origStart = frontEnd.OnStart;
            frontEnd.OnStart = (r, t) => { CcPrepareAi(t); if (origStart != null) origStart(r, t); };
            var origResume = frontEnd.OnResume;
            frontEnd.OnResume = () =>
            {
                var s = Session.Load();
                if (s != null) CcPrepareAi(ccSchedules.OptionForFile(s.consist));
                if (origResume != null) origResume();
            };
        }

        void CcPrepareAi(TrainOption player)
        {
            ccSchedules.ApplyToGame();                           // normal order first
            ccPendingAi = null; ccOrderT = 0f;
            if (player == null || !ccSchedules.Autopilot) return;
            ccPendingAi = ccSchedules.PickAi(player);
            if (ccPendingAi != null && trainsList.Remove(ccPendingAi)) trainsList.Insert(0, ccPendingAi);
        }

        // v5.39: every timetable service that is not the player's train and not the first AI train is an extra AI train.
        // It stops only where its timetable says, leaves at its departure time, and leaves the game after its last station.
        void CcConfigureExtras()
        {
            if (sc == null || ccSchedules == null) return;
            int clock = ScheduleStore.ParseTime(sc.Net.clockStart);
            foreach (var xd in sc.Extras)
            {
                var entry = xd.Option != null ? ccSchedules.EntryFor(xd.Option) : null;
                if (entry == null) continue;
                if (entry.stops != null && entry.stops.Count > 0)
                    foreach (var st in sc.Graph.Stations)
                    {
                        if (!st.Stop) continue;
                        string b = RailTools.BaseName(st.Name); bool stops = false;
                        foreach (var stp in entry.stops)
                            if (string.Equals(RailTools.BaseName(stp.station), b, System.StringComparison.OrdinalIgnoreCase)) { stops = true; break; }
                        if (!stops) xd.Served.Add(st);
                    }
                if (!string.IsNullOrEmpty(entry.finalStop)) xd.FinalBase = RailTools.BaseName(entry.finalStop);
                int dep = ScheduleStore.ParseTime(ccSchedules.DepartureText(entry));
                xd.DepartAt = (dep >= 0 && clock >= 0) ? Mathf.Clamp((dep - clock) * 60f, 60f, 900f) : 60f;
            }
        }

        // v5.81: metres from the front of the player's train to the stop mark of the platform it is heading for, along the way the switches are set now.
        // Negative = the train has just run past the mark (up to 40 m). Normal stop marks and loop platforms both count. False when no mark is within 2 km.
        bool CcStopMark(out float dist)
        {
            dist = 0f;
            if (sc == null || sc.Ended || sc.Train == null) return false;
            var t = sc.Train; var e = t.FrontSeg.Edge; float acc = -t.FrontOffset;
            for (int hop = 0; hop < 12 && e != null && acc < 2500f; hop++)
            {
                float best = 1e9f;
                foreach (var st in sc.Graph.Stations)
                    if (st.Stop && !st.Done && st.Edge == e && acc + st.Offset >= -40f && acc + st.Offset < best) best = acc + st.Offset;
                if (ccDispatch != null)
                    foreach (var s in ccDispatch.Slots)
                        if (s.IsLoop && !s.Done && s.Edge == e && acc + s.Offset >= -40f && acc + s.Offset < best) best = acc + s.Offset;
                if (best < 1e8f) { dist = best; return best <= 2000f; }
                var n = e.To; acc += e.Length; e = n.Outs.Count > 0 ? n.Outs[n.Sel] : null;
            }
            return false;
        }

        void CcTick(float dt)
        {
            if (ccButton != null && ccCentre != null && pauseOverlay != null)
                ccButton.Visible = pauseOverlay.Visible && !ccCentre.Visible;

            // the game has not started within 8 seconds (it failed or was cancelled): put the train list back in order
            if (ccPendingAi != null) { ccOrderT += dt; if (ccOrderT > 8f) { ccPendingAi = null; ccSchedules.ApplyToGame(); } }

            if (sc != ccSeen)
            {
                ccSeen = sc;
                if (sc != null)
                {
                    string clock = ccSchedules.ClockStartFor(curConsist);          // the game clock starts at the train's departure time
                    if (clock != null) sc.Net.clockStart = clock;
                    var player = ccSchedules.OptionForFile(curConsist);
                    TrainOption ai = ccPendingAi;
                    if (ai == null) ai = trainsList.Find(x => x != null && !string.IsNullOrEmpty(x.file) && x.file != curConsist);   // what the game itself picked
                    ccPendingAi = null;
                    ccSchedules.ApplyToGame();                                      // normal list order again
                    ccDispatch.Begin(sc, player, ai);
                    CcConfigureExtras();
                    // draft: overtaking at loops (a fault here only leaves the feature out)
                    try { ccOvertake.Begin(sc, ccDispatch); }
                    catch (System.Exception ex) { GD.PrintErr("Overtake not started: " + ex.Message); }
                    // v5.92: the route checker reads the new route and the timetable (a fault here only leaves the check out)
                    try { RouteChecker.RunAndReport(sc, ccSchedules, ccDispatch, trainsList, msg => Toast(msg, false, 6f)); }
                    catch (System.Exception ex) { GD.PrintErr("Route check: " + ex.Message); }
                    // v5.80: load the route's triggers and draw its level crossings (a fault here never stops the drive)
                    try { ccTriggers.Begin(sc); CcBuildCrossings(ccTriggers); }
                    catch (System.Exception ex) { GD.PrintErr("Triggers not started: " + ex.Message); }
                }
                else
                {
                    try { ccOvertake.End(); }
                    catch (System.Exception ex) { GD.PrintErr("Overtake not stopped cleanly: " + ex.Message); }
                    ccDispatch.End();
                    try { ccTriggers.End(); CcBuildCrossings(null); }
                    catch (System.Exception ex) { GD.PrintErr("Triggers not stopped cleanly: " + ex.Message); }
                }
            }

            if (sc != null && !paused)
            {
                ccDispatch.Update(dt);
                try { ccOvertake.Update(dt); }                      // draft: overtaking at loops
                catch (System.Exception ex) { GD.PrintErr("Overtake: " + ex.Message); }
                ccTriggers.Update(dt); CcUpdateCrossings(dt);      // v5.80: triggers fire, level crossings open and close

                // a loop platform is a stop too: the HUD's "next stop" would not know it
                string loopName; float loopDist;
                if (hudBar != null && ccDispatch.NextLoop(out loopName, out loopDist))
                {
                    hudBar.NextName = loopName;
                    hudBar.NextDist = loopDist < 1000f ? Mathf.RoundToInt(loopDist) + " m" : (loopDist / 1000f).ToString("0.0") + " km";
                }
                // say what the controller is doing with the other train (waiting to depart, held at a signal ...)
                if (ccDispatch.AiNote != null && aiL != null && sc.Ai != null)
                    aiL.Text = aiL.Text.Replace("Opposing train: " + sc.Ai.Status, "Opposing train: " + ccDispatch.AiNote);
            }

            // v5.82: day and night, seasons, weather, lights, platform life, overhead line details (a fault here only leaves that part out)
            try { RzTick(dt); }
            catch (System.Exception ex) { GD.PrintErr("Realism: " + ex.Message); }

            // v5.97: the Shadows setting (Off by default) and the softer loco paint (a fault here only leaves that part out)
            try { ShTick(dt); }
            catch (System.Exception ex) { GD.PrintErr("Shadows: " + ex.Message); }

            // v5.81: distance to the platform stop mark on the HUD (a fault here only leaves the chip out)
            if (hudBar != null)
            {
                float stopD = 0f; bool show = false;
                try { show = sc != null && CcStopMark(out stopD); }
                catch (System.Exception ex) { GD.PrintErr("Stop mark distance: " + ex.Message); }
                hudBar.StopShow = show; hudBar.StopDist = stopD;
            }
        }
    }
}
