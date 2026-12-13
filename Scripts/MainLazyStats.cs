using Godot;
using System.Collections.Generic;

namespace TNBCY
{
    // Lines 3 and 4 of the "show fps" read-out: what is built right now, so the effect of the lazy track, the lazy forest and the 2 km tiles can be measured,
    // and what is still built all at once.
    // Line 3:
    //   Nodes = all nodes in the game scene (engine count)
    //   Trk a/b = lazy track pieces built now / all pieces of the route (sleepers, ballast, rails, formation, overhead line, grass)
    //   For a/b = Forest HD patches built now / all patches of the route
    //   Tiles a/b = 2 km tiles in the scene now / all tiles ("wait" until the scenery passes are done and the tiles start to work)
    //   Bld = the longest time one lazy-track build tick took in the last 4 seconds, in ms (a high value while driving = a frame hitch from building)
    // Hitch line (MainStreaming.cs): "Peak frame N ms | slowest: name ms ..." = the longest frame and the slowest parts of the ticks in the last 4 seconds.
    // Line 4 ("Eager", only when LazyCensusOn is true): the direct children of the game scene that are NOT made by the lazy track, the lazy forest or the
    // track join, by kind:
    //   Mm = MultiMeshInstance3D, Mesh = MeshInstance3D, N3D = plain Node3D (visibility anchors, groups, cars), Lbl = Label3D, Oth = anything else;
    //   Out = pieces the 2 km tiles have taken out of the scene.
    //   It looks at every child of the scene (about 30,000), so it is OFF by default: it made the game hitch every 2 seconds while the read-out was on.
    //   Switch it on (LazyCensusOn = true) only to take a count, then switch it off again.
    // Read only: nothing is changed by it.
    public partial class Main
    {
        const bool LazyCensusOn = false;
        string lazyCensus; ulong lazyCensusAt;

        string LazyStatsText()
        {
            int lz = 0; foreach (var j in lzPieces) if (j.Nodes != null) lz++;
            int lf = 0; foreach (var p in lfPieces) if (p.Nodes != null) lf++;
            int tOn = 0; foreach (var t in tlsTiles) if (t.On) tOn++;
            string tiles = tlsReady ? (tlsActive ? tOn + "/" + tlsTiles.Count : "wait") : "off";
            double nodes = Performance.GetMonitor(Performance.Monitor.ObjectNodeCount);
            string s = "Nodes " + (int)nodes + "  Trk " + lz + "/" + lzPieces.Count + "  For " + lf + "/" + lfPieces.Count + "  Tiles " + tiles + "  Bld " + lzPeakMs + "ms";
            if (hitchText.Length > 0) s += "\n" + hitchText;
            return LazyCensusOn ? s + "\n" + LazyCensusText() : s;
        }

        static void CensusAdd(Node ch, int[] c)
        {
            if (ch is MultiMeshInstance3D) c[0]++;
            else if (ch is MeshInstance3D) c[1]++;
            else if (ch is Label3D) c[3]++;
            else if (ch.GetType() == typeof(Node3D)) c[2]++;
            else c[4]++;
        }

        string LazyCensusText()
        {
            ulong now = Time.GetTicksMsec();
            if (lazyCensus != null && now - lazyCensusAt < 2000UL) return lazyCensus;
            lazyCensusAt = now;
            var all = new int[5]; var own = new int[5];
            int cnt = GetChildCount();
            for (int i = 0; i < cnt; i++) CensusAdd(GetChild(i), all);
            foreach (var p in lzPieces) if (p.Nodes != null) foreach (var n in p.Nodes) if (GodotObject.IsInstanceValid(n) && n.GetParent() == this) CensusAdd(n, own);
            foreach (var p in lfPieces) if (p.Nodes != null) foreach (var n in p.Nodes) if (GodotObject.IsInstanceValid(n) && n.GetParent() == this) CensusAdd(n, own);
            foreach (var q in tjSquares.Values) foreach (var n in q.Joined) if (GodotObject.IsInstanceValid(n) && n.GetParent() == this) CensusAdd(n, own);
            int outN = 0;
            foreach (var t in tlsTiles) foreach (var n in t.Nodes) if (GodotObject.IsInstanceValid(n) && n.GetParent() == null) outN++;
            lazyCensus = "Eager Mm " + (all[0] - own[0]) + "  Mesh " + (all[1] - own[1]) + "  N3D " + (all[2] - own[2]) + "  Lbl " + (all[3] - own[3]) + "  Oth " + (all[4] - own[4]) + "  Out " + outN;
            return lazyCensus;
        }
    }
}
