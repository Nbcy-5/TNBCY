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
    // At most TlsMaxChanges pieces move per tick AND at most TlsSliceUs microseconds are used per tick, so crossing into a new tile never makes one long frame.
    // A tile remembers where it stopped (Cursor), so the next tick carries on there instead of asking every piece again.
    // When the game scene is closed, pieces that are out of the scene are freed with it (TlsFreeDetached).
    // A tile only puts back a piece that it took out itself (tlsOut). Pieces that MainLite.cs removed after joining them stay out, so they are not drawn twice.
    //
    // Waiting for the scenery passes: the scenery is finished by a chain of one-time passes that look at the children of the scene (Forest HD swap,
    // embankment, hedges, grass ...). A piece that is out of the scene would be missed by them (old trees would stay, nothing would sink into the
    // embankment). So no piece is taken out until those passes are done (TlsPipelineDone, about 2 to 3 minutes into a drive, at the latest after 7 minutes).
    // Then the Forest HD pieces made by the passes are added to the tiles too (TlsRescan), and the tiles go to work.
    // The rescan looks at every child of the scene (about 34,000), which is a long frame on a phone. It now runs only in the first TlsRescanWindowMs
    // after the tiles start (the Forest HD passes are over by then). A piece it never sees simply stays in the scene, as it did before tiles existed.
    // (MainFeed.cs lets a piece that comes back into the scene go through the new-object checks again: see ChildEnteredTree there.)
    //
    // A piece that is out of the scene is also taken out of visibilityAnchors, so RefreshVisibilityAnchors never asks a piece outside the scene for its
    // position; it is put back when the piece comes back.
    //
    // The sleepers, ballast, rails, formation, overhead line and trackside grass are not tiles but lazy pieces: they are not built at the start at all,
    // they are built and freed near the train (MainTrackLazy.cs, LzUpdate, called first thing in TlsUpdate).
    // The other pieces are still BUILT at the start, so for them load time and memory do not change yet.
    //
    // Switch off: set TlsEnabled to false (nothing is collected, nothing is touched). All code runs inside try/catch in the caller.
    public partial class Main
    {
        const bool TlsEnabled = true;
        const float TlsTileSize = 2000f;                       // tile edge in metres
        const float TlsMaxSpan = 900f;                         // pieces wider than this (ground plane, whole-route meshes) are never touched
        const float TlsIn = 2600f, TlsOut = 2900f;             // load / unload distance from the camera to the tile edge (hysteresis)
        const int TlsMaxChanges = 400;
        const ulong TlsSliceUs = 5000UL;                       // microseconds per tick the tile moves may use
        const ulong TlsRescanWindowMs = 90000UL;               // the Forest HD rescan runs only this long after the tiles start
        const ulong TlsMaxWaitMs = 420000UL;                   // take pieces out after 7 minutes at the latest, even if the scenery passes have not said they are done

        class TlsTile
        {
            public readonly List<GeometryInstance3D> Nodes = new List<GeometryInstance3D>();
            public readonly Dictionary<GeometryInstance3D, Node3D> Anch = new Dictionary<GeometryInstance3D, Node3D>();   // anchors of the pieces that are out of the scene
            public float MinX = 1e9f, MaxX = -1e9f, MinZ = 1e9f, MaxZ = -1e9f;
            public bool On = true, Pending;
            public int Cursor;                                 // index of the next piece to look at when a move was cut short
        }
        readonly List<TlsTile> tlsTiles = new List<TlsTile>();
        readonly Dictionary<long, TlsTile> tlsMap = new Dictionary<long, TlsTile>();
        readonly HashSet<ulong> tlsKnown = new HashSet<ulong>();
        readonly HashSet<ulong> tlsOut = new HashSet<ulong>();   // pieces the tiles themselves took out of the scene
        bool tlsReady, tlsHooked, tlsActive; int tlsTick; ulong tlsT0, tlsActiveMs, tlsDeadline;

        // Puts one piece into the tile it belongs to. False if it is too small or too large to be tiled.
        bool TlsAdd(GeometryInstance3D n)
        {
            var bb = n.GetAabb();
            if (bb.Size.LengthSquared() < 1e-6f) return false;
            if (bb.Size.X > TlsMaxSpan || bb.Size.Z > TlsMaxSpan) return false;
            Vector3 c = n.ToGlobal(bb.GetCenter());
            float r = Mathf.Sqrt(bb.Size.X * bb.Size.X + bb.Size.Z * bb.Size.Z) * .5f;
            long key = ((long)Mathf.FloorToInt(c.X / TlsTileSize) << 32) ^ (uint)Mathf.FloorToInt(c.Z / TlsTileSize);
            TlsTile t; if (!tlsMap.TryGetValue(key, out t)) { t = new TlsTile(); tlsMap[key] = t; tlsTiles.Add(t); }
            t.Nodes.Add(n); t.Pending = true;
            t.MinX = Mathf.Min(t.MinX, c.X - r); t.MaxX = Mathf.Max(t.MaxX, c.X + r);
            t.MinZ = Mathf.Min(t.MinZ, c.Z - r); t.MaxZ = Mathf.Max(t.MaxZ, c.Z + r);
            return true;
        }

        // Called at the end of StrmScenery (after the station clusters are known). World pieces are the children added after the camera.
        void TlsCollect()
        {
            tlsTiles.Clear(); tlsMap.Clear(); tlsKnown.Clear(); tlsOut.Clear(); tlsReady = false; tlsActive = false; tlsTick = 0; tlsT0 = Time.GetTicksMsec();
            if (!TlsEnabled || cam == null) return;
            if (!tlsHooked) { tlsHooked = true; TreeExiting += TlsFreeDetached; }
            int first = cam.GetIndex() + 1, last = GetChildCount();
            var owned = new HashSet<GeometryInstance3D>();
            foreach (var cl in strmClusters) foreach (var nd in cl.Nodes) owned.Add(nd);
            int pieces = 0, own = 0, big = 0;
            for (int i = first; i < last; i++)
            {
                try
                {
                    var n = GetChild(i) as GeometryInstance3D;
                    if (n == null || !(n is MeshInstance3D || n is MultiMeshInstance3D)) continue;      // labels, lights and helper nodes stay
                    if (!n.Visible || n.IsQueuedForDeletion()) continue;
                    if (owned.Contains(n)) { own++; continue; }                                           // station pieces: MainStreaming switches those
                    tlsKnown.Add(n.GetInstanceId());
                    if (TlsAdd(n)) pieces++; else big++;
                }
                catch (System.Exception ex) { GD.PrintErr("Tile piece: " + ex.Message); }
            }
            tlsReady = true;
            GD.Print("Tiles: " + tlsTiles.Count + " tiles of " + TlsTileSize + " m, " + pieces + " pieces, " + own + " left to station streaming, " + big + " too large or empty (always in); pieces go out of the scene after the scenery passes are done");
        }

        // true when the one-time scenery passes (Forest HD swap with MainFeed.cs, embankment, grass) have finished, or when waiting has gone on long enough
        bool TlsPipelineDone()
        {
            if (Time.GetTicksMsec() - tlsT0 > TlsMaxWaitMs) return true;
            if (!fstReady || fstQueue.Count > 0) return false;                 // models still loading, or a swap is still being built in slices
            bool noForest = fstDone && !fdOwnsPass;                            // no Forest HD models in the game: nothing to swap
            bool forest = noForest || (fdOwnsPass && (fstGrassBuilt || fdPassOver)) || fstTries >= 260;
            bool emb = embGiveUp || embPasses >= 30;
            return forest && emb;
        }

        // Adds the pieces the Forest HD passes made after the first collection (trees, shrubs, weeds and grass of the pack, found by their meshes).
        void TlsRescan()
        {
            if (!fstReady || fstQueue.Count > 0 || cam == null) return;
            var meshes = new HashSet<Mesh>();
            foreach (var m in fstTree) if (m.Mesh != null) meshes.Add(m.Mesh);
            foreach (var m in fstBush) if (m.Mesh != null) meshes.Add(m.Mesh);
            foreach (var m in fstSmall) if (m.Mesh != null) meshes.Add(m.Mesh);
            foreach (var m in fstTall) if (m.Mesh != null) meshes.Add(m.Mesh);
            if (meshes.Count == 0) return;
            int first = cam.GetIndex() + 1, last = GetChildCount(), added = 0;
            for (int i = first; i < last; i++)
            {
                var mm = GetChild(i) as MultiMeshInstance3D;
                if (mm == null || mm.Multimesh == null || mm.Multimesh.Mesh == null) continue;
                if (!meshes.Contains(mm.Multimesh.Mesh)) continue;
                if (!mm.Visible || mm.IsQueuedForDeletion()) continue;
                if (!tlsKnown.Add(mm.GetInstanceId())) continue;
                if (TlsAdd(mm)) added++;
            }
            if (added > 0) GD.Print("Tiles: " + added + " Forest HD pieces added, " + tlsTiles.Count + " tiles");
        }

        // Called from the 4-times-a-second tick in StrmOnFrame.
        void TlsUpdate()
        {
            HitchTime("LazyTrack", () => LzUpdate());
            if (!tlsReady || cam == null || tlsTiles.Count == 0) return;
            if (!tlsActive)
            {
                if (!TlsPipelineDone()) return;
                tlsActive = true; tlsActiveMs = Time.GetTicksMsec();
                HitchTime("TileRescan", () => TlsRescan());
            }
            else if ((++tlsTick & 7) == 0 && Time.GetTicksMsec() - tlsActiveMs < TlsRescanWindowMs)
            {
                HitchTime("TileRescan", () => TlsRescan());
            }
            Vector3 c = cam.GlobalPosition; int budget = TlsMaxChanges;
            tlsDeadline = Time.GetTicksUsec() + TlsSliceUs;
            foreach (var t in tlsTiles)
            {
                float dx = Mathf.Max(Mathf.Max(t.MinX - c.X, c.X - t.MaxX), 0f), dz = Mathf.Max(Mathf.Max(t.MinZ - c.Z, c.Z - t.MaxZ), 0f);
                float d = Mathf.Sqrt(dx * dx + dz * dz);
                bool want = t.On ? d < TlsOut : d < TlsIn;
                if (want != t.On) { t.On = want; t.Pending = true; t.Cursor = 0; }
                if (t.Pending && budget > 0 && Time.GetTicksUsec() <= tlsDeadline) TlsApply(t, ref budget);
            }
        }

        // Moves the pieces of one tile into / out of the scene. Stops when the tick budget or the tick time is used up; the rest follows on the next tick.
        void TlsApply(TlsTile t, ref int budget)
        {
            bool done = true; int i = t.Cursor;
            for (; i < t.Nodes.Count; i++)
            {
                var n = t.Nodes[i];
                if (!GodotObject.IsInstanceValid(n)) continue;
                bool inScene = n.GetParent() == this;
                if (inScene == t.On) continue;
                if (t.On && (n.GetParent() != null || !tlsOut.Contains(n.GetInstanceId()))) continue;   // removed by someone else (joined by MainLite.cs): leave it out
                if (budget <= 0 || Time.GetTicksUsec() > tlsDeadline) { done = false; break; }
                try
                {
                    Node3D a;
                    if (t.On)
                    {
                        AddChild(n);
                        tlsOut.Remove(n.GetInstanceId());
                        if (t.Anch.TryGetValue(n, out a)) { visibilityAnchors[n] = a; t.Anch.Remove(n); }
                    }
                    else
                    {
                        if (visibilityAnchors.TryGetValue(n, out a)) { t.Anch[n] = a; visibilityAnchors.Remove(n); }
                        RemoveChild(n);
                        tlsOut.Add(n.GetInstanceId());
                    }
                }
                catch (System.Exception ex) { GD.PrintErr("Tile move: " + ex.Message); }
                budget--;
            }
            if (done) { t.Pending = false; t.Cursor = 0; } else t.Cursor = i;
        }

        // Pieces that are out of the scene when the game scene closes are not freed by the engine, so free them here.
        void TlsFreeDetached()
        {
            foreach (var t in tlsTiles)
                foreach (var n in t.Nodes)
                    try { if (GodotObject.IsInstanceValid(n) && n.GetParent() == null) n.Free(); } catch { }
            tlsTiles.Clear(); tlsMap.Clear(); tlsOut.Clear(); tlsReady = false;
        }
    }
}
