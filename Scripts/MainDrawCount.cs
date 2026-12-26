using Godot;
using System.Collections.Generic;

namespace TNBCY
{
    // Test tool (read only, changes nothing in the game): about every 20 s it counts which things are in view and within their
    // distance limit, grouped by kind, to show where the draw calls come from. Shown as a third line of the long-run readout (MainLongRun.cs):
    //    in view 2900: trees+bushes 400, grass 150, houses 80, ..., other batches 900, other single 1100, text 80
    // One count = one mesh surface in one node. It is an estimate: shadow passes and hidden-behind-something are not considered,
    // so it will not equal the DC number. The walk over the scene is spread over many frames (DcPerFrame nodes each).
    public partial class Main
    {
        const int DcPerFrame = 700;
        const ulong DcEveryUs = 20000000;
        static readonly string[] DcNames = { "trees+bushes", "grass", "houses", "landmarks", "fences", "streets", "other batches", "other single", "text" };
        sealed class DcAt { public Node N; public int Next, Kind; }

        readonly Stack<DcAt> dcWalk = new Stack<DcAt>();
        readonly Dictionary<ulong, int> dcRoots = new Dictionary<ulong, int>();
        readonly HashSet<ulong> dcTreeMesh = new HashSet<ulong>(), dcGrassMesh = new HashSet<ulong>();
        readonly int[] dcSum = new int[9];
        Godot.Collections.Array<Plane> dcPlanes; Vector3 dcEye; ulong dcNextUs; string dcText = "";

        void DcRoot(object n, int kind)
        {
            var g = n as GodotObject;
            if (g != null && GodotObject.IsInstanceValid(g)) dcRoots[g.GetInstanceId()] = kind;
        }

        void DcBegin()
        {
            dcRoots.Clear(); dcTreeMesh.Clear(); dcGrassMesh.Clear(); System.Array.Clear(dcSum, 0, dcSum.Length);
            foreach (var m in fstTree) dcTreeMesh.Add(m.Mesh.GetInstanceId());
            foreach (var m in fstBush) dcTreeMesh.Add(m.Mesh.GetInstanceId());
            foreach (var m in fstSmall) dcGrassMesh.Add(m.Mesh.GetInstanceId());
            foreach (var m in fstTall) dcGrassMesh.Add(m.Mesh.GetInstanceId());
            foreach (var n in tsbNodes) DcRoot(n, 2);
            foreach (var n in lmkNodes) DcRoot(n, 3);
            foreach (var n in sfNodes) DcRoot(n, 4);
            foreach (var n in scnNodes) DcRoot(n, 5);
            dcPlanes = cam.GetFrustum(); dcEye = cam.GlobalPosition;
            dcWalk.Push(new DcAt { N = this, Kind = -1 });
        }

        // called every frame by the long-run tool
        void DcStep()
        {
            if (cam == null || !GodotObject.IsInstanceValid(cam) || !cam.IsInsideTree()) return;
            if (dcWalk.Count == 0)
            {
                ulong now = Godot.Time.GetTicksUsec();
                if (now < dcNextUs) return;
                dcNextUs = now + DcEveryUs;
                DcBegin();
            }
            for (int done = 0; done < DcPerFrame && dcWalk.Count > 0; done++)
            {
                var at = dcWalk.Peek();
                if (!GodotObject.IsInstanceValid(at.N) || at.Next >= at.N.GetChildCount()) { dcWalk.Pop(); continue; }
                Node ch = at.N.GetChild(at.Next++);
                var n3 = ch as Node3D; if (n3 != null && !n3.Visible) continue;
                int kind; if (!dcRoots.TryGetValue(ch.GetInstanceId(), out kind)) kind = at.Kind;
                var gi = ch as GeometryInstance3D; if (gi != null) DcCount(gi, kind);
                if (ch.GetChildCount() > 0) dcWalk.Push(new DcAt { N = ch, Kind = kind });
            }
            if (dcWalk.Count == 0) DcFinish();
        }

        void DcCount(GeometryInstance3D gi, int kind)
        {
            Aabb box = gi.GlobalTransform * gi.GetAabb();
            Vector3 c = box.GetCenter(), ext = box.Size * .5f;
            float dist = c.DistanceTo(dcEye);
            if (gi.VisibilityRangeEnd > 0f && dist > gi.VisibilityRangeEnd) return;
            if (gi.VisibilityRangeBegin > 0f && dist < gi.VisibilityRangeBegin) return;
            foreach (Plane p in dcPlanes)
            {
                float reach = Mathf.Abs(p.Normal.X) * ext.X + Mathf.Abs(p.Normal.Y) * ext.Y + Mathf.Abs(p.Normal.Z) * ext.Z;
                if (p.DistanceTo(c) > reach) return;
            }
            var mmi = gi as MultiMeshInstance3D;
            if (mmi != null)
            {
                var mm = mmi.Multimesh; if (mm == null || mm.Mesh == null || mm.InstanceCount == 0) return;
                ulong id = mm.Mesh.GetInstanceId();
                if (dcTreeMesh.Contains(id)) kind = 0; else if (dcGrassMesh.Contains(id)) kind = 1;
                dcSum[kind < 0 ? 6 : kind] += mm.Mesh.GetSurfaceCount();
                return;
            }
            if (gi is Label3D) { dcSum[8] += 1; return; }
            var mi = gi as MeshInstance3D;
            int surfaces = mi != null ? (mi.Mesh == null ? 0 : mi.Mesh.GetSurfaceCount()) : 1;
            dcSum[kind < 0 ? 7 : kind] += surfaces;
        }

        void DcFinish()
        {
            int total = 0; foreach (int v in dcSum) total += v;
            var parts = new List<string>();
            for (int i = 0; i < dcSum.Length; i++) if (dcSum[i] > 0) parts.Add(DcNames[i] + " " + dcSum[i]);
            dcText = "in view " + total + ": " + string.Join(", ", parts);
            GD.Print("Draw count: " + dcText);
        }
    }
}
