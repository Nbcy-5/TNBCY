using Godot;
using System.Collections.Generic;

namespace TNBCY
{
    // Autoload. Only the first line of the FPS read-out stays on the screen; the other test read-outs are hidden
    // and written to one text file, TNBCY_report_MMdd_HHmm.txt, in Download (else the app's own folder).
    // It changes only how the read-out labels are drawn. To get them back, remove its line in project.godot.
    public partial class ReportOnly : Node
    {
        readonly List<Label> labels = new List<Label>();
        readonly System.Text.StringBuilder events = new System.Text.StringBuilder();
        readonly System.Text.StringBuilder samples = new System.Text.StringBuilder();
        readonly object fileLock = new object();
        System.Threading.Tasks.Task writing;
        string path, fallback, status = "", startUp = "", fps = "";
        double acc, sinceSample, sinceSave;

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

        public override void _Process(double delta)
        {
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
                samples.Append(Clock()).Append(' ').Append(fps.Replace("\n", " | ")).Append('\n');
                fps = "";
            }
            if (sinceSave >= 30) { sinceSave = 0; Save(true); }
        }

        public override void _Notification(int what)
        {
            if (what == NotificationApplicationPaused || what == NotificationApplicationFocusOut) Save(false);
        }

        void Save(bool background)
        {
            if (path == null) return;
            var main = GetTree().CurrentScene as Main;
            string all = "STATUS AND START-UP\n" + events + "\nFPS SAMPLES (every 10 s)\n" + samples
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
    }
}
