using Godot;
using System.Collections.Generic;

namespace TNBCY
{
    // Autoload. Only the first line of the FPS read-out stays on the screen; the other test read-outs are hidden
    // and written to one text file, TNBCY_report_MMdd_HHmm.txt, in Download (else the app's own folder).
    // The same report (newest part of each section) is also sent to Sentry once per app run, when the game is left.
    // It changes only how the read-out labels are drawn. To get them back, remove its line in project.godot.
    public partial class ReportOnly : Node
    {
        readonly List<Label> labels = new List<Label>();
        readonly System.Text.StringBuilder events = new System.Text.StringBuilder();
        readonly System.Text.StringBuilder samples = new System.Text.StringBuilder();
        readonly System.Text.StringBuilder freezes = new System.Text.StringBuilder();
        readonly object fileLock = new object();
        System.Threading.Tasks.Task writing;
        string path, fallback, status = "", startUp = "", fps = "";
        string train = "";   // v5.198: train and route of the last run seen, so that two reports can be compared
        double acc, sinceSample, sinceSave;
        int sampleCount;
        bool reportSent;    // one Sentry report per app run, to save the monthly event limit

        // the values at the end of the previous frame, to show what changed during a slow one
        ulong lastUsec;
        int gc0, gc1, gc2, freezeCount;
        long nodes, objects, resources;

        public override void _Ready()
        {
            ProcessMode = ProcessModeEnum.Always;
            string name = "TNBCY_report_" + System.DateTime.Now.ToString("MMdd_HHmm") + ".txt";
            string downloads = OS.GetSystemDir(OS.SystemDir.Downloads);
            fallback = System.IO.Path.Combine(ProjectSettings.GlobalizePath("user://"), name);
            path = string.IsNullOrEmpty(downloads) ? fallback : System.IO.Path.Combine(downloads, name);
            GetTree().NodeAdded += Note;
            Seed(GetTree().Root);
        }

        public override void _ExitTree() { GetTree().NodeAdded -= Note; }

        void Note(Node n) { if (n is Label l) labels.Add(l); }

        void Seed(Node n)
        {
            Note(n);
            foreach (var c in n.GetChildren()) Seed(c);
        }

        static bool IsFps(string t)
        {
            int i = t.IndexOf(" fps", System.StringComparison.Ordinal);
            return i > 0 && i <= 3 && int.TryParse(t.Substring(0, i), out _);
        }

        static void Hide(Label l) { l.SelfModulate = new Color(1f, 1f, 1f, 0f); }

        static string Clock() { return System.DateTime.Now.ToString("HH:mm:ss"); }

        static long Count(Performance.Monitor m) { return (long)Performance.GetMonitor(m); }

        // one line for every frame of 200 ms or more: did memory clean-up run, and what was added?
        void WatchFreeze()
        {
            ulong now = Time.GetTicksUsec();
            double ms = lastUsec == 0 ? 0 : (now - lastUsec) / 1000.0;
            lastUsec = now;
            int g0 = System.GC.CollectionCount(0), g1 = System.GC.CollectionCount(1), g2 = System.GC.CollectionCount(2);
            long n = Count(Performance.Monitor.ObjectNodeCount);
            long o = Count(Performance.Monitor.ObjectCount);
            long r = Count(Performance.Monitor.ObjectResourceCount);
            // over 5 s is the app coming back from the background, not a freeze
            if (ms >= 200 && ms < 5000 && freezeCount < 200)
            {
                freezeCount++;
                freezes.Append(Clock()).Append(' ').Append((int)ms).Append(" ms | memory clean-ups ")
                    .Append(g0 - gc0).Append('/').Append(g1 - gc1).Append('/').Append(g2 - gc2)
                    .Append(" | nodes ").Append((n - nodes).ToString("+0;-0;0"))
                    .Append(" | objects ").Append((o - objects).ToString("+0;-0;0"))
                    .Append(" | meshes and materials ").Append((r - resources).ToString("+0;-0;0"))
                    .Append(" | video ").Append(Count(Performance.Monitor.RenderVideoMemUsed) / 1048576).Append(" MB")
                    .Append(" | draw calls ").Append(Count(Performance.Monitor.RenderTotalDrawCallsInFrame))
                    .Append('\n');
            }
            gc0 = g0; gc1 = g1; gc2 = g2; nodes = n; objects = o; resources = r;
        }

        public override void _Process(double delta)
        {
            WatchFreeze();
            acc += delta; sinceSample += delta; sinceSave += delta;
            if (acc < .1) return;
            acc = 0;
            labels.RemoveAll(l => !GodotObject.IsInstanceValid(l));
            foreach (var l in labels)
            {
                string t = l.Text;
                if (string.IsNullOrEmpty(t)) continue;
                if (IsFps(t)) { l.MaxLinesVisible = 1; fps = t; }
                else if (t.StartsWith("Run ") && t.Contains("| avg ")) Hide(l);
                else if (t.StartsWith("tmr M")) Hide(l);
                else if ((t.StartsWith("Build ") && t.Contains(" | ")) || t.StartsWith("TNBCY build "))
                {
                    Hide(l);
                    if (t != status) { status = t; events.Append(Clock()).Append(' ').Append(t).Append("\n\n"); }
                }
                else if (t.StartsWith("Start-up: "))
                {
                    if (l.GetParent() is CanvasLayer box) box.Visible = false;
                    if (t != startUp) { startUp = t; events.Append(Clock()).Append(' ').Append(t).Append("\n\n"); }
                }
            }
            if (sinceSample >= 10 && fps.Length > 0)
            {
                sinceSample = 0;
                var game = GetTree().CurrentScene as Main;
                string who = game != null ? game.ReportRunTrain() : "";
                if (who.Length > 0 && who != train) { train = who; events.Append(Clock()).Append(" TRAIN ").Append(who).Append("\n\n"); }
                samples.Append(Clock()).Append(game != null ? game.ReportRunSpot() : "").Append(' ').Append(fps.Replace("\n", " | ")).Append('\n');
                sampleCount++;
                fps = "";
            }
            if (sinceSave >= 30) { sinceSave = 0; Save(true); }
        }

        public override void _Notification(int what)
        {
            if (what == NotificationApplicationPaused || what == NotificationApplicationFocusOut)
            {
                Save(false);
                Send();
            }
        }

        static string Tail(string s, int max) { return s.Length <= max ? s : s.Substring(s.Length - max); }

        // One Sentry event per app run, after at least a minute of FPS samples. Kept under Sentry's message limit.
        void Send()
        {
            if (reportSent || sampleCount < 6 || !Engine.HasSingleton("SentrySDK")) return;
            var sentry = Engine.GetSingleton("SentrySDK");
            var ev = sentry.Call("create_event").AsGodotObject();
            if (ev == null) return;
            var main = GetTree().CurrentScene as Main;
            string text = "TNBCY drive report\nTRAIN " + train + "\n\nSTATUS AND START-UP\n" + Tail(events.ToString(), 1500)
                + "\nFPS SAMPLES (every 10 s)\n" + Tail(samples.ToString(), 3000)
                + "\nFREEZE DETAILS\n" + Tail(freezes.ToString(), 2000)
                + "\nLONG RUN AND FREEZES\n" + Tail(main != null ? main.ReportLongRun() : "", 1200);
            ev.Set("message", text);
            ev.Set("level", 1);                                             // info, not an error
            ev.Set("fingerprint", new string[] { "tnbcy-drive-report" });   // keeps all reports in one issue, if the SDK supports it
            sentry.Call("capture_event", ev);
            reportSent = true;
        }

        void Save(bool background)
        {
            if (path == null) return;
            var main = GetTree().CurrentScene as Main;
            string all = "TRAIN " + train + "\n\nSTATUS AND START-UP\n" + events + "\nFPS SAMPLES (every 10 s)\n" + samples
                + "\nFREEZE DETAILS (200 ms or more)\n" + freezes
                + "\nLONG RUN AND FREEZES\n" + (main != null ? main.ReportLongRun() : "");
            if (!background) { Write(all); return; }
            if (writing != null && !writing.IsCompleted) return;
            writing = System.Threading.Tasks.Task.Run(() => Write(all));
        }

        // may run on a background thread: only .NET file calls here
        void Write(string all)
        {
            lock (fileLock)
            {
                try { System.IO.File.WriteAllText(path, all); }
                catch (System.Exception)
                {
                    try { System.IO.File.WriteAllText(fallback, all); path = fallback; } catch (System.Exception) { }
                }
            }
        }
    }

    public partial class Main
    {
        internal string ReportLongRun() { return lrReport.ToString(); }

        // v5.198: empty while no run is loaded
        internal string ReportRunTrain() { return sc == null ? "" : curConsistName + " | " + curRouteName; }

        internal string ReportRunSpot()
        {
            if (sc == null) return "";
            string view = activeMode == 0 ? "Cab" : activeMode == 1 ? "Chase" : activeMode == 2 ? "Front" : activeMode == 3 ? "Side" : activeMode == 5 ? "Free" : "Top";
            return " " + view + " " + (sc.Train.Odo / 1000f).ToString("0.0") + " km |";
        }
    }
}
