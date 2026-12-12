using Godot;
using System.Collections.Generic;

namespace TNBCY
{
    // Route tiles (performance). Step 1 of the tile plan: far parts of the route are switched OFF, not just out of range.
    //
    // Before: every piece of track, sleepers, wires, masts, trees, bushes, rocks and scenery stayed switched on for the whole route.
    // Each piece only had a distance limit, so the engine still looked at all of them every frame.
    // Now: every world piece that MainStreaming did not already take (stations are handled there) is listed once, after the station build.
    // 4 times a second, each piece is compared with the camera position:
    //   piece with its own distance limit (Far / Lod): switched off when it is more than its own limit + 400 m away, back on inside limit + 150 m
    //   piece without a limit: switched off beyond 2.9 km (the camera far plane is 2.6 km), back on inside 2.6 km
    // Only Node.Visible is changed. Nothing is built, freed, moved or recoloured, so a piece looks exactly the same when it is on.
    // At most TlsMaxChanges pieces change per tick, so the first tick (everything far away goes off) does not make one long frame.
    // If other code changes the Visible flag of a piece, that piece is dropped from the list and left alone.
    //
    // NOT done in this step: the pieces are still BUILT at the start, so load time and memory do not change. That needs the world builders
    // (MainRealTrack, MainScenery*, MainForestHD ...) to build per 2 km tile, a bigger change that has to be tested on the phone.
    //
    // Switch off: set TlsEnabled to false (nothing is collected, nothing is touched). All code runs inside try/catch in the caller.
    public partial class Main
    {
        const bool TlsEnabled = true;
        const float TlsMaxSpan = 900f;                         // pieces wider than this (ground plane, whole-route meshes) are never touched
        const float TlsNoRangeIn = 2600f, TlsNoRangeOut = 2900f;
        const float TlsRangeIn = 150f, TlsRangeOut = 400f;
        const int TlsMaxChanges = 500;

        class TlsItem { public GeometryInstance3D N; public Vector3 C; public float R; public bool On = true; }
        readonly List<TlsItem> tlsItems = new List<TlsItem>();
        bool tlsReady;

        // Called at the end of StrmScenery (after the station clusters are known). World pieces are the children added after the camera.
        void TlsCollect()
        {
            tlsItems.Clear(); tlsReady = false;
            if (!TlsEnabled || cam == null) return;
            int first = cam.GetIndex() + 1, last = GetChildCount();
            var owned = new HashSet<GeometryInstance3D>();
            foreach (var cl in strmClusters) foreach (var nd in cl.Nodes) owned.Add(nd);
            int big = 0, own = 0;
            for (int i = first; i < last; i++)
            {
                try
                {
                    var n = GetChild(i) as GeometryInstance3D;
                    if (n == null || !(n is MeshInstance3D || n is MultiMeshInstance3D)) continue;      // labels, lights and helper nodes are not touched
                    if (!n.Visible || n.IsQueuedForDeletion()) continue;
                    if (owned.Contains(n)) { own++; continue; }                                           // station pieces: MainStreaming switches those
                    var bb = n.GetAabb();
                    if (bb.Size.LengthSquared() < 1e-6f) continue;
                    if (bb.Size.X > TlsMaxSpan || bb.Size.Z > TlsMaxSpan) { big++; continue; }
                    tlsItems.Add(new TlsItem { N = n, C = n.ToGlobal(bb.GetCenter()), R = Mathf.Sqrt(bb.Size.X * bb.Size.X + bb.Size.Z * bb.Size.Z) * .5f });
                }
                catch (System.Exception ex) { GD.PrintErr("Tile piece: " + ex.Message); }
            }
            tlsReady = true;
            GD.Print("Tiles: " + tlsItems.Count + " pieces managed, " + own + " left to station streaming, " + big + " too large (always on)");
        }

        // Called from the 4-times-a-second tick in StrmOnFrame.
        void TlsUpdate()
        {
            if (!tlsReady || cam == null || tlsItems.Count == 0) return;
            Vector3 c = cam.GlobalPosition; int changes = 0;
            for (int i = tlsItems.Count - 1; i >= 0; i--)
            {
                var it = tlsItems[i];
                if (!GodotObject.IsInstanceValid(it.N) || it.N.IsQueuedForDeletion()) { tlsItems.RemoveAt(i); continue; }
                if (it.On != it.N.Visible) { tlsItems.RemoveAt(i); continue; }                            // someone else switched it: leave it alone
                float end = it.N.VisibilityRangeEnd, d = StrmDist(c, it.C);
                bool want;
                if (end > 0f) want = it.On ? d < end + TlsRangeOut : d < end + TlsRangeIn;                // the engine measures a limit to the centre of the piece
                else { float dd = d - it.R; want = it.On ? dd < TlsNoRangeOut : dd < TlsNoRangeIn; }
                if (want == it.On || changes >= TlsMaxChanges) continue;
                it.On = want; it.N.Visible = want; changes++;
            }
        }
    }
}
