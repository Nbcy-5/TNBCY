using Godot;
using System.Collections.Generic;

namespace TNBCY
{
    // Test tool (read only, changes nothing in the game): about every 20 s it counts which things are in view and within their
    // distance limit, grouped by kind, to show where the draw calls come from. Shown under the long-run readout (MainLongRun.cs):
    //    in view 2900: trees+bushes 400, grass 150, houses 80, ..., other batches 900, other single 1100, text 80
    //    single: box #404550 <1m 400, array vert 5-20m 300, ...        (the biggest parts of "other single")
    //    batch: ...                                                 (the biggest parts of "other batches")
    // A part of the second line is: the name of the nearest named parent (if any), the kind of mesh, its material
    // (#rrggbb = plain colour, tex = picture, vert = vertex colours, shader) and its longest side.
    // One count = one mesh surface in one node. It is an estimate: shadow passes and hidden-behind-something are not considered,
    // so it will not equal the DC number. The walk over the scene is spread over many frames (DcPerFrame nodes each).
    // "(counted N s ago)" after the first line means the numbers are old: no newer count has finished.
    // "count error: ..." names the last thing that went wrong while counting; that node is left out and the count goes on.
    public partial class Main
    {
        const int DcPerFrame = 700, DcTop = 6;
        const ulong DcEveryUs = 20000000, DcOldUs = 40000000, DcTextEveryUs = 1000000;
        static readonly string[] DcNames = { "trees+bushes", "grass", "houses", "landmarks", "fences", "streets", "other batches", "other single", "text" };
        sealed class DcAt { public Node N; public int Next, Kind; public string Owner; }

        readonly Stack<DcAt> dcWalk = new Stack<DcAt>();
        readonly Dictionary<ulong, int> dcRoots = new Dictionary<ulong, int>();
        readonly HashSet<ulong> dcTreeMesh = new HashSet<ulong>(), dcGrassMesh = new HashSet<ulong>();
        readonly Dictionary<string, int> dcSingles = new Dictionary<string, int>(), dcBatches = new Dictionary<string, int>();
        readonly HashSet<ulong> dcSleeperMesh = new HashSet<ulong>();
        int dcSleepers, dcFittings;       // the track part of "other batches"
        readonly int[] dcSum = new int[9];
        Godot.Collections.Array<Plane> dcPlanes; Vector3 dcEye; ulong dcNextUs, dcDoneUs, dcTextUs; string dcText = "", dcBody = "", dcError = "";

        void DcRoot(object n, int kind)
        {
            var g = n as GodotObject;
            if (g != null && GodotObject.IsInstanceValid(g)) dcRoots[g.GetInstanceId()] = kind;
        }

        void DcBegin()
        {
            dcError = "";
            dcRoots.Clear(); dcTreeMesh.Clear(); dcGrassMesh.Clear(); dcSingles.Clear(); dcBatches.Clear(); System.Array.Clear(dcSum, 0, dcSum.Length);
            dcSleepers = dcFittings = 0; dcSleeperMesh.Clear();
            foreach (var m in new[] { rtSleeperLod, rtSleeperN26, rtSleeperMid, rtSleeperFar1, rtSleeperFar2 })
                if (m != null) dcSleeperMesh.Add(m.GetInstanceId());
            foreach (var m in fstTree) dcTreeMesh.Add(m.Mesh.GetInstanceId());
            foreach (var m in fstBush) dcTreeMesh.Add(m.Mesh.GetInstanceId());
            foreach (var m in fstSmall) dcGrassMesh.Add(m.Mesh.GetInstanceId());
            foreach (var m in fstTall) dcGrassMesh.Add(m.Mesh.GetInstanceId());
            foreach (var n in tsbNodes) DcRoot(n, 2);
            foreach (var n in lmkNodes) DcRoot(n, 3);
            foreach (var n in sfNodes) DcRoot(n, 4);
            foreach (var n in scnNodes) DcRoot(n, 5);
            dcPlanes = cam.GetFrustum(); dcEye = cam.GlobalPosition;
            dcWalk.Push(new DcAt { N = this, Kind = -1, Owner = "" });
        }

        // called every frame by the long-run tool
        void DcStep()
        {
            if (cam == null || !GodotObject.IsInstanceValid(cam) || !cam.IsInsideTree()) return;
            ulong now = Godot.Time.GetTicksUsec();
            if (dcWalk.Count == 0 && now >= dcNextUs)
            {
                dcNextUs = now + DcEveryUs;
                try { DcBegin(); }
                catch (System.Exception ex) { dcWalk.Clear(); DcFail("start", ex); }
            }
            bool walked = dcWalk.Count > 0;
            for (int done = 0; done < DcPerFrame && dcWalk.Count > 0; done++)
            {
                var at = dcWalk.Peek(); Node ch;
                try
                {
                    if (!GodotObject.IsInstanceValid(at.N) || at.Next >= at.N.GetChildCount()) { dcWalk.Pop(); continue; }
                    ch = at.N.GetChild(at.Next++);
                }
                catch (System.Exception ex) { dcWalk.Pop(); DcFail("walk", ex); continue; }
                try { DcVisit(at, ch); }
                catch (System.Exception ex) { DcFail("node", ex); }
            }
            if (walked && dcWalk.Count == 0)
            {
                try { DcFinish(); dcDoneUs = now; dcTextUs = 0; }
                catch (System.Exception ex) { DcFail("end", ex); }
            }
            if (now >= dcTextUs) { dcTextUs = now + DcTextEveryUs; DcRefresh(now); }
        }

        void DcVisit(DcAt at, Node ch)
        {
            var n3 = ch as Node3D; if (n3 != null && !n3.Visible) return;
            // a viewport with its own 3D world (the menu's model viewer) is never seen by the game camera
            if (ch is SubViewport sv && sv.OwnWorld3D) return;
            int kind; if (!dcRoots.TryGetValue(ch.GetInstanceId(), out kind)) kind = at.Kind;
            int children = ch.GetChildCount();
            string owner = at.Owner;
            var gi = ch as GeometryInstance3D;
            if (children > 0 || gi != null)
            {
                string name = ch.Name.ToString();
                if (name.Length > 0 && name[0] != '@') owner = name.Length > 14 ? name.Substring(0, 14) : name;       // automatic names start with @
            }
            // the children are queued first, so that they are still counted if this node itself fails
            if (children > 0) dcWalk.Push(new DcAt { N = ch, Kind = kind, Owner = owner });
            if (gi != null) DcCount(gi, kind, owner);
        }

        void DcFail(string where, System.Exception ex)
        {
            string text = where + " " + ex.GetType().Name + ": " + ex.Message;
            if (text.Length > 90) text = text.Substring(0, 90);
            text = text.Replace('\n', ' ');
            if (dcError.Length == 0) GD.PrintErr("Draw count: " + text);
            dcError = text;
        }

        // the text that is shown: the last finished count, its age when it is old, and the last error
        void DcRefresh(ulong now)
        {
            string text = dcBody;
            if (text.Length > 0 && now - dcDoneUs > DcOldUs)
            {
                int end = text.IndexOf('\n');
                text = text.Insert(end < 0 ? text.Length : end, " (counted " + (now - dcDoneUs) / 1000000 + " s ago)");
            }
            if (dcError.Length > 0) text += (text.Length > 0 ? "\n" : "") + "count error: " + dcError;
            dcText = text;
        }

        void DcCount(GeometryInstance3D gi, int kind, string owner)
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
                int parts = mm.Mesh.GetSurfaceCount();
                dcSum[kind < 0 ? 6 : kind] += parts;
                if (kind < 0 && parts > 0)
                {
                    string label = owner;
                    if (dcSleeperMesh.Contains(id)) { dcSleepers += parts; label = "sleeper"; }
                    else if (fitMesh != null && id == fitMesh.GetInstanceId()) { dcFittings += parts; label = "fitting"; }
                    DcAdd(dcBatches, label, mm.Mesh, DcLook(mmi.MaterialOverride ?? mm.Mesh.SurfaceGetMaterial(0)), box.Size, parts);
                }
                return;
            }
            if (gi is Label3D) { dcSum[8] += 1; return; }
            var mi = gi as MeshInstance3D;
            int surfaces = mi != null ? (mi.Mesh == null ? 0 : mi.Mesh.GetSurfaceCount()) : 1;
            dcSum[kind < 0 ? 7 : kind] += surfaces;
            if (kind >= 0 || surfaces == 0) return;
            string look = mi != null ? DcLook(mi.MaterialOverride ?? mi.GetActiveMaterial(0)) : "";
            DcAdd(dcSingles, owner, mi?.Mesh, look, box.Size, surfaces);
        }

        static void DcAdd(Dictionary<string, int> into, string owner, Mesh mesh, string look, Vector3 s, int count)
        {
            string shape = mesh != null ? mesh.GetClass().Replace("Mesh", "").ToLowerInvariant() : "other";
            float side = Mathf.Max(s.X, Mathf.Max(s.Y, s.Z));
            string size = side < 1f ? "<1m" : side < 5f ? "1-5m" : side < 20f ? "5-20m" : side < 100f ? "20-100m" : ">100m";
            string key = (owner.Length > 0 ? owner + " " : "") + shape + (look.Length > 0 ? " " + look : "") + " " + size;
            int have; into.TryGetValue(key, out have); into[key] = have + count;
        }

        // what the first surface is painted with
        static string DcLook(Material mat)
        {
            if (mat is ShaderMaterial) return "shader";
            var bm = mat as BaseMaterial3D; if (bm == null) return "plain";
            if (bm.VertexColorUseAsAlbedo) return "vert";
            if (bm.AlbedoTexture != null) return "tex";
            return "#" + bm.AlbedoColor.ToHtml(false);
        }

        void DcLine(string title, Dictionary<string, int> from)
        {
            var list = new List<KeyValuePair<string, int>>(from);
            list.Sort((a, b) => b.Value.CompareTo(a.Value));
            var top = new List<string>();
            for (int i = 0; i < list.Count && i < DcTop; i++) top.Add(list[i].Key + " " + list[i].Value);
            if (top.Count > 0) dcBody += "\n" + title + ": " + string.Join(", ", top);
        }

        void DcFinish()
        {
            int total = 0; foreach (int v in dcSum) total += v;
            var parts = new List<string>();
            for (int i = 0; i < dcSum.Length; i++) if (dcSum[i] > 0) parts.Add(DcNames[i] + " " + dcSum[i]);
            dcBody = "in view " + total + ": " + string.Join(", ", parts);
            dcBody += "\ntrack in other batches: sleepers " + dcSleepers + ", rail fittings " + dcFittings;
            DcLine("single", dcSingles);
            DcLine("batch", dcBatches);
            GD.Print("Draw count: " + dcBody);
        }
    }
}
