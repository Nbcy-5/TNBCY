using Godot;
using System.Collections.Generic;
using System.Diagnostics;

namespace TNBCY
{
    // Temporary test (autoload): how long the drive takes to build, and which parts of Main take that time.
    // The game menu and the drive are the same Main node, so the timer starts when the menu is hidden (a drive is started).
    // While the drive is building, about every 30 ms it notes which method of Main is adding objects, and gives the time since the
    // last note to that method. So the figures are estimates. Nothing in the game is changed.
    // v2: no longer depends on seeing Main being added. Every frame it looks for Main and its menu itself, and a small status line at the top
    // shows how far it got: M = Main found, F = menu found, H = menu has been shown, then the state (waiting / timing / done).
    // v3: the list also shows the BIGGEST WAITS: every gap of 0.4 s or more between two notes, with the part before it and the part after it,
    // so a lump of time that v2 gave to the wrong part can be named. A last line shows the length of each of the first frames in ms
    // (one huge frame = the build itself, huge frames after it = drawing / shader work).
    // The result is shown once on the drive screen. To remove: delete this file and its line in project.godot.
    public partial class StartTimerAuto : Node
    {
        readonly Dictionary<string, double> parts = new Dictionary<string, double>();
        readonly List<KeyValuePair<double, string>> gaps = new List<KeyValuePair<double, string>>();   // v3: (seconds, text) of the long waits
        readonly List<double> frameMs = new List<double>();                                            // v3: length of each frame while timing
        string prevKey = "start of build";                                                             // v3: the part that was noted before
        Node mainNode;                 // the Main node of this run (menu and drive live in it)
        FrontEnd front;                // its menu
        ulong begin, last;
        int frames;
        bool homeSeen, timing, done;
        string state = "start", shown = "";
        CanvasLayer layer, statusLayer;
        Label status;

        public override void _Ready()
        {
            GetTree().NodeAdded += OnAdded;
            statusLayer = new CanvasLayer { Layer = 102 };
            AddChild(statusLayer);
            status = new Label { Position = new Vector2(640f, 0f), MouseFilter = Control.MouseFilterEnum.Ignore };
            status.AddThemeFontSizeOverride("font_size", 14);
            status.AddThemeColorOverride("font_outline_color", new Color(0f, 0f, 0f, 1f));
            status.AddThemeConstantOverride("outline_size", 6);
            statusLayer.AddChild(status);
        }

        public override void _ExitTree() { GetTree().NodeAdded -= OnAdded; }

        // while timing: note which method of Main is adding objects
        void OnAdded(Node n)
        {
            if (!timing) return;
            ulong now = Time.GetTicksUsec();
            if (now - last < 30000) return;
            string key = Caller(n);
            double gap = (now - last) / 1e6;
            Add(key, gap);
            if (gap >= 0.4) gaps.Add(new KeyValuePair<double, string>(gap, gap.ToString("0.0") + "   after " + prevKey + ", then " + key));
            prevKey = key;
            last = Time.GetTicksUsec();
        }

        static FrontEnd FindFront(Node n)
        {
            foreach (var c in n.GetChildren())
            {
                if (c is FrontEnd f) return f;
                var r = FindFront(c);
                if (r != null) return r;
            }
            return null;
        }

        void OnVis()
        {
            if (front == null || !GodotObject.IsInstanceValid(front)) return;
            if (front.Visible) { homeSeen = true; done = false; if (!timing) state = "waiting"; return; }
            if (homeSeen && !timing && !done) StartTiming();
        }

        void StartTiming()
        {
            Close();
            timing = true; homeSeen = false;
            parts.Clear(); gaps.Clear(); frameMs.Clear(); prevKey = "start of build";
            frames = 0; state = "timing";
            begin = last = Time.GetTicksUsec();
        }

        public override void _Process(double delta)
        {
            if (mainNode == null || !GodotObject.IsInstanceValid(mainNode))
            {
                Close();
                mainNode = GetTree().CurrentScene is Main ? GetTree().CurrentScene : null;
                front = null; homeSeen = false; timing = false; done = false; state = "start";
            }
            if (mainNode != null && (front == null || !GodotObject.IsInstanceValid(front)))
            {
                front = FindFront(mainNode);
                if (front != null)
                {
                    homeSeen = front.Visible; state = "waiting";
                    front.VisibilityChanged += OnVis;
                }
            }
            if (front != null && GodotObject.IsInstanceValid(front))
            {
                // backup, in case the change signal is missed: the menu going from shown to hidden means a drive is starting
                if (front.Visible) { if (!homeSeen) homeSeen = true; if (done) { done = false; state = "waiting"; } }
                else if (homeSeen && !timing && !done) StartTiming();
            }
            if (timing) frameMs.Add(delta * 1000.0);
            if (timing && ++frames >= 10)          // the first frames still build the track around the start
            {
                double total = (Time.GetTicksUsec() - begin) / 1e6;
                double tail = (Time.GetTicksUsec() - last) / 1e6;
                Add("after the last object", tail);
                if (tail >= 0.4) gaps.Add(new KeyValuePair<double, string>(tail, tail.ToString("0.0") + "   after " + prevKey + ", then the end (10 frames later)"));
                timing = false; done = true; state = "done " + total.ToString("0.0") + "s";
                Show(total);
            }
            string text = "tmr M" + (mainNode != null ? "1" : "0") + " F" + (front != null ? "1" : "0") + " H" + (homeSeen ? "1" : "0") + " " + state;
            if (text != shown) { shown = text; status.Text = text; }
        }

        void Add(string key, double seconds)
        {
            parts.TryGetValue(key, out double old);
            parts[key] = old + seconds;
        }

        // The method of Main that was called by _Ready (and the one it called), from the current call stack.
        static string Caller(Node added)
        {
            var trace = new StackTrace(false);
            var names = new List<string>();        // innermost first
            for (int i = 0; i < trace.FrameCount; i++)
            {
                var method = trace.GetFrame(i)?.GetMethod();
                var type = method?.DeclaringType;
                if (type == null || (type != typeof(Main) && type.DeclaringType != typeof(Main))) continue;
                if (method.Name.StartsWith("InvokeGodot")) continue;
                names.Add(method.Name);
            }
            if (names.Count == 0) return "other (" + added.GetType().Name + ")";
            int top = names.Count - 1;
            if (names[top] == "_Ready" && top > 0) top--;
            return top > 0 ? names[top] + " > " + names[top - 1] : names[top];
        }

        void Show(double total)
        {
            var rows = new List<KeyValuePair<string, double>>(parts);
            rows.Sort((a, b) => b.Value.CompareTo(a.Value));
            var text = new System.Text.StringBuilder("Start-up: " + total.ToString("0.0") + " s (seconds per part)");
            for (int i = 0; i < rows.Count && i < 9; i++)
                text.Append("\n").Append(rows[i].Value.ToString("0.0")).Append("   ").Append(rows[i].Key);

            gaps.Sort((a, b) => b.Key.CompareTo(a.Key));
            text.Append("\nBiggest waits (seconds):");
            if (gaps.Count == 0) text.Append("\n(none over 0.4 s)");
            for (int i = 0; i < gaps.Count && i < 6; i++) text.Append("\n").Append(gaps[i].Value);

            var fr = new System.Text.StringBuilder("Frames (ms):");
            for (int i = 0; i < frameMs.Count; i++) fr.Append(" ").Append(((int)frameMs[i]).ToString());
            text.Append("\n").Append(fr.ToString());
            GD.Print(text.ToString());

            layer = new CanvasLayer { Layer = 101 };
            AddChild(layer);
            var close = new Button { Position = new Vector2(330f, 100f), CustomMinimumSize = new Vector2(230f, 44f), FocusMode = Control.FocusModeEnum.None, Text = "Close" };
            close.AddThemeFontSizeOverride("font_size", 18);
            close.Pressed += Close;
            layer.AddChild(close);
            var label = new Label { Position = new Vector2(330f, 150f), Text = text.ToString(), MouseFilter = Control.MouseFilterEnum.Ignore };
            label.AddThemeFontSizeOverride("font_size", 15);
            var back = new StyleBoxFlat { BgColor = new Color(0f, 0f, 0f, 0.85f) };
            back.SetContentMarginAll(8f);
            label.AddThemeStyleboxOverride("normal", back);
            layer.AddChild(label);
        }

        void Close()
        {
            if (layer != null && GodotObject.IsInstanceValid(layer)) layer.QueueFree();
            layer = null;
        }
    }
}
