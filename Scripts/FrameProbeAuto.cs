using Godot;

namespace TNBCY
{
    // Temporary lag test (autoload): shows the worst value of the last 2 seconds for
    //   Scripts = from the start of the frame until every _Process has run    Draw = CPU time spent preparing and drawing the picture
    //   Frame = the whole frame, waiting included
    // Only shown while driving. To remove: delete this file and its line in project.godot.
    public partial class FrameProbeAuto : Node
    {
        CanvasLayer layer;
        Label label;
        Rid view;
        ulong start;
        double age, scripts, draw, frame;

        public override void _Ready()
        {
            ProcessPriority = 1000000;       // this _Process runs after all the others
            layer = new CanvasLayer { Layer = 100, Visible = false };
            AddChild(layer);
            label = new Label { Position = new Vector2(560f, 250f), MouseFilter = Control.MouseFilterEnum.Ignore };
            label.AddThemeFontSizeOverride("font_size", 18);
            label.AddThemeColorOverride("font_outline_color", Colors.Black);
            label.AddThemeConstantOverride("outline_size", 6);
            layer.AddChild(label);
            view = GetViewport().GetViewportRid();
            RenderingServer.ViewportSetMeasureRenderTime(view, true);
            GetTree().ProcessFrame += MarkStart;
        }

        public override void _ExitTree() { GetTree().ProcessFrame -= MarkStart; }

        void MarkStart() { start = Time.GetTicksUsec(); }

        public override void _Process(double delta)
        {
            if (start != 0) scripts = System.Math.Max(scripts, (Time.GetTicksUsec() - start) / 1000.0);
            draw = System.Math.Max(draw, RenderingServer.ViewportGetMeasuredRenderTimeCpu(view) + RenderingServer.GetFrameSetupTimeCpu());
            frame = System.Math.Max(frame, delta * 1000.0);
            age += delta;
            if (age < 2.0) return;
            layer.Visible = GetTree().CurrentScene is Main;
            label.Text = "Scripts " + scripts.ToString("0") + "ms  Draw " + draw.ToString("0") + "ms  Frame " + frame.ToString("0") + "ms";
            age = 0; scripts = 0; draw = 0; frame = 0;
        }
    }
}
