using Godot;
using System.Collections.Generic;

namespace TNBCY
{
    // Route tiles, MSTS style: the world is cut into 2 km tiles. Only tiles near the train are in the scene; far tiles are taken out.
    //
    // After the station build, every track / scenery piece that MainStreaming did not already take (stations are handled there) is sorted into a
    // 2 km x 2 km tile by its position. 4 times a second each tile is compared with the camera:
    //   tile within 2.6 km (the camera far plane)  -> its pieces are put into the scene (AddChild)
    //   tile beyond 2.9 km                         -> its pieces are taken out of the scene (RemoveChild)
    // A piece that is out of the scene costs nothing per frame: no culling, no visibility-range check, no shadow pass, no scene-tree processing.
    // The pieces themselves (meshes, MultiMeshes, materials) are kept in memory, so a tile comes back exactly as it was and nothing is rebuilt.
    // At most TlsMaxChanges pieces move per tick, so crossing into a new tile never makes one long frame.
    // When the game scene is closed, pieces that are out of the scene are freed with it (TlsFreeDetached).
    //
    // The sleepers are the exception: they are not built at the start at all, they are built and freed near the train (MainTrackLazy.cs, LzUpdate,
    // called first thing in TlsUpdate). The other pieces are still BUILT at the start, so for them load time and memory do not change yet.
    //
    // Switch off: set TlsEnabled to false (nothing is collected, nothing is touched). All code runs inside try/catch in the caller.
    public partial class Main
    {
        const bool TlsEnabled = true;
        const float TlsTileSize = 2000f;                       // tile edge in metres
        const float TlsMaxSpan = 900f;                         // pieces wider than this (ground plane, whole-route meshes) are never touched
        const float TlsIn = 2600f, TlsOut = 2900f;             // load / unload distance from the camera to the tile edge (hysteresis)
        const int TlsMaxChanges = 400;

        class TlsTile
        {
            public readonly List<GeometryInstance3D> Nodes = new List<GeometryInstance3D>();
            public float MinX = 1e9f, MaxX = -1e9f, MinZ = 1e9f, MaxZ = -1e9f;
            public bool On = true, Pending;
        }
        readonly List<TlsTile> tlsTiles = new List<TlsTile>();
        bool tlsReady, tlsHooked;

        // Called at the end of StrmScenery (after the station clusters are known). World pieces are the children added after the camera.
        void TlsCollect()
        {
            tlsTiles.Clear(); tlsReady = false;
            if (!TlsEnabled || cam == null) return;
            if (!tlsHooked) { tlsHooked = true; TreeExiting += TlsFreeDetached; }
            int first = cam.GetIndex() + 1, last = GetChildCount();
            var owned = new HashSet<GeometryInstance3D>();
            foreach (var cl in strmClusters) foreach (var nd in cl.Nodes) owned.Add(nd);
            var map = new Dictionary<long, TlsTile>();
            int pieces = 0, own = 0, big = 0;
            for (int i = first; i < last; i++)
            {
                try
                {
                    var n = GetChild(i) as GeometryInstance3D;
                    if (n == null || !(n is MeshInstance3D || n is MultiMeshInstance3D)) continue;      // labels, lights and helper nodes stay
                    if (!n.Visible || n.IsQueuedForDeletion()) continue;
                    if (owned.Contains(n)) { own++; continue; }                                           // station pieces: MainStreaming switches those
                    var bb = n.GetAabb();
                    if (bb.Size.LengthSquared() < 1e-6f) continue;
                    if (bb.Size.X > TlsMaxSpan || bb.Size.Z > TlsMaxSpan) { big++; continue; }
                    Vector3 c = n.ToGlobal(bb.GetCenter());
                    float r = Mathf.Sqrt(bb.Size.X * bb.Size.X + bb.Size.Z * bb.Size.Z) * .5f;
                    long key = ((long)Mathf.FloorToInt(c.X / TlsTileSize) << 32) ^ (uint)Mathf.FloorToInt(c.Z / TlsTileSize);
                    TlsTile t; if (!map.TryGetValue(key, out t)) { t = new TlsTile(); map[key] = t; tlsTiles.Add(t); }
                    t.Nodes.Add(n); pieces++;
                    t.MinX = Mathf.Min(t.MinX, c.X - r); t.MaxX = Mathf.Max(t.MaxX, c.X + r);
                    t.MinZ = Mathf.Min(t.MinZ, c.Z - r); t.MaxZ = Mathf.Max(t.MaxZ, c.Z + r);
                }
                catch (System.Exception ex) { GD.PrintErr("Tile piece: " + ex.Message); }
            }
            tlsReady = true;
            GD.Print("Tiles: " + tlsTiles.Count + " tiles of " + TlsTileSize + " m, " + pieces + " pieces, " + own + " left to station streaming, " + big + " too large (always in)");
        }

        // Called from the 4-times-a-second tick in StrmOnFrame.
        void TlsUpdate()
        {
            try { LzUpdate(); } catch (System.Exception ex) { GD.PrintErr("Sleeper tiles failed: " + ex.Message); }
            if (!tlsReady || cam == null || tlsTiles.Count == 0) return;
            Vector3 c = cam.GlobalPosition; int budget = TlsMaxChanges;
            foreach (var t in tlsTiles)
            {
                float dx = Mathf.Max(Mathf.Max(t.MinX - c.X, c.X - t.MaxX), 0f), dz = Mathf.Max(Mathf.Max(t.MinZ - c.Z, c.Z - t.MaxZ), 0f);
                float d = Mathf.Sqrt(dx * dx + dz * dz);
                bool want = t.On ? d < TlsOut : d < TlsIn;
                if (want != t.On) { t.On = want; t.Pending = true; }
                if (t.Pending && budget > 0) TlsApply(t, ref budget);
            }
        }

        // Moves the pieces of one tile into / out of the scene. Stops when the tick budget is used up; the rest follows on the next tick.
        void TlsApply(TlsTile t, ref int budget)
        {
            bool done = true;
            foreach (var n in t.Nodes)
            {
                if (!GodotObject.IsInstanceValid(n)) continue;
                bool inScene = n.GetParent() == this;
                if (inScene == t.On) continue;
                if (budget <= 0) { done = false; break; }
                try { if (t.On) AddChild(n); else RemoveChild(n); }
                catch (System.Exception ex) { GD.PrintErr("Tile move: " + ex.Message); }
                budget--;
            }
            if (done) t.Pending = false;
        }

        // Pieces that are out of the scene when the game scene closes are not freed by the engine, so free them here.
        void TlsFreeDetached()
        {
            foreach (var t in tlsTiles)
                foreach (var n in t.Nodes)
                    try { if (GodotObject.IsInstanceValid(n) && n.GetParent() == null) n.Free(); } catch { }
            tlsTiles.Clear(); tlsReady = false;
        }
    }
}
