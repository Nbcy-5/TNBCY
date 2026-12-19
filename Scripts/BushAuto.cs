using Godot;

namespace TNBCY
{
    // v5.116: tiny autoload node, the same idea as FarFix. Twice a second it asks the game screen (Main) to place the hedge bushes (MainBushes.cs).
    // Does nothing once they are placed, and any fault is caught, so it can never stop the game.
    // v5.146: also calls EmbExtraTick (MainEmbankLook.cs): poles on the ground, bushes on the slope.
    // v5.148: also calls SecOldTick (MainSecOldWalls.cs): old brick walls, road and street lamps at Secunderabad.
    // v5.149: also calls EmbLook2Tick (MainEmbankBlend.cs, before EmbExtraTick) and SecFenceTick (MainSecFences.cs).
    // v5.154: also calls ScnTick (MainScnRules.cs): the between-the-tracks rule, streets and lamps in the building areas, night lights.
    // v5.156: also calls KmMarkTick (MainKmMarks.cs): km posts, station beacons and the km readout (a review aid, switched in the pause menu).
    // v5.160: also calls UtTick (MainUpTracks.cs): buffer stop and stabled rake on the siding beside the Up main.
    // v5.162: also calls OtTick (MainOuterTracks.cs): buffer stops and stabled rakes on the two outer sidings.
    // v5.164: also calls CorTick (MainSecCorridor.cs): service road and street lamps from km 2.5 to the road tunnel.
    // v5.166: also calls CutTick (MainCutting.cs): the rail cutting on the approach to Moula Ali.
    // v5.169: also calls LmkTick (MainSecLandmarks.cs): factory, party office, memorial hall and 4-5 storey blocks from Secunderabad to the road tunnel.
    public partial class BushAuto : Node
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
                if (m != null) { m.BushTick(); m.TsbTick(); m.EmbLook2Tick(); m.EmbExtraTick(); m.SecOldTick(); m.SecFenceTick(); m.ScnTick(); m.CorTick(); m.KmMarkTick(); m.UtTick(); m.OtTick(); m.CutTick(); m.LmkTick(); }
            }
            catch (System.Exception ex) { GD.PrintErr("BushAuto: " + ex.Message); }
        }
    }
}
