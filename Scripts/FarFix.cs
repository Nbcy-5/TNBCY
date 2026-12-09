using Godot;

namespace TNBCY
{
    // v5.95: tiny autoload node. Twice a second it asks the game screen (Main) to run the one-time far track smoothing (MainFarFix.cs).
    // Does nothing once that has run, and any fault is caught, so it can never stop the game.
    public partial class FarFix : Node
    {
        double acc;

        public override void _Process(double delta)
        {
            acc += delta;
            if (acc < .5) return;
            acc = 0;
            try
            {
                var tree = GetTree();
                if (tree == null) return;
                var m = tree.CurrentScene as Main;
                if (m == null && tree.Root != null)
                    foreach (Node ch in tree.Root.GetChildren()) { m = ch as Main; if (m != null) break; }
                if (m != null) m.FarFixTick();
            }
            catch (System.Exception ex) { GD.PrintErr("FarFix: " + ex.Message); }
        }
    }
}
