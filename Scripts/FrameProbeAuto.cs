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
    // Only shown while driving. To remove: delete this file and its line in project.godot.
    public partial class FrameProbeAuto : Node
    {
        CanvasLayer layer;
        Label label, list;
        Button button;
        Rid view;
        ulong start;
        double age, scripts, draw, frame;

        public override void _Ready()
        {
            ProcessPriority = 1000000;       // this _Process runs after all the others
            layer = new CanvasLayer { Layer = 100, Visible = false };
            AddChild(layer);
            label = MakeLabel(new Vector2(560f, 250f));
            button = new Button { Position = new Vector2(560f, 282f), CustomMinimumSize = new Vector2(230f, 44f), FocusMode = Control.FocusModeEnum.None, Text = "Count objects" };
            button.AddThemeFontSizeOverride("font_size", 18);
            button.Pressed += Toggle;
            layer.AddChild(button);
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

        public override void _ExitTree() { GetTree().ProcessFrame -= MarkStart; }

        void MarkStart() { start = Time.GetTicksUsec(); }

        void Toggle()
        {
            list.Visible = !list.Visible;
            button.Text = list.Visible ? "Close list" : "Count objects";
            if (!list.Visible) return;
            try { list.Text = Census(); }
            catch (Exception e) { list.Text = "Count failed: " + e.Message; }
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
                string key = Name(g, mesh, names);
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

        static string Name(GeometryInstance3D g, Mesh mesh, Dictionary<ulong, string> names)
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
