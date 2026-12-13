using Godot;
using System.Collections.Generic;

namespace TNBCY
{
    // Autoload: points the menu buttons at the step-by-step loader below.
    public partial class StepLoadAuto : Node
    {
        public override void _Process(double delta)
        {
            try
            {
                var tree = GetTree();
                if (tree == null) return;
                var m = tree.CurrentScene as Main;
                if (m == null && tree.Root != null)
                    foreach (Node ch in tree.Root.GetChildren()) { m = ch as Main; if (m != null) break; }
                if (m != null) m.StepHook();
            }
            catch (System.Exception ex) { GD.PrintErr("StepLoadAuto: " + ex.Message); }
        }
    }

    // The same work as StartGame (Main.cs), with a screen refresh between the big build steps and the time of each step.
    // The scene tree is paused while loading, so the simulation and the autoload ticks cannot touch a half-built world.
    // A change to StartGame must be made here too. Switch off: set StepLoadEnabled to false.
    public partial class Main
    {
        static readonly bool StepLoadEnabled = true;
        bool stepHooked, stepBusy;
        ulong stepT0;
        readonly List<string> stepTimes = new List<string>();

        public void StepHook()
        {
            if (!StepLoadEnabled || stepHooked || frontEnd == null) return;
            stepHooked = true;
            frontEnd.OnStart = (r, t) => StepStart(r, t, null);
            frontEnd.OnResume = StepResume;
        }

        void StepResume()
        {
            var s = Session.Load(); if (s == null) return;
            RouteInfo r = routesList.Find(x => x.id == s.route); TrainOption t = trainsList.Find(x => x.file == s.consist);
            if (r == null) r = new RouteInfo { id = s.route, name = s.sub, network = "network_demo" };
            if (t == null) t = new TrainOption { file = s.consist, name = s.title };
            StepStart(r, t, s);
        }

        // records the step just finished, shows the next one and lets the screen draw
        async System.Threading.Tasks.Task StepNext(string done, string next)
        {
            if (done != null) stepTimes.Add(done + " " + (Time.GetTicksMsec() - stepT0) + " ms");
            loadL.Text = "Loading: " + next + "...";
            await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
            await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
            stepT0 = Time.GetTicksMsec();
        }

        async void StepStart(RouteInfo route, TrainOption train, SessionData resume)
        {
            if (stepBusy) return;
            stepBusy = true;
            var tree = GetTree();
            try
            {
                // no autosave of a half-built game if the app goes to the background while loading
                GetWindow().FocusExited -= SaveSession;
                tree.Paused = true;
                GetViewport().Disable3D = true;
                stepTimes.Clear();
                frontEnd.Visible = false; loadL.Visible = true;
                curRoute = route.id; curConsist = train.file; curConsistName = train.name; curRouteName = route.name;
                await StepNext(null, "data");

                var net = LoadJson<NetworkSpec>("res://Data/" + route.network + ".json");
                var consist = LoadJson<ConsistSpec>("res://Data/" + train.file + ".json");
                LoadLocoCatalog();
                PrepareRandomElectricLoco(consist);
                CoachCatalog.Apply(consist, train.coachSet, train.coachLivery);

                ConsistSpec aiConsist = null;
                TrainOption aiOption = trainsList.Find(x => x != null && !string.IsNullOrEmpty(x.file) && x.file != train.file);
                hudAiNo = ""; hudAiName = "";
                if (StartEdgeKnown(net, train.routeStartEdge))
                {
                    net.start.edge = train.routeStartEdge;
                    net.start.offsetM = train.routeStartOffsetM;
                }
                if (aiOption != null)
                {
                    try
                    {
                        aiConsist = LoadJson<ConsistSpec>("res://Data/" + aiOption.file + ".json");
                        PrepareRandomElectricLoco(aiConsist);
                        CoachCatalog.Apply(aiConsist, aiOption.coachSet, aiOption.coachLivery);
                        if (StartEdgeKnown(net, aiOption.routeStartEdge))
                        {
                            net.ai.enabled = true;
                            net.ai.edge = aiOption.routeStartEdge;
                            net.ai.offsetM = aiOption.routeStartOffsetM;
                            net.ai.departAfterS = 60f;
                            hudAiNo = aiOption.trainNumber > 0 ? aiOption.trainNumber.ToString("D5") : ""; hudAiName = aiOption.name;
                        }
                    }
                    catch (System.Exception ex) { GD.PrintErr("AI service load failed: " + ex.Message); }
                }
                if (aiConsist == null)
                {
                    try { aiConsist = LoadJson<ConsistSpec>("res://Data/consist_ai.json"); }
                    catch (System.Exception ex) { GD.PrintErr("Fallback AI consist load failed: " + ex.Message); }
                }

                var extraSpecs = new List<ExtraAiSpec>();
                foreach (var opt in trainsList)
                {
                    if (opt == null || string.IsNullOrEmpty(opt.file) || opt.file == train.file) continue;
                    if (aiOption != null && opt.file == aiOption.file) continue;
                    if (!StartEdgeKnown(net, opt.routeStartEdge)) continue;
                    try
                    {
                        var xc = LoadJson<ConsistSpec>("res://Data/" + opt.file + ".json");
                        PrepareRandomElectricLoco(xc);
                        CoachCatalog.Apply(xc, opt.coachSet, opt.coachLivery);
                        extraSpecs.Add(new ExtraAiSpec { Consist = xc, Edge = opt.routeStartEdge, OffsetM = opt.routeStartOffsetM, DepartAfterS = 60f, Name = opt.name, Option = opt });
                    }
                    catch (System.Exception ex) { GD.PrintErr("Extra AI service load failed (" + opt.file + "): " + ex.Message); }
                }

                sc = new Scenario(net, consist, aiConsist, extraSpecs) { OnEvent = (m, k) => { Toast(m, k == "ok"); RefreshSwitchTags(); } };
                HudSetupRoute(route);

                BuildSky();
                cam = new Camera3D { Near = .5f, Far = 2600f, Fov = 72f }; AddChild(cam); cam.MakeCurrent();
                matGravel = TexMat(ProcTex.Gravel()); matConcrete = TexMat(ProcTex.Concrete());
                matConcrete.VertexColorUseAsAlbedo = true;
                matSteel = Solid(new Color(.34f, .27f, .23f), .55f, .45f);
                matRail = IronMat(.20f, .62f); matFit = IronMat(.15f, .65f); matFit.VertexColorUseAsAlbedo = true;
                matWire = Solid(new Color(.18f, .18f, .2f), .4f, .5f); matMast = Solid(new Color(.55f, .57f, .6f), .3f, .6f);

                await StepNext("Data", "track");
                BuildRealTrackTiled();
                await StepNext("Track", "surroundings");
                BuildPhotoSurroundings();
                await StepNext("Surroundings", "scenery");
                BuildScenery();
                await StepNext("Scenery", "stations");
                PfBuildStations();
                await StepNext("Stations", "signals and signs");
                BuildSignals(); BuildIndianRailwayObjects(); BuildLineSigns(); BuildWaterPipes(); BuildSwitchTags();
                await StepNext("Signals", "trains");

                // no screen refresh from here on: the game frame hooks start working once the player's train exists
                playerVis = BuildTrain(sc.Train, null, null);
                if (sc.AiTrain != null) aiVis = BuildTrain(sc.AiTrain, new Color(.12f, .32f, .78f), new Color(.82f, .85f, .9f));
                extraVis.Clear();
                var extraLoco = new[] { new Color(.70f, .15f, .12f), new Color(.12f, .50f, .30f), new Color(.80f, .45f, .10f), new Color(.45f, .20f, .60f) };
                for (int xi = 0; xi < sc.Extras.Count; xi++)
                    extraVis.Add(BuildTrain(sc.Extras[xi].T, extraLoco[xi % extraLoco.Length], new Color(.85f, .86f, .88f)));
                RefreshVisibilityAnchors(); BuildCab(); BuildHorn();
                if (sounds == null) { sounds = new TrainSounds(); AddChild(sounds); }

                electric = false;
                foreach (var c in sc.Train.Cars) { string nm = (c.Spec.name ?? "").ToLowerInvariant(); if (c.Spec.powered && !nm.Contains("demu") && !nm.Contains("diesel")) electric = true; }
                touch.Diesel = !electric;
                bool resumed = resume != null && Session.Restore(sc, resume, touch);
                if (!resumed) { touch.Notch = 0; touch.BrakeStep = 1; touch.Reverser = 0; touch.PantoUp = false; touch.Breaker = false; }
                lastRev = touch.Reverser; pantK = touch.PantoUp ? 1f : 0f; RefreshSwitchTags();
                ride.Reset(); lastEdge = null; saveT = 0f; paused = false;
                ApplyQuality(Settings.Gfx == 0 ? 1 : Settings.Gfx - 1); startT = 0f;
                stepTimes.Add("Trains " + (Time.GetTicksMsec() - stepT0) + " ms");
                string times = "Load times: " + string.Join(", ", stepTimes);
                GD.Print(times);
                loadL.Visible = false; touch.Enabled = resumed; ApplyHudVisible();
                if (resumed) Toast("Session resumed", true, 4f);
                else
                {
                    briefingDetails.Text = BuildServiceBriefing(route, train, consist) + "\n\n" + times;
                    briefingOverlay.Visible = true;
                    if (resume != null) Toast("Saved session could not be restored - starting a new run", false, 5f);
                }
            }
            catch (System.Exception ex)
            {
                GD.PrintErr(ex.ToString()); sc = null;
                loadL.Text = "Error: " + ex.Message; loadL.Visible = true;
            }
            finally
            {
                tree.Paused = false;
                GetViewport().Disable3D = false;
                GetWindow().FocusExited += SaveSession;
                stepBusy = false;
            }
        }
    }
}
