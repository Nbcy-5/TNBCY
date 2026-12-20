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
    // v3: the list also shows the BIGGEST WAITS: every gap of 0.4 s or more between two notes, with the part before it and the part after it.
    // v4: (1) StartTimerAuto.Mark(name) / StartTimerAuto.Acc(name, t0) can be called from inside a build step (done in BuildRealTrackTiled, MainTrackLazy.cs)
    //     and the list shows "Track build steps": the seconds of each step inside it, even steps that add no objects.
    //     (2) the jobs that run right after the build (StrmOnFrame > HitchTime) are now named by the method they call.
    //     (3) the frame lengths now come from the phone's clock (v3 used the engine's frame time, which the engine cuts short).
    // v5: the list is shorter at the top (6 parts, 2 waits) so that 12 track build steps fit on the screen.
    // v6 (v5.167): two lines about the lazy track after the build (LzUpdate in MainTrackLazy.cs): LazyTick(ms, pieces, left) is called once per tick that builds
    //     something, LazyPiece(kind, ms) once per piece built. Only 9 track build steps are listed now, to keep the room.
    // v7 (v5.172): a third lazy line lists every tick that built something as frame:ms/pieces (the frame counted from the start of the timer), up to 8 ticks.
    //     Only 8 track build steps are listed now. A tick of about 1800 ms is a tick that got the long first-tick time (LzFirstMs).
    // v8 (v5.174): Note(text) adds a line to the box (up to 4, each with the frame it was noted in). MainTrackLazy.cs uses it to say who switched on the long
    //     first-tick time (lzFirst = true) and in which frame. Only 7 track build steps are listed now.
    // The result is shown once on the drive screen. To remove: delete this file and its line in project.godot (and the Mark / Acc / Lazy / Note lines in MainTrackLazy.cs).
    public partial class StartTimerAuto : Node
    {
        static StartTimerAuto inst;
        readonly Dictionary<string, double> parts = new Dictionary<string, double>();
        readonly Dictionary<string, double> steps = new Dictionary<string, double>();                // v4: seconds per named step inside a build part
        readonly List<KeyValuePair<double, string>> gaps = new List<KeyValuePair<double, string>>();   // (seconds, text) of the long waits
        readonly List<double> frameMs = new List<double>();                                            // length of each frame while timing
        readonly Dictionary<string, double> lazyMs = new Dictionary<string, double>();               // v6: milliseconds spent building lazy pieces, per kind
        readonly Dictionary<string, int> lazyN = new Dictionary<string, int>();                      // v6: number of lazy pieces built, per kind
        readonly List<string> lzTickList = new List<string>();                                         // v7: frame:ms/pieces of every tick that built something
        readonly List<string> notes = new List<string>();                                              // v8: lines added by Note()
        int lzTicks, lzFirstPcs, lzLastLeft;                                                           // v6: ticks that built something, pieces of the first one, pieces still waiting after the last one
        double lzFirstMs, lzMaxMs;                                                                     // v6: length of the first such tick and of the longest
        string prevKey = "start of build";                                                             // the part that was noted before
        Node mainNode;                 // the Main node of this run (menu and drive live in it)
        FrontEnd front;                // its menu
        ulong begin, last, prevMark, prevFrame;
        int frames;
        bool homeSeen, timing, done;
        string state = "start", shown = "";
        CanvasLayer layer, statusLayer;
        Label status;

        public override void _Ready()
        {
            inst = this;
            GetTree().NodeAdded += OnAdded;
            statusLayer = new CanvasLayer { Layer = 102 };
            AddChild(statusLayer);
            status = new Label { Position = new Vector2(640f, 0f), MouseFilter = Control.MouseFilterEnum.Ignore };
            status.AddThemeFontSizeOverride("font_size", 14);
            status.AddThemeColorOverride("font_outline_color", new Color(0f, 0f, 0f, 1f));
            status.AddThemeConstantOverride("outline_size", 6);
            statusLayer.AddChild(status);
        }

        public override void _ExitTree() { GetTree().NodeAdded -= OnAdded; if (inst == this) inst = null; }

        // v4: called from inside a build step. The seconds since the previous Mark (or Acc) are given to this name.
        public static void Mark(string name)
        {
            var t = inst;
            if (t == null || !t.timing) return;
            ulong now = Time.GetTicksUsec();
            t.AddStep(name, (now - t.prevMark) / 1e6);
            t.prevMark = now;
        }

        // v4: for a step that is called many times (once per track piece): add up the seconds since t0 (from Time.GetTicksUsec()) under this name.
        public static void Acc(string name, ulong t0)
        {
            var t = inst;
            if (t == null || !t.timing) return;
            ulong now = Time.GetTicksUsec();
            t.AddStep(name, (now - t0) / 1e6);
            t.prevMark = now;
        }

        // v8: a free line for the box (only while the timer is running; at most 4 lines, each marked with the frame it was noted in).
        public static void Note(string text)
        {
            var t = inst;
            if (t == null || !t.timing) return;
            if (t.notes.Count < 4) t.notes.Add("f" + t.frames.ToString() + " " + text);
        }

        // v6: one lazy piece was built (kind = sleep, rail, form, gap, wire, mast, grass); ms = how long it took.
        public static void LazyPiece(string kind, double ms)
        {
            var t = inst;
            if (t == null || !t.timing) return;
            if (kind == null) kind = "other";
            t.lazyMs.TryGetValue(kind, out double oldMs); t.lazyMs[kind] = oldMs + ms;
            t.lazyN.TryGetValue(kind, out int oldN); t.lazyN[kind] = oldN + 1;
        }

        // v6: one LzUpdate tick that built something: its length in ms, the pieces it built, the pieces that were wanted but still waiting.
        // v7: also noted in the tick list: the frame (counted from the start of the timer), the ms and the pieces.
        public static void LazyTick(double ms, int pieces, int left)
        {
            var t = inst;
            if (t == null || !t.timing) return;
            if (t.lzTicks == 0) { t.lzFirstMs = ms; t.lzFirstPcs = pieces; }
            t.lzTicks++;
            if (ms > t.lzMaxMs) t.lzMaxMs = ms;
            t.lzLastLeft = left;
            if (t.lzTickList.Count < 8) t.lzTickList.Add(t.frames.ToString() + ":" + ((int)ms).ToString() + "/" + pieces.ToString());
        }

        void AddStep(string key, double seconds)
        {
            steps.TryGetValue(key, out double old);
            steps[key] = old + seconds;
        }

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
            parts.Clear(); steps.Clear(); gaps.Clear(); frameMs.Clear(); prevKey = "start of build";
            lazyMs.Clear(); lazyN.Clear(); lzTickList.Clear(); notes.Clear(); lzTicks = 0; lzFirstPcs = 0; lzLastLeft = 0; lzFirstMs = 0; lzMaxMs = 0;
            frames = 0; state = "timing";
            begin = last = prevMark = prevFrame = Time.GetTicksUsec();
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
            if (timing)
            {
                ulong tf = Time.GetTicksUsec();                       // v4: the phone's clock, not the engine's delta
                frameMs.Add((tf - prevFrame) / 1000.0); prevFrame = tf;
            }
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
            if (names[top] == "StrmOnFrame")
            {
                // v4: the jobs that run after the build: name the method that HitchTime called (and the one it called), not just "HitchTime"
                var clean = new List<string>();
                foreach (var nm in names) if (!nm.StartsWith("<")) clean.Add(nm);
                int h = clean.IndexOf("HitchTime");
                if (h >= 1) return "tick: " + clean[h - 1] + (h >= 2 ? " > " + clean[h - 2] : "");
            }
            return top > 0 ? names[top] + " > " + names[top - 1] : names[top];
        }

        void Show(double total)
        {
            var rows = new List<KeyValuePair<string, double>>(parts);
            rows.Sort((a, b) => b.Value.CompareTo(a.Value));
            var text = new System.Text.StringBuilder("Start-up: " + total.ToString("0.0") + " s (seconds per part)");
            for (int i = 0; i < rows.Count && i < 6; i++)
                text.Append("\n").Append(rows[i].Value.ToString("0.0")).Append("   ").Append(rows[i].Key);

            var srows = new List<KeyValuePair<string, double>>(steps);
            srows.Sort((a, b) => b.Value.CompareTo(a.Value));
            text.Append("\nTrack build steps (seconds):");
            if (srows.Count == 0) text.Append("\n(none seen)");
            for (int i = 0; i < srows.Count && i < 7; i++)
                text.Append("\n").Append(srows[i].Value.ToString("0.0")).Append("   ").Append(srows[i].Key);

            // v6: what the lazy track did after the build
            text.Append("\nLazy ticks: ").Append(lzTicks.ToString())
                .Append(", first ").Append(lzFirstMs.ToString("0")).Append(" ms (").Append(lzFirstPcs.ToString()).Append(" pcs), longest ")
                .Append(lzMaxMs.ToString("0")).Append(" ms, left ").Append(lzLastLeft.ToString());
            var lrows = new List<KeyValuePair<string, double>>(lazyMs);
            lrows.Sort((a, b) => b.Value.CompareTo(a.Value));
            var lk = new System.Text.StringBuilder("Lazy ms/pieces:");
            if (lrows.Count == 0) lk.Append(" (none)");
            for (int i = 0; i < lrows.Count && i < 7; i++)
            {
                lazyN.TryGetValue(lrows[i].Key, out int cnt);
                lk.Append(" ").Append(lrows[i].Key).Append(" ").Append(((int)lrows[i].Value).ToString()).Append("/").Append(cnt.ToString());
            }
            text.Append("\n").Append(lk.ToString());

            // v7: every tick that built something: frame:ms/pieces
            var tk = new System.Text.StringBuilder("Lazy tick list (frame:ms/pcs):");
            if (lzTickList.Count == 0) tk.Append(" (none)");
            for (int i = 0; i < lzTickList.Count; i++) tk.Append(" ").Append(lzTickList[i]);
            text.Append("\n").Append(tk.ToString());

            // v8: lines added by Note()
            for (int i = 0; i < notes.Count; i++) text.Append("\n").Append(notes[i]);

            gaps.Sort((a, b) => b.Key.CompareTo(a.Key));
            text.Append("\nBiggest waits (seconds):");
            if (gaps.Count == 0) text.Append("\n(none over 0.4 s)");
            for (int i = 0; i < gaps.Count && i < 2; i++) text.Append("\n").Append(gaps[i].Value);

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
            label.AddThemeFontSizeOverride("font_size", 14);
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
