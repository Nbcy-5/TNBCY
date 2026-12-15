using Godot;
using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;

namespace TNBCY
{
    // Temporary lag test (autoload): shows the worst value of the last 2 seconds for
    //   Scripts = from the start of the frame until every _Process has run    Draw = CPU time spent preparing and drawing the picture
    //   Frame = the whole frame, waiting included
    // "Count objects" lists what is in front of the camera, biggest groups first. It only reads, nothing is changed.
    //   A group is named after the field of Main that holds its material or mesh, if there is one.
    // "Time scripts" lists the time each script's _Process takes per frame (average / worst of 2 seconds). While it is on,
    //   a small timer node runs between each two scripts; their order stays the same. Closing the list restores everything.
    // Only shown while driving. To remove: delete this file and its line in project.godot.
    public partial class FrameProbeAuto : Node
    {
        CanvasLayer layer;
        Label label, list;
        Button button, timeButton;
        Rid view;
        ulong start;
        double age, scripts, draw, frame;

        // script timer
        FrameProbeAuto owner;              // set only on the small timer nodes
        int mark;
        bool timing;
        Node timedScene;
        readonly List<Node> timed = new List<Node>();
        readonly List<int> oldPriority = new List<int>();
        readonly List<string> timedName = new List<string>();
        readonly List<FrameProbeAuto> marks = new List<FrameProbeAuto>();
        double[] sum, worst;
        ulong lastMark;
        int frames;
        double timeAge;

        public override void _Ready()
        {
            if (owner != null) return;
            ProcessPriority = 1000000;       // this _Process runs after all the others
            layer = new CanvasLayer { Layer = 100, Visible = false };
            AddChild(layer);
            label = MakeLabel(new Vector2(560f, 250f));
            button = MakeButton(new Vector2(560f, 282f), "Count objects");
            button.Pressed += ToggleCount;
            timeButton = MakeButton(new Vector2(800f, 282f), "Time scripts");
            timeButton.Pressed += ToggleTime;
            list = MakeLabel(new Vector2(330f, 334f));
            var back = new StyleBoxFlat { BgColor = new Color(0f, 0f, 0f, 0.8f) };
            back.SetContentMarginAll(8f);
            list.AddThemeStyleboxOverride("normal", back);
            list.Visible = false;
            view = GetViewport().GetViewportRid();
            RenderingServer.ViewportSetMeasureRenderTime(view, true);
            GetTree().ProcessFrame += MarkStart;
        }

        Label MakeLabel(Vector2 at)
        {
            var l = new Label { Position = at, MouseFilter = Control.MouseFilterEnum.Ignore };
            l.AddThemeFontSizeOverride("font_size", 18);
            l.AddThemeColorOverride("font_outline_color", Colors.Black);
            l.AddThemeConstantOverride("outline_size", 6);
            layer.AddChild(l);
            return l;
        }

        Button MakeButton(Vector2 at, string text)
        {
            var b = new Button { Position = at, CustomMinimumSize = new Vector2(230f, 44f), FocusMode = Control.FocusModeEnum.None, Text = text };
            b.AddThemeFontSizeOverride("font_size", 18);
            layer.AddChild(b);
            return b;
        }

        public override void _ExitTree() { if (owner == null) GetTree().ProcessFrame -= MarkStart; }

        void MarkStart() { start = Time.GetTicksUsec(); }

        void ToggleCount()
        {
            bool show = button.Text == "Count objects";
            if (timing) StopTiming();
            list.Visible = show;
            button.Text = show ? "Close list" : "Count objects";
            if (!show) return;
            try { list.Text = Census(); }
            catch (Exception e) { list.Text = "Count failed: " + e.Message; }
        }

        void ToggleTime()
        {
            if (timing) { StopTiming(); list.Visible = false; return; }
            button.Text = "Count objects";
            list.Visible = true;
            list.Text = "timing...";
            try { StartTiming(); }
            catch (Exception e) { StopTiming(); list.Text = "Timing failed: " + e.Message; }
        }

        // Every node that runs _Process, in the order the engine runs them: by priority, then by place in the tree.
        void StartTiming()
        {
            var found = new List<Node>();
            Collect(GetTree().Root, found);
            var order = new List<int>();
            for (int i = 0; i < found.Count; i++) order.Add(i);
            order.Sort((a, b) => found[a].ProcessPriority != found[b].ProcessPriority ? found[a].ProcessPriority.CompareTo(found[b].ProcessPriority) : a.CompareTo(b));
            timing = true;
            timeButton.Text = "Stop timing";
            timedScene = GetTree().CurrentScene;
            AddMark(-1, -500001);
            for (int i = 0; i < order.Count; i++)
            {
                Node n = found[order[i]];
                timed.Add(n);
                oldPriority.Add(n.ProcessPriority);
                string type = n.GetType().Name, name = n.Name.ToString();
                timedName.Add(name.StartsWith("@") || name == type ? type : type + " " + name);
                n.ProcessPriority = -500000 + i * 2;
                AddMark(i, -500000 + i * 2 + 1);
            }
            sum = new double[timed.Count + 1];        // the last slot is what runs before the first _Process
            worst = new double[timed.Count + 1];
            frames = 0; timeAge = 0; lastMark = 0;
        }

        void Collect(Node n, List<Node> found)
        {
            if (n == this) return;
            if (n.IsProcessing()) found.Add(n);
            foreach (Node c in n.GetChildren(true)) Collect(c, found);
        }

        void AddMark(int index, int priority)
        {
            var m = new FrameProbeAuto { owner = this, mark = index, ProcessPriority = priority };
            marks.Add(m);
            AddChild(m);
        }

        void Hit(int index)
        {
            ulong now = Time.GetTicksUsec();
            if (sum == null) return;
            int slot = index < 0 ? timed.Count : index;
            ulong from = index < 0 ? start : lastMark;
            lastMark = now;
            if (from == 0 || from > now) return;
            double ms = (now - from) / 1000.0;
            sum[slot] += ms;
            worst[slot] = Math.Max(worst[slot], ms);
        }

        void StopTiming()
        {
            timing = false;
            timeButton.Text = "Time scripts";
            for (int i = 0; i < timed.Count; i++)
                if (GodotObject.IsInstanceValid(timed[i])) timed[i].ProcessPriority = oldPriority[i];
            foreach (var m in marks) m.QueueFree();
            marks.Clear(); timed.Clear(); oldPriority.Clear(); timedName.Clear();
            sum = null; worst = null;
        }

        void ShowTimes()
        {
            var rows = new List<int>();
            for (int i = 0; i <= timed.Count; i++) rows.Add(i);
            rows.Sort((a, b) => sum[b].CompareTo(sum[a]));
            double total = 0;
            foreach (double s in sum) total += s;
            var text = new System.Text.StringBuilder("Scripts per frame: " + (total / frames).ToString("0.0") + " ms (average / worst)");
            for (int r = 0; r < rows.Count && r < 12; r++)
            {
                int i = rows[r];
                text.Append("\n").Append((sum[i] / frames).ToString("0.0")).Append(" / ").Append(worst[i].ToString("0")).Append("   ")
                    .Append(i == timed.Count ? "before the first script (timed ticks)" : timedName[i]);
            }
            list.Text = text.ToString();
            Array.Clear(sum, 0, sum.Length); Array.Clear(worst, 0, worst.Length);
            frames = 0; timeAge = 0;
        }

        // Material and mesh instance id -> name of the field of Main that holds it.
        static Dictionary<ulong, string> FieldNames(Node main)
        {
            var names = new Dictionary<ulong, string>();
            const BindingFlags all = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
            foreach (FieldInfo f in main.GetType().GetFields(all))
            {
                object value = f.GetValue(main);
                if (value is IDictionary map) value = map.Values;
                if (value is Resource one) Remember(names, one, f.Name);
                else if (value is IEnumerable many && !(value is string))
                {
                    int n = 0;
                    foreach (object item in many)
                    {
                        if (item is Resource r) Remember(names, r, f.Name);
                        if (++n >= 300) break;
                    }
                }
            }
            return names;
        }

        static void Remember(Dictionary<ulong, string> names, Resource r, string name)
        {
            if (GodotObject.IsInstanceValid(r) && (r is Material || r is Mesh)) names.TryAdd(r.GetInstanceId(), name);
        }

        string Census()
        {
            Node main = GetTree().CurrentScene;
            Camera3D cam = GetViewport().GetCamera3D();
            if (main == null || cam == null) return "No camera";
            var names = FieldNames(main);
            var planes = cam.GetFrustum();
            Vector3 eye = cam.GlobalPosition;
            var groups = new Dictionary<string, (int objects, int parts)>();
            int objects = 0, parts = 0;
            var todo = new Stack<Node>();
            todo.Push(main);
            while (todo.Count > 0)
            {
                Node node = todo.Pop();
                foreach (Node child in node.GetChildren()) todo.Push(child);
                if (!(node is GeometryInstance3D g) || !g.IsVisibleInTree() || (g.Layers & cam.CullMask) == 0) continue;
                Aabb box = g.GlobalTransform * g.GetAabb();
                float far = eye.DistanceTo(box.GetCenter());
                if (g.VisibilityRangeEnd > 0f && far > g.VisibilityRangeEnd) continue;
                if (far < g.VisibilityRangeBegin || Outside(box, planes)) continue;

                Mesh mesh = g is MeshInstance3D mi ? mi.Mesh : g is MultiMeshInstance3D mm ? mm.Multimesh?.Mesh : null;
                int surfaces = mesh != null ? Math.Max(1, mesh.GetSurfaceCount()) : 1;
                string key = GroupName(g, mesh, names);
                if (g is MultiMeshInstance3D) key += " (batch)";
                groups.TryGetValue(key, out var t);
                groups[key] = (t.objects + 1, t.parts + surfaces);
                objects++;
                parts += surfaces;
            }

            var sorted = new List<KeyValuePair<string, (int objects, int parts)>>(groups);
            sorted.Sort((a, b) => b.Value.parts.CompareTo(a.Value.parts));
            var text = new System.Text.StringBuilder("In view: " + objects + " objects, " + parts + " parts (objects / parts)");
            for (int i = 0; i < sorted.Count && i < 14; i++)
                text.Append("\n").Append(sorted[i].Value.objects).Append(" / ").Append(sorted[i].Value.parts).Append("   ").Append(sorted[i].Key);
            return text.ToString();
        }

        static bool Outside(Aabb box, Godot.Collections.Array<Plane> planes)
        {
            foreach (Plane p in planes)
            {
                int over = 0;
                for (int i = 0; i < 8; i++) if (p.IsPointOver(box.GetEndpoint(i))) over++;
                if (over == 8) return true;
            }
            return false;
        }

        static string GroupName(GeometryInstance3D g, Mesh mesh, Dictionary<ulong, string> names)
        {
            if (g is Label3D) return "3D text";
            Material mat = g.MaterialOverride;
            if (mat == null && g is MeshInstance3D mi && mesh != null && mesh.GetSurfaceCount() > 0) mat = mi.GetSurfaceOverrideMaterial(0);
            if (mat == null && mesh != null && mesh.GetSurfaceCount() > 0) mat = mesh.SurfaceGetMaterial(0);
            if (mat != null && names.TryGetValue(mat.GetInstanceId(), out string byMat)) return byMat;
            if (mesh != null && names.TryGetValue(mesh.GetInstanceId(), out string byMesh)) return byMesh;

            // Not held by Main: describe it by the nearest named parent, shape and texture or colour.
            string owner = "";
            for (Node n = g; n != null && !(n is Main); n = n.GetParent())
                if (!n.Name.ToString().StartsWith("@")) { owner = n.Name.ToString() + " "; break; }
            string shape = mesh != null ? mesh.GetClass().Replace("Mesh", "") : g.GetClass();
            string look = "";
            if (mat is BaseMaterial3D b)
                look = b.AlbedoTexture != null && b.AlbedoTexture.ResourcePath != "" ? b.AlbedoTexture.ResourcePath.GetFile() : "#" + b.AlbedoColor.ToHtml(false);
            return owner + shape + " " + look;
        }

        public override void _Process(double delta)
        {
            if (owner != null) { owner.Hit(mark); return; }
            if (timing)
            {
                if (GetTree().CurrentScene != timedScene) { StopTiming(); list.Visible = false; }
                else
                {
                    frames++; timeAge += delta;
                    if (timeAge >= 2.0) ShowTimes();
                }
            }
            if (start != 0) scripts = Math.Max(scripts, (Time.GetTicksUsec() - start) / 1000.0);
            draw = Math.Max(draw, RenderingServer.ViewportGetMeasuredRenderTimeCpu(view) + RenderingServer.GetFrameSetupTimeCpu());
            frame = Math.Max(frame, delta * 1000.0);
            age += delta;
            if (age < 2.0) return;
            layer.Visible = GetTree().CurrentScene is Main;
            label.Text = "Scripts " + scripts.ToString("0") + "ms  Draw " + draw.ToString("0") + "ms  Frame " + frame.ToString("0") + "ms";
            age = 0; scripts = 0; draw = 0; frame = 0;
        }
    }
}
