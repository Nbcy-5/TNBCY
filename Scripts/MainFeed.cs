using Godot;
using System.Collections.Generic;

namespace TNBCY
{
    // v5.131: the forest, hoarding and sleeper checks look only at objects that are new, not at the whole world again.
    // Main tells us every time an object enters the scene; it goes into a short queue for each check.
    // FeedTick runs just before SmoothTick and LiteTick (SmoothAuto.cs) and marks their child counters as up to date,
    // so their old whole-world rounds do not start.
    public partial class Main
    {
        readonly Queue<MultiMeshInstance3D> fdPass = new Queue<MultiMeshInstance3D>(), fdPatch = new Queue<MultiMeshInstance3D>(),
            fdHrd = new Queue<MultiMeshInstance3D>(), fdParts = new Queue<MultiMeshInstance3D>();
        readonly HashSet<ulong> fdReplaced = new HashSet<ulong>(), fdPatched = new HashSet<ulong>();
        bool fdHooked, fdOwnsPass, fdPassOver;
        int fdTicks, fdMeshSig, fdClsSig, fdHrdSeenCount;

        public void FeedTick()
        {
            if (sc == null || cam == null) return;
            if (!fdHooked)
            {
                fdHooked = true;
                ChildEnteredTree += FdEntered;
                foreach (var ch in GetChildren()) FdEntered(ch);
            }
            fdTicks++;
            // each part has its own timer, so the read-out names the slow one inside "Feed"
            try { HitchTime("Join", () => FdTrackJoin()); } catch (System.Exception ex) { GD.PrintErr("Feed track join: " + ex.Message); }      // first: it adds objects
            try { HitchTime("Sleepers", () => FdParts()); } catch (System.Exception ex) { GD.PrintErr("Feed sleepers: " + ex.Message); }
            try { HitchTime("Forest", () => FdForest()); } catch (System.Exception ex) { GD.PrintErr("Feed forest: " + ex.Message); }
            try { HitchTime("Thinning", () => FdPatches()); } catch (System.Exception ex) { GD.PrintErr("Feed patches: " + ex.Message); }
            try { HitchTime("Boards", () => FdHoardings()); } catch (System.Exception ex) { GD.PrintErr("Feed hoardings: " + ex.Message); }
            try { HitchTime("NewTiles", () => FdTiles()); } catch (System.Exception ex) { GD.PrintErr("Feed tiles: " + ex.Message); }
            FdSync();
        }

        // Last step of FeedTick: every new object is in the queues, so the old whole-world checks have nothing to do.
        void FdSync()
        {
            int kids = GetChildCount();
            if (ltNear != null) ltKids = kids;
            if (fstReady) smKids = kids;
            if (hrdPlaced) ltHrdKids = kids;
        }

        void FdEntered(Node n)
        {
            var m = n as MultiMeshInstance3D; if (m == null) return;
            if (!fdPassOver) fdPass.Enqueue(m);
            fdPatch.Enqueue(m); fdHrd.Enqueue(m); fdParts.Enqueue(m);
            if (!fdTilesOver) fdTile.Enqueue(m);
        }

        void FdRefill(Queue<MultiMeshInstance3D> q)
        {
            q.Clear();
            foreach (var ch in GetChildren()) if (ch is MultiMeshInstance3D m) q.Enqueue(m);
        }

        // Next object of a queue that is still in the scene (one that a route tile took out comes back through FdEntered).
        bool FdNext(Queue<MultiMeshInstance3D> q, out MultiMeshInstance3D m)
        {
            while (q.Count > 0)
            {
                m = q.Dequeue();
                if (GodotObject.IsInstanceValid(m) && !m.IsQueuedForDeletion() && m.GetParent() == this && m.Multimesh != null && m.Multimesh.Mesh != null) return true;
            }
            m = null; return false;
        }

        // ------------------------------------------------------------------ track joining (v5.138, order fixed in v5.139)
        // Joining adds objects, so it runs here, before any count is noted. LiteTick's own call is switched off:
        // after a slow frame it joined again and made the sleeper check look through every object.
        // Lag test: joining is switched OFF (the pieces stay as they are). Set FdJoinOn to true to switch it on again.
        static readonly bool FdJoinOn = false;
        ulong fdJoinNext;
        void FdTrackJoin()
        {
            if (!FdJoinOn) { tjNext = ulong.MaxValue; return; }
            tjNext = fdJoinNext;
            LzJoinTick();
            fdJoinNext = tjNext;
            tjNext = ulong.MaxValue;
        }

        // ------------------------------------------------------------------ 2 km tiles (v5.138: TlsRescan, new objects only)
        readonly Queue<MultiMeshInstance3D> fdTile = new Queue<MultiMeshInstance3D>();
        ulong fdTileT0; bool fdTilesOver;

        void FdTiles()
        {
            if (fdTilesOver || !tlsReady) return;
            if (!tlsActive)
            {
                if (!TlsPipelineDone()) return;
                tlsActive = true;
            }
            ulong now = Time.GetTicksMsec();
            if (fdTileT0 == 0) fdTileT0 = now;
            tlsActiveMs = unchecked(now - TlsRescanWindowMs - 1UL);           // TlsUpdate's look through every object is not needed any more
            if (now - fdTileT0 > TlsRescanWindowMs) { fdTilesOver = true; fdTile.Clear(); return; }
            if (!fstReady || fstQueue.Count > 0 || fdTile.Count == 0) return;
            var meshes = new HashSet<Mesh>();
            foreach (var set in new[] { fstTree, fstBush, fstSmall, fstTall })
                foreach (var m in set) if (m.Mesh != null) meshes.Add(m.Mesh);
            if (meshes.Count == 0) return;
            int camAt = cam.GetIndex(), added = 0;
            var sw = System.Diagnostics.Stopwatch.StartNew();
            MultiMeshInstance3D mm;
            while (sw.Elapsed.TotalMilliseconds < 3 && FdNext(fdTile, out mm))
            {
                if (!meshes.Contains(mm.Multimesh.Mesh) || !mm.Visible || mm.GetIndex() <= camAt) continue;
                if (!tlsKnown.Add(mm.GetInstanceId())) continue;
                if (TlsAdd(mm)) added++;
            }
            if (added > 0) GD.Print("Tiles: " + added + " Forest HD pieces added");
        }

        // ------------------------------------------------------------------ sleepers (LtSwapParts, new objects only)
        void FdParts()
        {
            if (ltNear == null) return;               // LiteTick does its first round and makes the light meshes
            MultiMeshInstance3D mmi;
            while (FdNext(fdParts, out mmi))
            {
                if (!ltSeen.Add(mmi.GetInstanceId())) continue;
                var mesh = mmi.Multimesh.Mesh;
                if (mesh is SphereMesh sm && sm.RadialSegments == 6 && sm.Rings == 3) mmi.Visible = false;
                else if (mesh == rtSleeperN26) mmi.Multimesh.Mesh = ltNear;
                else if (mesh == rtSleeperLod || mesh == rtSleeperMid) mmi.Multimesh.Mesh = ltFar;
            }
        }

        // ------------------------------------------------------------------ forest swap (FstPass, new objects only)
        static int FdSig(ArrayMesh[] set, int h)
        {
            if (set == null) return unchecked(h * 31);
            foreach (var m in set) h = unchecked(h * 31 + (m == null ? 0 : m.GetHashCode()));
            return h;
        }

        void FdForest()
        {
            if (!fdOwnsPass)
            {
                if (!fstReady || fstDone) return;
                fdOwnsPass = true; fstDone = true;    // stops the old 1.5 s round (FstPoll); from here the pass runs below
            }
            if (fdPassOver || fdTicks % 15 != 0) return;
            fstTries++;
            if (fstQueue.Count > 0) return;           // the last swap is still being built in slices
            if (!(embReady || embGiveUp) && fstTries < 90) return;

            // some old meshes appear late (hedges, nature trees): only then is everything looked at once more
            int sig = FdSig(bshMesh, FdSig(natMesh, FdSig(scBush, FdSig(scTree, bshDone ? 1 : 2))));
            if (sig != fdMeshSig) { fdMeshSig = sig; FdRefill(fdPass); }

            var oldTrees = new List<MultiMeshInstance3D>(); var oldBushes = new List<MultiMeshInstance3D>();
            var hedges = new List<MultiMeshInstance3D>(); var tufts = new List<MultiMeshInstance3D>();
            MultiMeshInstance3D mi;
            while (FdNext(fdPass, out mi))
            {
                if (fdReplaced.Contains(mi.GetInstanceId())) continue;
                var ms = mi.Multimesh.Mesh; var am = ms as ArrayMesh;
                List<MultiMeshInstance3D> to = null;
                if (fstTree.Count > 0 && (FstIsOld(ms, scTree, FstKeepPalms) || (natMesh != null && FstIsOld(ms, natMesh, false)))) to = oldTrees;
                else if (fstBush.Count > 0 && FstIsOld(ms, scBush, false)) to = oldBushes;
                else if (am != null && bshMesh != null && bshDone)
                {
                    if (fstBush.Count > 0 && (bshMesh[0] == am || bshMesh[1] == am || bshMesh[2] == am || bshMesh[3] == am)) to = hedges;
                    else if (fstTall.Count > 0 && bshMesh.Length > 5 && bshMesh[5] == am) to = tufts;
                }
                if (to == null) continue;
                to.Add(mi); fdReplaced.Add(mi.GetInstanceId());
            }
            if (oldTrees.Count > 0 || oldBushes.Count > 0 || hedges.Count > 0 || tufts.Count > 0)
            {
                var grid = BwlTrackGrid();
                if (oldTrees.Count > 0) FstEnqueue(FstReplaceTrees(oldTrees, grid));
                if (oldBushes.Count > 0) FstEnqueue(FstReplaceBushes(oldBushes, grid));
                if (hedges.Count > 0) FstEnqueue(FstReplaceHedges(hedges, grid));
                if (tufts.Count > 0) FstEnqueue(FstReplaceTufts(tufts));
                FstEnqueue(FstAnchorJob());
            }
            try { FstGrassTick(); } catch (System.Exception ex) { GD.PrintErr("Forest grass: " + ex.Message); }
            if ((fstGrassBuilt && fstTries >= 120) || fstTries >= 260) { fdPassOver = true; fdPass.Clear(); fdReplaced.Clear(); }
        }

        // ------------------------------------------------------------------ far tree / grass thinning (SmForest, new objects only)
        void FdPatches()
        {
            if (!fstReady) return;
            if (fdTicks % 5 != 0) return;
            if (fdTicks % 30 == 0) smPatches.RemoveAll(p => !GodotObject.IsInstanceValid(p.Node));
            if (fdPatch.Count == 0) return;
            var trees = new HashSet<Mesh>(); foreach (var m in fstTree) trees.Add(m.Mesh);
            var grass = new HashSet<Mesh>(); foreach (var m in fstTall) grass.Add(m.Mesh);
            MultiMeshInstance3D mmi;
            while (FdNext(fdPatch, out mmi))
            {
                var mesh = mmi.Multimesh.Mesh;
                bool tree = trees.Contains(mesh); if (!tree && !grass.Contains(mesh)) continue;
                if (!fdPatched.Add(mmi.GetInstanceId())) continue;
                smPatches.Add(new SmPatch { Node = mmi, Box = mmi.GlobalTransform * mmi.GetAabb(), Far = tree ? SmTreeFar : SmGrassFar, Keep = tree ? .7f : .6f });
            }
        }

        // ------------------------------------------------------------------ hoarding clearance (feeds LtHrdSweep with new objects only)
        void FdHoardings()
        {
            if (!hrdPlaced) return;
            bool cleared = hrdSeen.Count < fdHrdSeenCount;      // new boards: check every plant again
            if (cleared || fdTicks % 30 == 0 || fdClsSig == 0)
            {
                HrdRefreshClasses();
                int sig = 17; foreach (var k in hrdCls.Keys) sig = unchecked(sig + k.GetHashCode());
                sig = unchecked(sig * 31 + hrdCls.Count);
                if (cleared || sig != fdClsSig) { fdClsSig = sig; FdRefill(fdHrd); }
            }
            fdHrdSeenCount = hrdSeen.Count;
            while (fdHrd.Count > 0)
            {
                var m = fdHrd.Dequeue();
                if (GodotObject.IsInstanceValid(m) && !hrdSeen.Contains(m.GetInstanceId())) ltHrdQ.Enqueue(m);
            }
        }
    }
}
