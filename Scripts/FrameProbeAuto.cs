using Godot;

namespace TNBCY
{
    // Temporary lag test (autoload): shows where the frame time goes, as the worst value of the last 2 seconds.
    //   Game code = the engine's process time    Physics = physics step    Draw = CPU time spent preparing and drawing the picture
    // Only shown while driving. To remove: delete this file and its line in project.godot.
    public partial class FrameProbeAuto : Node
    {
        CanvasLayer layer;
        Label label;
        Rid view;
        double age, code, physics, draw;

        public override void _Ready()
        {
            layer = new CanvasLayer { Layer = 100, Visible = false };
            AddChild(layer);
            label = new Label { Position = new Vector2(560f, 205f), MouseFilter = Control.MouseFilterEnum.Ignore };
            label.AddThemeFontSizeOverride("font_size", 18);
            label.AddThemeColorOverride("font_outline_color", Colors.Black);
            label.AddThemeConstantOverride("outline_size", 6);
            layer.AddChild(label);
            view = GetViewport().GetViewportRid();
            RenderingServer.ViewportSetMeasureRenderTime(view, true);
        }

        public override void _Process(double delta)
        {
            code = System.Math.Max(code, Performance.GetMonitor(Performance.Monitor.TimeProcess) * 1000.0);
            physics = System.Math.Max(physics, Performance.GetMonitor(Performance.Monitor.TimePhysicsProcess) * 1000.0);
            draw = System.Math.Max(draw, RenderingServer.ViewportGetMeasuredRenderTimeCpu(view) + RenderingServer.GetFrameSetupTimeCpu());
            age += delta;
            if (age < 2.0) return;
            layer.Visible = GetTree().CurrentScene is Main;
            label.Text = "Game code " + code.ToString("0") + "ms  Physics " + physics.ToString("0") + "ms  Draw " + draw.ToString("0") + "ms";
            age = 0; code = 0; physics = 0; draw = 0;
        }
    }
}
