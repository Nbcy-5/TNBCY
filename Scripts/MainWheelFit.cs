using Godot;
using System.Collections.Generic;

namespace TNBCY
{
    // v5.124: turning wheels on the rails for every 3D coach and loco model.
    // The wheels drawn inside the model files stand still (and most coach files have only one wheelset per bogie),
    // so they are cut out and the game's own broad gauge wheelsets are put in their places.
    public partial class Main
    {
        class ModelWheels { public List<ArrayMesh> Meshes = new List<ArrayMesh>(); public List<List<int>> Kept = new List<List<int>>(); public List<Vector2> Axles = new List<Vector2>(); public float Seat; }
        readonly Dictionary<string, ModelWheels> wheelCache = new Dictionary<string, ModelWheels>();

        class WheelPart { public int Mesh, Surf; public List<int> Tris; public float Z, Bottom, R; }

        static void CollectModelMeshes(Node n, Transform3D t, List<MeshInstance3D> list, List<Transform3D> xf)
        {
            foreach (Node ch in n.GetChildren())
            {
                Transform3D ct = ch is Node3D c3 ? t * c3.Transform : t;
                if (ch is MeshInstance3D mi && mi.Mesh is ArrayMesh && mi.Skin == null) { list.Add(mi); xf.Add(ct); }
                CollectModelMeshes(ch, ct, list, xf);
            }
        }

        static int Find(int[] p, int a) { while (p[a] != a) { p[a] = p[p[a]]; a = p[a]; } return a; }

        // Every connected part of one surface that has the shape and place of a wheel.
        static void FindWheelParts(ArrayMesh mesh, int surf, int meshIdx, Transform3D xf, List<WheelPart> found)
        {
            if (mesh.SurfaceGetPrimitiveType(surf) != Mesh.PrimitiveType.Triangles) return;
            var arr = mesh.SurfaceGetArrays(surf);
            var v = arr[(int)Mesh.ArrayType.Vertex].AsVector3Array();
            var idx = arr[(int)Mesh.ArrayType.Index].AsInt32Array();
            if (v.Length == 0 || idx.Length == 0) return;
            var pos = new Vector3[v.Length]; var weld = new int[v.Length]; var par = new int[v.Length];
            var seen = new Dictionary<Vector3I, int>(); float minY = 1e9f;
            for (int i = 0; i < v.Length; i++)
            {
                pos[i] = xf * v[i]; minY = Mathf.Min(minY, pos[i].Y - RailTop);
                var key = new Vector3I(Mathf.RoundToInt(pos[i].X * 1000f), Mathf.RoundToInt(pos[i].Y * 1000f), Mathf.RoundToInt(pos[i].Z * 1000f));
                if (!seen.TryGetValue(key, out int first)) { first = i; seen[key] = i; }
                weld[i] = first; par[i] = i;
            }
            if (minY > .2f) return;
            for (int i = 0; i + 2 < idx.Length; i += 3)
            {
                int a = Find(par, weld[idx[i]]);
                par[Find(par, weld[idx[i + 1]])] = a;
                par[Find(par, weld[idx[i + 2]])] = a;
            }
            var tris = new Dictionary<int, List<int>>(); var lo = new Dictionary<int, Vector3>(); var hi = new Dictionary<int, Vector3>();
            for (int i = 0; i + 2 < idx.Length; i += 3)
            {
                int r = Find(par, weld[idx[i]]);
                if (!tris.TryGetValue(r, out var list)) { list = new List<int>(); tris[r] = list; lo[r] = pos[idx[i]]; hi[r] = pos[idx[i]]; }
                list.Add(i);
                for (int k = 0; k < 3; k++) { Vector3 p = pos[idx[i + k]]; lo[r] = lo[r].Min(p); hi[r] = hi[r].Max(p); }
            }
            foreach (var kv in tris)
            {
                Vector3 a = lo[kv.Key], b = hi[kv.Key];
                float bottom = a.Y - RailTop, dy = b.Y - a.Y, dz = b.Z - a.Z;
                if (bottom < .2f && dy > .7f && dy < 1.35f && dz > .7f && dz < 1.35f && Mathf.Abs(dy - dz) < .15f && Mathf.Max(-a.X, b.X) < 1.05f)
                    found.Add(new WheelPart { Mesh = meshIdx, Surf = surf, Tris = kv.Value, Z = (a.Z + b.Z) * .5f, Bottom = bottom, R = dy * .5f });
            }
        }

        // Cuts the model's own wheels out of the loco or coach and returns where its axles are (x = place along the car, y = radius).
        ModelWheels StripModelWheels(string key, Node3D holder)
        {
            var list = new List<MeshInstance3D>(); var xf = new List<Transform3D>();
            CollectModelMeshes(holder, Transform3D.Identity, list, xf);
            if (!wheelCache.TryGetValue(key, out var w) || w.Meshes.Count != list.Count)
            {
                w = new ModelWheels();
                var found = new List<WheelPart>();
                for (int m = 0; m < list.Count; m++)
                {
                    var am = (ArrayMesh)list[m].Mesh;
                    for (int s = 0; s < am.GetSurfaceCount(); s++) FindWheelParts(am, s, m, xf[m], found);
                }
                float low = 1e9f;
                foreach (var p in found) low = Mathf.Min(low, p.Bottom);
                found.RemoveAll(p => p.Bottom > low + .08f);        // round parts higher up are not wheels
                found.Sort((a, b) => a.Z.CompareTo(b.Z));
                foreach (var p in found)
                    if (w.Axles.Count == 0 || p.Z - w.Axles[w.Axles.Count - 1].X > .4f) w.Axles.Add(new Vector2(p.Z, p.R));
                if (found.Count > 0 && low > .05f) w.Seat = -low;   // a model that floats above the rail is lowered
                for (int m = 0; m < list.Count; m++)
                {
                    var am = (ArrayMesh)list[m].Mesh;
                    if (!found.Exists(p => p.Mesh == m)) { w.Meshes.Add(am); w.Kept.Add(null); continue; }
                    var nm = new ArrayMesh(); var kept = new List<int>();
                    for (int s = 0; s < am.GetSurfaceCount(); s++)
                    {
                        var arr = am.SurfaceGetArrays(s);
                        var cut = new HashSet<int>();
                        foreach (var p in found) if (p.Mesh == m && p.Surf == s) cut.UnionWith(p.Tris);
                        if (cut.Count > 0)
                        {
                            var idx = arr[(int)Mesh.ArrayType.Index].AsInt32Array(); var left = new List<int>();
                            for (int i = 0; i + 2 < idx.Length; i += 3) if (!cut.Contains(i)) { left.Add(idx[i]); left.Add(idx[i + 1]); left.Add(idx[i + 2]); }
                            if (left.Count == 0) continue;
                            arr[(int)Mesh.ArrayType.Index] = left.ToArray();
                        }
                        nm.AddSurfaceFromArrays(am.SurfaceGetPrimitiveType(s), arr);
                        nm.SurfaceSetMaterial(nm.GetSurfaceCount() - 1, am.SurfaceGetMaterial(s));
                        kept.Add(s);
                    }
                    w.Meshes.Add(nm); w.Kept.Add(kept);
                }
                wheelCache[key] = w;
            }
            for (int m = 0; m < list.Count; m++)
            {
                if (w.Kept[m] == null) continue;
                var mi = list[m];
                var over = new List<Material>();
                foreach (int s in w.Kept[m]) over.Add(mi.GetSurfaceOverrideMaterial(s));
                mi.Mesh = w.Meshes[m];
                for (int s = 0; s < over.Count; s++) mi.SetSurfaceOverrideMaterial(s, over[s]);
            }
            return w;
        }

        void AddSpinWheels(Node3D holder, List<Vector2> axles)
        {
            var sw = new SpinWheels();
            foreach (var a in axles)
            {
                float r = Mathf.Snapped(a.Y, .01f);
                var mi = new MeshInstance3D
                {
                    Mesh = WheelsetMesh(r), MaterialOverride = WheelMat(), Position = new Vector3(0f, RailTop + r, a.X),
                    CastShadow = GeometryInstance3D.ShadowCastingSetting.Off, VisibilityRangeEnd = 170f
                };
                sw.AddChild(mi); sw.Sets.Add(mi); sw.Radii.Add(r);
            }
            holder.AddChild(sw);
        }

        // A coach model from Assets/Coaches.
        void FitCoachWheels(Node3D holder, Node3D inst, ModelCoachSpec s)
        {
            var w = StripModelWheels("coach|" + s.id, holder);
            inst.Position += new Vector3(0f, w.Seat, 0f);
            var axles = new List<Vector2>();
            for (int i = 0; i < w.Axles.Count; i++)
            {
                Vector2 a = w.Axles[i];
                bool pair = (i > 0 && a.X - w.Axles[i - 1].X < 3.5f) || (i + 1 < w.Axles.Count && w.Axles[i + 1].X - a.X < 3.5f);
                if (pair) axles.Add(a);
                else { axles.Add(new Vector2(a.X - 1.28f, a.Y)); axles.Add(new Vector2(a.X + 1.28f, a.Y)); }   // one wheelset in the bogie: it needs two
            }
            if (s.id == "guard_slr" && axles.Count == 0)        // this model has no wheels at all: raise the body and give it two bogies
            {
                inst.Position += new Vector3(0f, .65f, 0f);
                EnsureCarMat();
                float bc = s.lengthM * .34f;
                var frames = BuildMesh(st => { foreach (float bz in new[] { -bc, bc }) BogieFrame(st, bz, new[] { -1.28f, 1.28f }, RailTop + .4575f, .97f, .14f); });
                holder.AddChild(new MeshInstance3D { Mesh = frames, MaterialOverride = carMat });
                foreach (float bz in new[] { -bc, bc }) { axles.Add(new Vector2(bz - 1.28f, .4575f)); axles.Add(new Vector2(bz + 1.28f, .4575f)); }
            }
            if (axles.Count > 0) AddSpinWheels(holder, axles);
        }

        // A loco model: runs once the whole loco (and the game's standard wheels) has been put together.
        internal void FitLocoWheels(Node3D inst, LocoSpec ls)
        {
            var holder = inst.GetParent()?.GetParent() as Node3D;
            if (holder == null) return;
            var w = StripModelWheels("loco|" + ls.id, holder);
            HideNodesNamed(inst, ls.hideNodes);                 // until now only the Trains preview did this
            if (w.Axles.Count != ls.axles.Count) return;        // no wheels in the model: the standard wheels stay
            foreach (Node ch in holder.GetChildren())
                if (ch is MultiMeshInstance3D old) old.Visible = false;
            AddSpinWheels(holder, w.Axles);                     // wheels exactly under the model's own bogies
        }
    }

    // Turns its wheelsets by the distance the vehicle moves (forwards and backwards).
    public partial class SpinWheels : Node3D
    {
        public List<MeshInstance3D> Sets = new List<MeshInstance3D>();
        public List<float> Radii = new List<float>();
        Vector3 last; bool has; float run;

        public override void _Process(double delta)
        {
            if (!IsVisibleInTree()) { has = false; return; }
            Vector3 p = GlobalPosition;
            if (has)
            {
                float d = (p - last).Dot(GlobalBasis.Z.Normalized());
                if (Mathf.Abs(d) > .0005f && Mathf.Abs(d) < 8f)
                {
                    run = Mathf.PosMod(run + d, 10000f);
                    var cam = GetViewport().GetCamera3D();
                    if (cam == null || cam.GlobalPosition.DistanceSquaredTo(p) < 200f * 200f)
                        for (int i = 0; i < Sets.Count; i++)
                            Sets[i].Basis = new Basis(Vector3.Right, Mathf.PosMod(run / Radii[i], Mathf.Tau));
                }
            }
            last = p; has = true;
        }
    }

    // Waits inside the loco model until it is in the scene, then fits the wheels.
    public partial class LocoWheelFitter : Node
    {
        public Main Owner3D; public LocoSpec Spec;
        bool done;

        public override void _Ready() { Callable.From(Fit).CallDeferred(); }

        void Fit()
        {
            if (done || Owner3D == null || !(GetParent() is Node3D inst)) return;
            done = true;
            try { Owner3D.FitLocoWheels(inst, Spec); }
            catch (System.Exception ex) { GD.PrintErr("loco wheels: " + ex.Message); }
        }
    }
}
