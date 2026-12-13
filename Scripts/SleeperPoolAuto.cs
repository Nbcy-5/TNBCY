using Godot;
using System.Collections.Generic;

namespace TNBCY
{
    // Autoload: ten times a second it lets Main keep sleeper pieces for reuse.
    public partial class SleeperPoolAuto : Node
    {
        double acc;

        public override void _Process(double delta)
        {
            acc += delta;
            if (acc < .1) return;
            acc = 0;
            try
            {
                var tree = GetTree();
                if (tree == null) return;
                var m = tree.CurrentScene as Main;
                if (m == null && tree.Root != null)
                    foreach (Node ch in tree.Root.GetChildren()) { m = ch as Main; if (m != null) break; }
                if (m != null) m.SpTick();
            }
            catch (System.Exception ex) { GD.PrintErr("SleeperPoolAuto: " + ex.Message); }
        }
    }

    // Sleeper reuse: when a sleeper piece of the lazy track (MainTrackLazy.cs) is far enough to be freed, its nodes are taken out of
    // the scene and kept. The next sleeper piece to be built gets those nodes back with its own positions, so nothing is created or
    // deleted. Build distances and the look are unchanged. Switch off: set SpEnabled to false.
    public partial class Main
    {
        static readonly bool SpEnabled = true;
        const int SpMaxSets = 60;

        sealed class SpSet
        {
            public List<Node> Nodes;
            public readonly Dictionary<GeometryInstance3D, Node3D> Anchors = new Dictionary<GeometryInstance3D, Node3D>();
        }
        readonly Stack<SpSet> spPool = new Stack<SpSet>();
        readonly List<LzPiece> spPieces = new List<LzPiece>();
        bool spAdopted;

        public void SpTick()
        {
            if (!SpEnabled || !lzReady || cam == null) return;
            if (!spAdopted)
            {
                spAdopted = true;
                TreeExiting += SpFree;
                foreach (var j in lzPieces)
                    if (j.T != null && j.Make == null) { var piece = j; piece.Make = () => SpMake(piece); spPieces.Add(piece); }
            }
            Vector3 c = cam.GlobalPosition;
            foreach (var j in spPieces)
            {
                if (spPool.Count >= SpMaxSets) break;
                // taken a little before LzUpdate would free it (LzHyst)
                if (j.Nodes != null && StrmDist(c, j.Ctr) > LzInDist(j) + LzHyst - 50f) SpStore(j);
            }
        }

        void SpStore(LzPiece j)
        {
            int meshes = 0;
            foreach (var n in j.Nodes)
            {
                if (!GodotObject.IsInstanceValid(n) || n.GetParent() != this) return;
                if (n is MultiMeshInstance3D) meshes++;
            }
            if (meshes != 6) return;          // not the expected sleeper set: LzUpdate frees it as before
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

            // same order as LzMake: full, middle, fittings, far near, far mid, far far
            var fNear = new List<Transform3D>(); var fMid = new List<Transform3D>(); var fFar = new List<Transform3D>();
            for (int k = 0; k < j.N; k++)
            {
                int idx = j.IdxBase + k;
                if (idx % 2 == 0) fNear.Add(LzFarSleeper(j.T[k], 90f));
                if (idx % 4 == 0) fMid.Add(LzFarSleeper(j.T[k], 480f));
                if (idx % 8 == 0) fFar.Add(LzFarSleeper(j.T[k], 1250f));
            }
            SpFill(mms[0], j.T, j.N, j.C);
            SpFill(mms[1], j.T, j.N, j.C);
            SpFill(mms[2], j.F, j.N * 2, null);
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
