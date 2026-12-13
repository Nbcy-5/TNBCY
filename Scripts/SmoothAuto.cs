using Godot;

namespace TNBCY
{
    // v5.127: tiny autoload node, the same idea as BushAuto. Ten times a second it asks the game screen (Main) to run MainSmooth.cs.
    // Each part is timed (Main.HitchTime) so the "show fps" read-out can name the slowest one.
    public partial class SmoothAuto : Node
    {
        double acc;

        public override void _Process(double delta)
        {
            acc += delta;
            if (acc < .1) return;
            acc = 0;
            try
            {
                var tree = GetTree();
                if (tree == null) return;
                var m = tree.CurrentScene as Main;
                if (m == null && tree.Root != null)
                    foreach (Node ch in tree.Root.GetChildren()) { m = ch as Main; if (m != null) break; }
                if (m != null)
                {
                    m.HitchTime("Sg", () => m.SgTick());          // first: it adds and removes objects
                    m.HitchTime("Feed", () => m.FeedTick());
                    m.HitchTime("Smooth", () => m.SmoothTick());
                    m.HitchTime("Lite", () => m.LiteTick());
                }
            }
            catch (System.Exception ex) { GD.PrintErr("SmoothAuto: " + ex.Message); }
        }
    }
}
