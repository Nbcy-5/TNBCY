using Godot;
using System.Collections.Generic;

namespace TNBCY
{
    // Autoload: ten times a second it lets Main keep sleeper pieces for reuse.
    public partial class SleeperPoolAuto : Node
    {
        double acc, checkAcc;
        Label check;                       // on-screen track check (test)

        public override void _Process(double delta)
        {
            acc += delta;
            bool tenth = acc >= .1;
            if (tenth) acc = 0;
            try
            {
                var tree = GetTree();
                if (tree == null) return;
                var m = tree.CurrentScene as Main;
                if (m == null && tree.Root != null)
                    foreach (Node ch in tree.Root.GetChildren()) { m = ch as Main; if (m != null) break; }
                if (m == null) return;
                m.LzCatchUp(delta);              // every frame
                if (!tenth) return;
                m.SlpTick();
                checkAcc += .1;
                if (checkAcc < 1.0) return;
                checkAcc = 0;
                if (check == null)
                {
                    var layer = new CanvasLayer { Layer = 50 }; AddChild(layer);
                    check = new Label { HorizontalAlignment = HorizontalAlignment.Center, MouseFilter = Control.MouseFilterEnum.Ignore, AnchorRight = 1f, AnchorTop = .61f, AnchorBottom = .61f };
                    check.AddThemeColorOverride("font_outline_color", Colors.Black); check.AddThemeConstantOverride("outline_size", 4);
                    layer.AddChild(check);
                }
                check.Text = m.RailCheck();
            }
            catch (System.Exception ex) { GD.PrintErr("SleeperPoolAuto: " + ex.Message); }
        }
    }

    // Sleeper reuse: when a sleeper piece of the lazy track (MainTrackLazy.cs) is far enough to be freed, its nodes are taken out of
    // the scene and kept. The next sleeper piece to be built gets those nodes back with its own positions, so nothing is created or
    // deleted. Switch off: set SlpEnabled to false.
    //
    // Far sleeper grouping: the close and middle sleepers stay in pieces of about 26 m. The three far levels of two neighbouring
    // pieces (about 52 m) are made as one set, so there are fewer objects to draw. Switch off: set SpFarGroup to false.
    public partial class Main
    {
        static readonly bool SlpEnabled = true;
        static readonly bool SpFarGroup = true;
        const int SpMaxSets = 60;
        const int SpGroupPieces = 2;           // pieces whose far levels are drawn together
        const float SpGroupLength = 55f;       // longest first-to-last sleeper distance in a group (two full pieces are about 51 m)
        const float SpFarBegin = 100f;         // the first far level starts here, measured to the centre of the group (the middle level reaches 150 m)

        sealed class SpSet
        {
            public List<Node> Nodes;
            public readonly Dictionary<GeometryInstance3D, Node3D> Anchors = new Dictionary<GeometryInstance3D, Node3D>();
        }
        readonly Stack<SpSet> spPool = new Stack<SpSet>();
        readonly List<LzPiece> spPieces = new List<LzPiece>();
        bool spAdopted;

        public void SlpTick()
        {
            if (!SlpEnabled || !lzReady || cam == null) return;
            if (!spAdopted)
            {
                spAdopted = true;
                TreeExiting += SpFree;
                var sleepers = new List<LzPiece>();
                foreach (var j in lzPieces)
                    if (j.T != null && j.Make == null) sleepers.Add(j);
                bool refill = false;
                foreach (var j in sleepers)
                {
                    var piece = j;
                    // a piece built before this first tick still has its own far levels: free it, the next track tick builds it again
                    if (SpFarGroup && piece.Nodes != null) { LzFree(piece); refill = true; }
                    piece.Make = () => SpMake(piece);
                    spPieces.Add(piece);
                }
                if (SpFarGroup) SpAddFarGroups(sleepers);
                if (refill) lzFirst = true;              // allow the long first tick again, to fill the area around the start
            }
            Vector3 c = cam.GlobalPosition;
            int stored = 0;
            foreach (var j in spPieces)
            {
                if (spPool.Count >= SpMaxSets || stored >= 6) break;      // a few per tick (10 a second), so no frame does them all
                // taken a little before LzUpdate would free it (LzHyst)
                if (j.Nodes != null && StrmDist(c, j.Ctr) > LzInDist(j) + LzHyst - 50f) { SpStore(j); stored++; }
            }
        }

        // Catch-up: LzUpdate (MainTrackLazy.cs) builds for only 10 ms four times a second, which at speed on a phone falls behind, and
        // sleepers show without rails. While pieces near the train are waiting, a little is also built in every frame.
        // Switch off: set LzCatchUpEnabled to false.
        static readonly bool LzCatchUpEnabled = true;
        const float LzUrgent = 1200f;          // only pieces nearer than this are hurried
        const ulong LzCatchUpUsec = 6000;      // per frame; at least one piece
        readonly List<KeyValuePair<float, LzPiece>> lzUrgent = new List<KeyValuePair<float, LzPiece>>();
        int lzUrgentAt; double lzUrgentAge;

        public void LzCatchUp(double delta)
        {
            if (!LzCatchUpEnabled || !lzReady || cam == null || lzFirst || !lzBgAdopted || !spAdopted) return;
            lzUrgentAge += delta;
            if (lzUrgentAge >= .25)
            {
                lzUrgentAge = 0; lzUrgent.Clear(); lzUrgentAt = 0;
                Vector3 c = cam.GlobalPosition;
                foreach (var j in lzPieces)
                {
                    if (j.Nodes != null) continue;
                    float d = StrmDist(c, j.Ctr);
                    if (d >= LzInDist(j)) continue;
                    if (j.Kind == "rail") d -= 100f;     // long pieces: the near end is much closer than the middle
                    if (d < LzUrgent) lzUrgent.Add(new KeyValuePair<float, LzPiece>(d, j));
                }
                lzUrgent.Sort((a, b) => a.Key.CompareTo(b.Key));
            }
            ulong t0 = Time.GetTicksUsec();
            while (lzUrgentAt < lzUrgent.Count)
            {
                var j = lzUrgent[lzUrgentAt++].Value;
                if (j.Nodes != null) continue;
                LzBuild(j);
                if (Time.GetTicksUsec() - t0 >= LzCatchUpUsec) break;
            }
        }

        // Test readout: are the rail / ballast pieces within 400 m there, and how far behind is the building?
        public string RailCheck()
        {
            if (!lzReady || cam == null) return "";
            Vector3 c = cam.GlobalPosition;
            var covered = new HashSet<MeshInstance3D>();             // hidden pieces that have a joined copy on screen
            foreach (var q in tjSquares.Values)
            {
                bool ok = q.Joined.Count > 0;
                foreach (var n in q.Joined) if (!GodotObject.IsInstanceValid(n) || !((MeshInstance3D)n).Visible) ok = false;
                if (ok) foreach (var mi in q.Hidden) if (GodotObject.IsInstanceValid(mi)) covered.Add(mi);
            }
            int near = 0, missing = 0, empty = 0, hidden = 0;
            foreach (var s in lzBgSpecs)
            {
                if (StrmDist(c, s.Piece.Ctr) > 400f) continue;
                near++;
                if (s.Piece.Nodes == null) { missing++; continue; }
                int meshes = 0; bool gone = false;
                foreach (var n in s.Piece.Nodes)
                {
                    var mi = n as MeshInstance3D;
                    if (mi == null || !GodotObject.IsInstanceValid(mi) || mi.Mesh == null || mi.Mesh.GetSurfaceCount() == 0) continue;
                    meshes++;
                    if (!mi.Visible && !covered.Contains(mi)) gone = true;
                }
                if (meshes == 0) empty++; else if (gone) hidden++;
            }
            int queue = 0; float nearest = 1e9f;
            foreach (var j in lzPieces)
            {
                if (j.Nodes != null) continue;
                float d = StrmDist(c, j.Ctr);
                if (d < LzInDist(j)) { queue++; nearest = Mathf.Min(nearest, d); }
            }
            return $"Rail check 400 m: {near} pieces, missing {missing}, empty {empty}, hidden {hidden} | waiting {queue}" + (queue > 0 ? $", nearest {nearest:0} m" : "");
        }

        // One extra lazy piece per group of neighbouring sleeper pieces, for the far levels.
        void SpAddFarGroups(List<LzPiece> sleepers)
        {
            int i = 0;
            while (i < sleepers.Count)
            {
                var group = new List<LzPiece> { sleepers[i] };
                Vector3 first = sleepers[i].T[0].Origin;
                i++;
                while (i < sleepers.Count && group.Count < SpGroupPieces)
                {
                    var prev = group[group.Count - 1]; var next = sleepers[i];
                    if (prev.T[prev.N - 1].Origin.DistanceTo(next.T[0].Origin) > 2f) break;          // not the next stretch of the same track
                    if (first.DistanceTo(next.T[next.N - 1].Origin) > SpGroupLength) break;
                    group.Add(next); i++;
                }
                var last = group[group.Count - 1];
                var job = new LzPiece { Ctr = (first + last.T[last.N - 1].Origin) * .5f };
                job.Make = () => SpMakeFar(group);
                LzAddJob(job);
            }
        }

        // The same three far levels as LzMake, for all the pieces of a group.
        void SpMakeFar(List<LzPiece> group)
        {
            var fNear = new List<Transform3D>(); var fMid = new List<Transform3D>(); var fFar = new List<Transform3D>();
            foreach (var j in group) SpFarLists(j, fNear, fMid, fFar);
            var mNear = RTMultiMeshLod(rtSleeperFar1, matConcrete, fNear.Count, SpFarBegin, 480f);
            SpFill(mNear, fNear, fNear.Count, null);
            var mMid = RTMultiMeshLod(rtSleeperFar1, matConcrete, fMid.Count, 480f, 1250f);
            SpFill(mMid, fMid, fMid.Count, null);
            var mFar = RTMultiMeshLod(rtSleeperFar2, matConcrete, fFar.Count, 1250f, 2600f);
            SpFill(mFar, fFar, fFar.Count, null);
        }

        void SpFarLists(LzPiece j, List<Transform3D> fNear, List<Transform3D> fMid, List<Transform3D> fFar)
        {
            for (int k = 0; k < j.N; k++)
            {
                int idx = j.IdxBase + k;
                if (idx % 2 == 0) fNear.Add(LzFarSleeper(j.T[k], 90f));
                if (idx % 4 == 0) fMid.Add(LzFarSleeper(j.T[k], 480f));
                if (idx % 8 == 0) fFar.Add(LzFarSleeper(j.T[k], 1250f));
            }
        }

        // The close and middle levels of one piece (the first half of LzMake).
        void SpMakeNear(LzPiece j)
        {
            var pSlp = RTMultiMeshLodColor(rtSleeperN26, matConcrete, j.N, 0f, RTSleeperNearRange);
            var pMid = RTMultiMeshLodColor(rtSleeperMid, matConcrete, j.N, RTSleeperNearRange, 150f);
            var pFit = RTMultiMeshLod(fitMesh, matFit, j.N * 2, 0f, 55f);
            SpFill(pSlp, j.T, j.N, j.C);
            SpFill(pMid, j.T, j.N, j.C);
            SpFill(pFit, j.F, j.N * 2, null);
        }

        void SpStore(LzPiece j)
        {
            int meshes = 0;
            foreach (var n in j.Nodes)
            {
                if (!GodotObject.IsInstanceValid(n) || n.GetParent() != this) return;
                if (n is MultiMeshInstance3D) meshes++;
            }
            if (meshes != (SpFarGroup ? 3 : 6)) return;          // not the expected sleeper set: LzUpdate frees it as before
            var set = new SpSet { Nodes = j.Nodes };
            foreach (var n in set.Nodes)
            {
                var g = n as GeometryInstance3D; Node3D a;
                if (g != null && visibilityAnchors.TryGetValue(g, out a)) { set.Anchors[g] = a; visibilityAnchors.Remove(g); }
                RemoveChild(n);
            }
            spPool.Push(set);
            j.Nodes = null;
        }

        // Called by LzBuild through LzMake.
        void SpMake(LzPiece j)
        {
            if (spPool.Count == 0)
            {
                if (SpFarGroup) { SpMakeNear(j); return; }
                var keep = j.Make; j.Make = null;
                try { LzMake(j); } finally { j.Make = keep; }        // the normal build
                return;
            }
            var set = spPool.Pop();
            // anchors first, so they are in the scene when the meshes look for them
            foreach (var n in set.Nodes) if (!(n is GeometryInstance3D)) AddChild(n);
            var mms = new List<MultiMesh>();
            foreach (var n in set.Nodes)
            {
                var mi = n as MultiMeshInstance3D;
                if (mi != null) { AddChild(mi); mms.Add(mi.Multimesh); }
                else if (n is GeometryInstance3D) AddChild(n);
            }
            foreach (var kv in set.Anchors) visibilityAnchors[kv.Key] = kv.Value;

            // same order as LzMake: full, middle, fittings, then (without grouping) far near, far mid, far far
            SpFill(mms[0], j.T, j.N, j.C);
            SpFill(mms[1], j.T, j.N, j.C);
            SpFill(mms[2], j.F, j.N * 2, null);
            if (mms.Count < 6) return;
            var fNear = new List<Transform3D>(); var fMid = new List<Transform3D>(); var fFar = new List<Transform3D>();
            SpFarLists(j, fNear, fMid, fFar);
            SpFill(mms[3], fNear, fNear.Count, null);
            SpFill(mms[4], fMid, fMid.Count, null);
            SpFill(mms[5], fFar, fFar.Count, null);
        }

        static void SpFill(MultiMesh mm, IList<Transform3D> t, int count, Color[] colors)
        {
            if (mm.InstanceCount != count) mm.InstanceCount = count;
            for (int i = 0; i < count; i++)
            {
                mm.SetInstanceTransform(i, t[i]);
                if (colors != null) mm.SetInstanceColor(i, colors[i]);
            }
        }

        // kept nodes are outside the scene, so the engine does not free them when the game screen closes
        void SpFree()
        {
            while (spPool.Count > 0)
                foreach (var n in spPool.Pop().Nodes)
                    if (GodotObject.IsInstanceValid(n) && n.GetParent() == null) n.Free();
        }
    }
}
