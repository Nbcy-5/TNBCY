using Godot;

namespace TNBCY
{
    // Keeps the old coaches of MainSecThroatScene.cs only at the rail ends (z below SpRakeFrom); coaches further along the tracks are hidden.
    public partial class BushAuto
    {
        public override void _Ready()
        {
            var timer = new Timer { WaitTime = 1.0, Autostart = true };
            timer.Timeout += () =>
            {
                var m = GetTree()?.CurrentScene as Main;
                if (m != null) Step("Coach trim", () => m.SpTrimCoaches());
            };
            AddChild(timer);
        }
    }

    public partial class Main
    {
        const float SpRakeFrom = -1940f;

        internal void SpTrimCoaches()
        {
            foreach (var n in spNodes)
            {
                var mi = n as MeshInstance3D;
                if (mi == null || !GodotObject.IsInstanceValid(mi) || mi.Mesh == null || !mi.Visible) continue;
                var size = mi.Mesh.GetAabb().Size;
                bool coach = size.X < 3.4f && size.Y < 4.1f && size.Z > 21f && size.Z < 23f;
                if (coach && mi.Position.Z > SpRakeFrom) mi.Visible = false;
            }
        }
    }
}
