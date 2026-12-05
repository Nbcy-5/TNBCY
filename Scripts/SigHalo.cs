using Godot;

namespace TNBCY
{
    // v5.98: keeps the glow around each signal lamp in step with the lamp itself. The game lights a lamp by changing the lamp material,
    // so this node only looks at that material a few times a second and shows or hides the glow quad. Runs inside try/catch.
    public partial class SigHalo : Node3D
    {
        public StandardMaterial3D[] Lamps;
        public MeshInstance3D[] Halos;
        float t;

        public override void _Process(double delta)
        {
            t -= (float)delta; if (t > 0f) return; t = .15f;
            try
            {
                if (Lamps == null || Halos == null) return;
                for (int i = 0; i < Lamps.Length && i < Halos.Length; i++)
                {
                    var m = Lamps[i]; var h = Halos[i];
                    if (m == null || h == null || !GodotObject.IsInstanceValid(h)) continue;
                    var c = m.AlbedoColor;
                    bool on = m.EmissionEnabled || System.Math.Max(c.R, System.Math.Max(c.G, c.B)) > .45f;
                    if (h.Visible != on) h.Visible = on;
                }
            }
            catch (System.Exception) { }
        }
    }
}
