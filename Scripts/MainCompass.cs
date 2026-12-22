using Godot;

namespace TNBCY
{
    // v5.176: compass for the HUD (HudBar.cs).
    // Geography of the game: the route Secunderabad -> Ghatkesar runs along -Z and that direction is EAST,
    // so +X is south and -X is north. (Older comments that say "west" or "east" mean left and right of the track in game axes.)
    // The sun and the moon use the same directions in RzLook (MainRealism.cs): east at sunrise, south at noon, west at sunset.
    // Called from RzTick (MainRealism.cs) inside try/catch, so a fault can only leave the compass chip out.
    public partial class Main
    {
        void CompassUpdate()
        {
            try
            {
                if (hudBar == null || sc == null || sc.Train == null) return;
                var e = sc.Train.FrontSeg.Edge; if (e == null) return;
                Vector3 d = e.DirAt(Mathf.Clamp(sc.Train.FrontOffset, 0f, e.Length));
                if (d.X * d.X + d.Z * d.Z < 1e-6f) return;
                // bearing clockwise from north: north = -X, east = -Z
                hudBar.Heading = Mathf.PosMod(Mathf.RadToDeg(Mathf.Atan2(-d.Z, -d.X)), 360f);
                hudBar.HeadingOk = true;
            }
            catch (System.Exception ex) { GD.PrintErr("Compass v5.176: " + ex.Message); }
            // v5.179: this runs every frame of a drive, so it also starts the railway flyover (MainRailFlyover.cs) once the scenery is ready; it only checks a flag after that
            try { RfoTick(); } catch (System.Exception ex) { GD.PrintErr("Rail flyover tick: " + ex.Message); }
            // v5.180: and the Malkajgiri station scenery (MainMalkajgiriStation.cs), the same way
            try { MksTick(); } catch (System.Exception ex) { GD.PrintErr("Malkajgiri station tick: " + ex.Message); }
        }
    }
}
