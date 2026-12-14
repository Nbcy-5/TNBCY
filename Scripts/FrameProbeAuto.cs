using Godot;

namespace TNBCY
{
    // Temporary lag test (autoload): shows the worst value of the last 2 seconds for
    //   Scripts = from the start of the frame until every _Process has run    Draw = CPU time spent preparing and drawing the picture
    //   Frame = the whole frame, waiting included
    // Also a resolution test: the 3D view is drawn at 70% of its normal width and height. The HUD is not affected.
    //   Tap the button to switch between 70% and normal on the same stretch of track.
    // Only shown while driving. To remove: delete this file and its line in project.godot.
    public partial class FrameProbeAuto : Node
    {
        const float TestFactor = 0.7f;
        CanvasLayer layer;
        Label label;
        Button button;
        Rid view;
        ulong start;
        double age, scripts, draw, frame;
        bool reduced = true;
        float normal = 1f, applied = -1f;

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
            button = new Button { Position = new Vector2(560f, 282f), CustomMinimumSize = new Vector2(230f, 44f), FocusMode = Control.FocusModeEnum.None };
            button.AddThemeFontSizeOverride("font_size", 18);
            button.Pressed += Toggle;
            layer.AddChild(button);
            view = GetViewport().GetViewportRid();
            RenderingServer.ViewportSetMeasureRenderTime(view, true);
            GetTree().ProcessFrame += MarkStart;
        }

        public override void _ExitTree() { GetTree().ProcessFrame -= MarkStart; }

        void MarkStart() { start = Time.GetTicksUsec(); }

        void Toggle()
        {
            reduced = !reduced;
            age = 0; scripts = 0; draw = 0; frame = 0;   // start a fresh 2 seconds for the new setting
            label.Text = "measuring...";
            ApplyScale();
        }

        // If the game itself changes the 3D scale (quality setting), that becomes the new "normal".
        void ApplyScale()
        {
            Viewport root = GetViewport();
            float now = root.Scaling3DScale;
            if (!Mathf.IsEqualApprox(now, applied)) normal = now;
            applied = reduced ? normal * TestFactor : normal;
            if (!Mathf.IsEqualApprox(now, applied)) root.Scaling3DScale = applied;
            button.Text = "3D " + Mathf.RoundToInt(applied * 100f) + "% (tap to switch)";
        }

        public override void _Process(double delta)
        {
            bool driving = GetTree().CurrentScene is Main;
            if (driving) ApplyScale();
            if (start != 0) scripts = System.Math.Max(scripts, (Time.GetTicksUsec() - start) / 1000.0);
            draw = System.Math.Max(draw, RenderingServer.ViewportGetMeasuredRenderTimeCpu(view) + RenderingServer.GetFrameSetupTimeCpu());
            frame = System.Math.Max(frame, delta * 1000.0);
            age += delta;
            if (age < 2.0) return;
            layer.Visible = driving;
            label.Text = "Scripts " + scripts.ToString("0") + "ms  Draw " + draw.ToString("0") + "ms  Frame " + frame.ToString("0") + "ms"
                + (GetViewport().GetCamera3D() == null ? "  (3D is elsewhere: test not valid)" : "");
            age = 0; scripts = 0; draw = 0; frame = 0;
        }
    }
}
