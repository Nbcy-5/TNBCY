using Godot;
using System.Collections.Generic;
using System.Diagnostics;

namespace TNBCY
{
    // Temporary test (autoload): how long the drive takes to build, and which parts of Main take that time.
    // The game menu and the drive are the same Main node, so the timer starts when the menu is hidden (Play pressed) and not when Main is added.
    // While the drive is building, about every 30 ms it notes which method of Main is adding objects, and gives the time since the
    // last note to that method. So the figures are estimates. Nothing in the game is changed.
    // The result is shown once on the drive screen (top, near the middle). To remove: delete this file and its line in project.godot.
    public partial class StartTimerAuto : Node
    {
        readonly Dictionary<string, double> parts = new Dictionary<string, double>();
        Node mainNode;                 // the Main node of this run (menu and drive live in it)
        Node main;                     // set only while a drive is being timed
        ulong begin, last;
        int frames;
        bool homeSeen;
        CanvasLayer layer;

        public override void _Ready()
        {
            SetProcess(false);
            GetTree().NodeAdded += OnAdded;
        }

        public override void _ExitTree() { GetTree().NodeAdded -= OnAdded; }

        void OnAdded(Node n)
        {
            if (n is Main)
            {
                Close();
                mainNode = n; main = null; homeSeen = false;
                SetProcess(false);
                return;
            }
            if (n is FrontEnd fe && mainNode != null)
            {
                homeSeen = fe.Visible;
                fe.VisibilityChanged += () => OnHome(fe);
                return;
            }
            if (main == null) return;
            ulong now = Time.GetTicksUsec();
            if (now - last < 30000) return;
            Add(Caller(n), (now - last) / 1e6);
            last = Time.GetTicksUsec();
        }

        // The menu showing means a drive may start next. The menu hiding (after it was shown) means Play was pressed: start timing.
        void OnHome(FrontEnd fe)
        {
            if (!GodotObject.IsInstanceValid(fe)) return;
            if (fe.Visible) { homeSeen = true; return; }
            if (!homeSeen || mainNode == null || !GodotObject.IsInstanceValid(mainNode)) return;
            homeSeen = false;
            Close();
            main = mainNode; parts.Clear(); frames = 0;
            begin = last = Time.GetTicksUsec();
            SetProcess(true);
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

        public override void _Process(double delta)
        {
            if (main == null) { SetProcess(false); return; }
            if (!GodotObject.IsInstanceValid(main)) { main = null; return; }
            if (++frames < 10) return;          // the first frames still build the track around the start
            double total = (Time.GetTicksUsec() - begin) / 1e6;
            Add("after the last object", (Time.GetTicksUsec() - last) / 1e6);
            main = null;
            SetProcess(false);
            Show(total);
        }

        void Show(double total)
        {
            var rows = new List<KeyValuePair<string, double>>(parts);
            rows.Sort((a, b) => b.Value.CompareTo(a.Value));
            var text = new System.Text.StringBuilder("Start-up: " + total.ToString("0.0") + " s (seconds per part)");
            for (int i = 0; i < rows.Count && i < 12; i++)
                text.Append("\n").Append(rows[i].Value.ToString("0.0")).Append("   ").Append(rows[i].Key);
            GD.Print(text.ToString());

            layer = new CanvasLayer { Layer = 101 };
            AddChild(layer);
            var close = new Button { Position = new Vector2(330f, 100f), CustomMinimumSize = new Vector2(230f, 44f), FocusMode = Control.FocusModeEnum.None, Text = "Close" };
            close.AddThemeFontSizeOverride("font_size", 18);
            close.Pressed += Close;
            layer.AddChild(close);
            var label = new Label { Position = new Vector2(330f, 150f), Text = text.ToString(), MouseFilter = Control.MouseFilterEnum.Ignore };
            label.AddThemeFontSizeOverride("font_size", 18);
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
