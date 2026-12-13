using Godot;
using System.Collections.Generic;

namespace TNBCY
{
    // v5.127 smooth running. No texture, model, material or screen resolution is changed.
    //  * Ballast stones: blocks are made one at a time, a little before they are needed (not two in one frame).
    //    Close blocks draw every stone; only the far blocks draw part of them.
    //  * Forest models are loaded one by one early in the drive instead of six at once.
    //  * Far tree and tall grass patches draw part of their plants.
    //  * FXAA is switched off while MSAA is on (two kinds of anti-aliasing were running together).
    //  * The forest re-check stops once everything is planted.
    // Freeze fix: SmStones no longer calls GetChildren() on every block ten times a second (that made a lot of garbage for the collector), it only
    // touches a block when its visible fraction changes, and it does not queue a block that is already being made (MainBallastRocks.cs).
    public partial class Main
    {
        const float SmChipBuild = 36f, SmChipFull = 24f, SmChipHalf = 36f;   // metres to the centre of a 24 m stone block
        const float SmTreeFar = 600f, SmGrassFar = 90f;                      // metres to the nearest edge of a patch

        sealed class SmPatch { public MultiMeshInstance3D Node; public Aabb Box; public float Far, Keep; }
        readonly List<SmPatch> smPatches = new List<SmPatch>();
        readonly HashSet<ulong> smMixed = new HashSet<ulong>();
        int smKids = -1, smTicks;

        public void SmoothTick()
        {
            smTicks++;
            try { SmAA(); } catch (System.Exception ex) { GD.PrintErr("Smooth AA: " + ex.Message); }
            if (sc == null || cam == null) return;
            try { SmStones(); } catch (System.Exception ex) { GD.PrintErr("Smooth stones: " + ex.Message); }
            try { SmForest(); } catch (System.Exception ex) { GD.PrintErr("Smooth forest: " + ex.Message); }
        }

        void SmAA()
        {
            var vp = GetViewport(); if (vp == null) return;
            var want = vp.Msaa3D == Viewport.Msaa.Disabled ? Viewport.ScreenSpaceAAEnum.Fxaa : Viewport.ScreenSpaceAAEnum.Disabled;
            if (vp.ScreenSpaceAA != want) vp.ScreenSpaceAA = want;
        }

        // Puts the instances of a MultiMesh in a mixed order (once), so that drawing only the first part thins it evenly.
        // Stone blocks are already made in mixed order (MainBallastRocks.cs) and are registered in smMixed, so this only runs for the forest patches.
        void SmMix(MultiMeshInstance3D node)
        {
            if (!smMixed.Add(node.GetInstanceId())) return;
            var mm = node.Multimesh; int n = mm.InstanceCount; if (n < 2) return;
            bool col = mm.UseColors;
            var t = new Transform3D[n]; var c = new Color[col ? n : 0];
            for (int i = 0; i < n; i++) { t[i] = mm.GetInstanceTransform(i); if (col) c[i] = mm.GetInstanceColor(i); }
            var rng = new RandomNumberGenerator { Seed = (ulong)n * 7919UL + 17UL };
            var order = new int[n]; for (int i = 0; i < n; i++) order[i] = i;
            for (int i = n - 1; i > 0; i--) { int j = rng.RandiRange(0, i); int s = order[i]; order[i] = order[j]; order[j] = s; }
            for (int i = 0; i < n; i++) { mm.SetInstanceTransform(i, t[order[i]]); if (col) mm.SetInstanceColor(i, c[order[i]]); }
        }

        static void SmShow(MultiMesh mm, float keep)
        {
            int want = keep >= 1f ? -1 : Mathf.CeilToInt(mm.InstanceCount * keep);
            if (mm.VisibleInstanceCount != want) mm.VisibleInstanceCount = want;
        }

        void SmStones()
        {
            if (rtChipRoot == null) return;
            Vector3 cp = cam.GlobalPosition;
            RTChipBlockData next = null; float best = SmChipBuild * SmChipBuild;
            foreach (var b in rtChipBlocks)
            {
                float dx = b.X - cp.X, dz = b.Z - cp.Z, d2 = dx * dx + dz * dz;
                if (b.Node == null) { if (!b.Busy && !b.Failed && d2 < best) { best = d2; next = b; } continue; }
                float keep = d2 < SmChipFull * SmChipFull ? 1f : (d2 < SmChipHalf * SmChipHalf ? .6f : .4f);
                if (b.Keep == keep) continue;                                   // nothing changed for this block
                if (b.Mms == null)
                {
                    b.Mms = new List<MultiMeshInstance3D>();
                    foreach (var ch in b.Node.GetChildren()) if (ch is MultiMeshInstance3D m) b.Mms.Add(m);
                }
                b.Keep = keep;
                foreach (var mmi in b.Mms)
                    if (GodotObject.IsInstanceValid(mmi) && mmi.Multimesh != null) { SmMix(mmi); SmShow(mmi.Multimesh, keep); }
            }
            // one block per tick; the very first fill is left to the stone code itself
            if (next != null && !rtChipFirst && rtChipLive < RTChipMaxLive) { RTChipBuild(next); rtChipLive++; }
        }

        void SmForest()
        {
            if (!fstReady && scTree != null && scBush != null && fstTries >= 3 && smTicks % 3 == 0 && fstLoadIdx < FstTotalDefs())
                FstLoadSome(1);
            if (fstReady && !fstDone && fstGrassBuilt && fstTries >= 120) fstDone = true;

            if (smTicks % 5 != 0) return;
            int kids = GetChildCount();
            if (fstReady && kids != smKids)
            {
                smKids = kids;
                smPatches.RemoveAll(p => !GodotObject.IsInstanceValid(p.Node));
                var trees = new HashSet<Mesh>(); foreach (var m in fstTree) trees.Add(m.Mesh);
                var grass = new HashSet<Mesh>(); foreach (var m in fstTall) grass.Add(m.Mesh);
                var have = new HashSet<ulong>(); foreach (var p in smPatches) have.Add(p.Node.GetInstanceId());
                for (int i = 0; i < kids; i++)
                {
                    if (!(GetChild(i) is MultiMeshInstance3D mmi) || mmi.Multimesh == null || have.Contains(mmi.GetInstanceId())) continue;
                    var mesh = mmi.Multimesh.Mesh;
                    bool tree = trees.Contains(mesh); if (!tree && !grass.Contains(mesh)) continue;
                    smPatches.Add(new SmPatch { Node = mmi, Box = mmi.GlobalTransform * mmi.GetAabb(), Far = tree ? SmTreeFar : SmGrassFar, Keep = tree ? .7f : .6f });
                }
            }
            Vector3 cp = cam.GlobalPosition;
            foreach (var p in smPatches)
            {
                if (!GodotObject.IsInstanceValid(p.Node)) continue;
                Vector3 end = p.Box.End;
                float dx = Mathf.Max(0f, Mathf.Max(p.Box.Position.X - cp.X, cp.X - end.X));
                float dz = Mathf.Max(0f, Mathf.Max(p.Box.Position.Z - cp.Z, cp.Z - end.Z));
                bool far = dx * dx + dz * dz > p.Far * p.Far;
                if (far) SmMix(p.Node);
                SmShow(p.Node.Multimesh, far ? p.Keep : 1f);
            }
        }
    }
}
