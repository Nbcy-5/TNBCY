using Godot;
using System.Collections.Generic;

namespace TNBCY
{
    // Third line of the "show fps" read-out: what is built right now, so the effect of the lazy track, the lazy forest and the 2 km tiles can be measured.
    //   Nodes = all nodes in the game scene (engine count)
    //   Trk a/b = lazy track pieces built now / all pieces of the route (sleepers, ballast, rails, formation, overhead line, grass)
    //   For a/b = Forest HD patches built now / all patches of the route
    //   Tiles a/b = 2 km tiles in the scene now / all tiles ("wait" until the scenery passes are done and the tiles start to work)
    //   Bld = the longest time one lazy-track build tick took in the last 4 seconds, in ms (a high value while driving = a frame hitch from building)
    // Read only: nothing is changed by it.
    public partial class Main
    {
        string LazyStatsText()
        {
            int lz = 0; foreach (var j in lzPieces) if (j.Nodes != null) lz++;
            int lf = 0; foreach (var p in lfPieces) if (p.Nodes != null) lf++;
            int tOn = 0; foreach (var t in tlsTiles) if (t.On) tOn++;
            string tiles = tlsReady ? (tlsActive ? tOn + "/" + tlsTiles.Count : "wait") : "off";
            double nodes = Performance.GetMonitor(Performance.Monitor.ObjectNodeCount);
            return "Nodes " + (int)nodes + "  Trk " + lz + "/" + lzPieces.Count + "  For " + lf + "/" + lfPieces.Count + "  Tiles " + tiles + "  Bld " + lzPeakMs + "ms";
        }
    }
}
