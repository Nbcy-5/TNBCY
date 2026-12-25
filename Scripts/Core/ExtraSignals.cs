using Godot;

namespace TNBCY
{
    // v5.98: extra automatic block signals on the Down and Up mains, so the long stretches between stations are no longer 2-3 km without a signal.
    // They are added to the route data before the Secunderabad / limit rebuild (LimitBuilder.Expand), so they follow any later edge cut.
    // They are plain signals (not held, not guard): they show green / yellow / red like the others and make a following train keep a block behind the one ahead.
    // A row is "id:edge:offset in metres". A row whose edge does not exist, or that lies within 150 m of another signal on the same edge, is skipped.
    // Enabled = false switches the whole thing off. Everything runs inside try/catch.
    // DRAFT: this is also where the new tracks beside the Down main (Scripts/Core/NewTracks.cs) are added to the plain route data, because this is the
    // first step of the route set-up and it runs before the Secunderabad / limit rebuild. NewTracks.Enabled = false switches them off.
    // DRAFT: the Moula Ali sketch rebuild (Scripts/Core/MoulaliStation.cs) runs just before them, so the new tracks follow its curves. MoulaliStation.Enabled = false switches it off.
    // DRAFT: the loop line and siding beside the Up main (Scripts/Core/UpTracks.cs) are added right after the Down side ones. UpTracks.Enabled = false switches them off.
    // DRAFT: the outer loops and sidings on both sides (Scripts/Core/OuterTracks.cs) come last, because they branch off the tracks above. OuterTracks.Enabled = false switches them off.
    // v5.180: the Malkajgiri line (Scripts/Core/MalkajgiriLine.cs) is added after all of them, so it can check that it does not clash with any of them. MalkajgiriLine.Enabled = false switches it off.
    // v5.191: its loop-to-Up-line crossovers and its extension to the Moula Ali east end (Scripts/Core/MalkajgiriEast.cs) follow it. MalkajgiriEast.Enabled = false switches them off.
    // v5.192: then the station area is raised to flyover height (Scripts/Core/MalkajgiriRaise.cs). MalkajgiriRaise.Enabled = false puts it back on the ground.
    public static class ExtraSignals
    {
        public static bool Enabled = true;

        static readonly string[] Plan =
        {
            // Down main (Secunderabad -> Ghatkesar)
            "DA1:d1:350", "DA2:d3:350", "DA3:d5:700", "DA4:d7:500", "DA5:d7:2300", "DA6:d10:600",
            "DA7:d12:400", "DA8:d12:2300", "DA9:d16:500", "DA10:d17:750", "DA11:d17:2250",
            // Up main (Ghatkesar -> Secunderabad), UA12 is the home signal before the Secunderabad throat
            "UA1:u0:2900", "UA2:u1:600", "UA3:u5:700", "UA4:u5:1500", "UA5:u7:650", "UA6:u10:500",
            "UA7:u10:1500", "UA8:u10:2700", "UA9:u12:1000", "UA10:u13:250", "UA11:u15:250", "UA12:u16:450"
        };

        public static int Add(NetworkSpec net)
        {
            int added = 0;
            try { MoulaliStation.Apply(net); }      // never throws; logs and leaves the route as it was on any fault
            catch (System.Exception ex) { GD.PrintErr("Moula Ali rebuild skipped: " + ex.Message); }
            try { NewTracks.Add(net); }      // never throws; logs and leaves the route as it was on any fault
            catch (System.Exception ex) { GD.PrintErr("New tracks skipped: " + ex.Message); }
            try { UpTracks.Add(net); }      // never throws; logs and leaves the route as it was on any fault
            catch (System.Exception ex) { GD.PrintErr("Up tracks skipped: " + ex.Message); }
            try { OuterTracks.Add(net); }      // never throws; logs and leaves the route as it was on any fault
            catch (System.Exception ex) { GD.PrintErr("Outer tracks skipped: " + ex.Message); }
            try { MalkajgiriLine.Add(net); }      // never throws; logs and leaves the route as it was on any fault
            catch (System.Exception ex) { MalkajgiriLine.Ready = false; GD.PrintErr("Malkajgiri line skipped: " + ex.Message); }
            try { MalkajgiriEast.Add(net); }      // does nothing when the Malkajgiri line was not added
            catch (System.Exception ex) { GD.PrintErr("Malkajgiri east part skipped: " + ex.Message); }
            try { MalkajgiriRaise.Add(net); }     // heights only; does nothing when the Malkajgiri line was not added
            catch (System.Exception ex) { GD.PrintErr("Malkajgiri raise skipped: " + ex.Message); }
            // DRAFT: the sketch station is built here (LimitBuilder's later call then finds it done), so the P1 / P2 joins can be added to it
            try { SecunderabadSketchStation.Apply(net); SecThroatJoins.Add(net); }
            catch (System.Exception ex) { GD.PrintErr("Secunderabad joins skipped: " + ex.Message); }
            try
            {
                if (!Enabled || net == null || net.signals == null || net.edges == null) return 0;
                foreach (var row in Plan)
                {
                    var f = row.Split(':'); if (f.Length != 3) continue;
                    float off;
                    if (!float.TryParse(f[2], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out off)) continue;
                    string id = f[0], edge = f[1];
                    bool haveEdge = false;
                    foreach (var e in net.edges) if (e.id == edge) { haveEdge = true; break; }
                    if (!haveEdge) continue;
                    bool clash = false;
                    foreach (var s in net.signals)
                        if (s.id == id || (s.edge == edge && Mathf.Abs(s.offsetM - off) < 150f)) { clash = true; break; }
                    if (clash) continue;
                    net.signals.Add(new NetSignalSpec { id = id, edge = edge, offsetM = off, held = false, holdSeconds = 0f, dir = edge[0] == 'u' ? "U" : "D", guard = false });
                    added++;
                }
                if (added > 0) GD.Print("Extra signals added: " + added);
            }
            catch (System.Exception ex) { GD.PrintErr("Extra signals skipped: " + ex.Message); }
            return added;
        }
    }
}
