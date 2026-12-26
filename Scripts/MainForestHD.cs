using Godot;
using System.Collections.Generic;

namespace TNBCY
{
    // v5.123: scenery from the Forest HD pack (Assets/Forest/*.glb, only the .glb files are needed, the textures are inside them).
    //  - trees  : every round tree and every pine of the old scenery is replaced by one of 26 real tree varieties (birch, oak, acacia, poplar, summer trees ...).
    //             Every 450 m patch of the route gets its own mix of 9 varieties (like real woods), all 26 are used along the route. Palms stay.
    //             A tree is made smaller (or swapped for a slim variety, or left out) when it would reach into the track, so no tree grows through a train.
    //  - bushes : the old shrubs and the hedge rows of MainBushes.cs become long, wide shrubs (3 varieties); a hedge piece of 7.6 m becomes 3 shrubs.
    //  - grass  : low weeds and tufts on the track bed between and beside the rails (random patches), and grass, flowers and reeds beside the tracks.
    //  Cards are 3 crossed alpha-cut quads (6 triangles), drawn from both sides, with soft vertex shading and up-pointing normals (no flipping light, no flicker from lighting).
    //  Everything is placed in MultiMeshes with the same distance ranges as the other scenery. If a file is missing the old scenery simply stays.
    //  Every step has its own try / catch.
    //
    // Sliced build (lag fix): the swap of the old scenery for the Forest HD scenery used to happen in one single frame for the whole route
    // (tens of thousands of instances, about 50,000 grass clumps, 49 model files loaded one after the other), which froze the game a moment
    // after the start of a drive. Nothing about the look changed. The same work now runs in small time slices (FstFrameMs per frame):
    //   - the .glb files are requested in the background as soon as the scenery is scheduled, and turned into meshes one per frame
    //   - the replacement of trees, shrubs, hedges, tufts and the grass build are "jobs" that give the frame back every few hundred instances
    //   - the new MultiMeshes of every 450 m patch are created nearest to the camera first, so the ground around the train is done first
    //   - the old batches are taken away a few per frame (FstDropSliced), not all in one frame
    // Models, scales, tints, view distances and numbers of instances are exactly the same as before.
    //
    // Timing: the slowest forest step of 30 ms or more is kept in fstWorstName / fstWorstMs and shown on the scenery status line (MainScnStatus.cs).
    // For the grass build the name also says which part it was (fstGrassPart).
    //
    // Lazy patches (MainLazyForest.cs): FstSpawnSliced keeps the numbers of every 450 m patch and the nodes of a patch are only made while the camera is near it.
    public partial class Main
    {
        struct FstDef { public string F; public float H0, H1, W0, W1; }
        static FstDef FstD(string f, float h0, float h1, float w0 = 0f, float w1 = 0f) { return new FstDef { F = f, H0 = h0, H1 = h1, W0 = w0, W1 = w1 }; }
        sealed class FstModel { public FstDef D; public ArrayMesh Mesh; public StandardMaterial3D Mat; public float H, HalfW; }
        struct FstG { public Transform3D T; public Color C; }
        struct FstOb { public float X, Z, R2; }

        const string FstDir = "res://Assets/Forest/";
        const bool FstKeepPalms = true;
        const float FstTreeRange = 1300f, FstBushRange = 600f, FstSmallRange = 170f, FstTallRange = 240f;
        const float FstFrameMs = 3f;               // time given to the sliced jobs in every frame
        const float FstSlowMs = 30f;               // a step this long is worth showing
        const int FstDropPerStep = 8;              // old batches removed before the frame is checked again

        static readonly FstDef[] FstTreeDefs = {
            FstD("forest_summer_027__trees1", 14f, 22f), FstD("forest_summer_106__tress", 6f, 9f), FstD("forest_summer_109__trees1", 10f, 16f),
            FstD("forest_summer_110__trees1", 10f, 15f), FstD("forest_summer_111__trees1", 14f, 22f), FstD("forest_summer_118__trees1", 10f, 16f),
            FstD("forest_summer_132__trees1", 7f, 11f), FstD("forest_summer_136__trees1", 11f, 17f), FstD("forest_summer_14__trees1", 11f, 17f),
            FstD("forest_summer_76__trees1", 9f, 14f), FstD("forest_summer_86__trees1", 9f, 14f), FstD("forest_summer_96__trees1", 8f, 12f),
            FstD("forest_summer_acacia_01__trees1", 8f, 12f), FstD("forest_summer_acacia_02__trees1", 8f, 12f), FstD("forest_summer_acacia_03__trees1", 9f, 13f),
            FstD("forest_summer_acacia_04__trees1", 9f, 13f), FstD("forest_summer_birch_02__trees1", 12f, 18f), FstD("forest_summer_birch_04__trees_b1", 9f, 14f),
            FstD("forest_summer_birch_06__trees1", 14f, 22f), FstD("forest_summer_birch_10__trees1", 13f, 19f), FstD("forest_summer_birch_13__tress", 12f, 18f),
            FstD("forest_summer_birch_14__trees1", 14f, 22f), FstD("forest_summer_birch_15__trees1", 16f, 24f), FstD("forest_summer_oak_01__trees1", 11f, 16f),
            FstD("forest_summer_poplar_02__trees1", 16f, 25f), FstD("forest_summer_spline_08__trees1", 12f, 18f) };
        static readonly FstDef[] FstBushDefs = {
            FstD("forest_summer_bushes_01__trees", 1.5f, 2.5f, 4.2f, 6.2f), FstD("forest_summer_bushes_04__trees", 2.2f, 3.2f, 2.6f, 3.6f), FstD("forest_summer_bushes_05__trees", 1.4f, 2.2f, 3.2f, 5f) };
        static readonly FstDef[] FstSmallDefs = {
            FstD("forest_grass_31__grass", .25f, .5f), FstD("forest_summer_grass_03__trees1", .3f, .55f), FstD("forest_grass_15_10x20m__grass", .3f, .55f),
            FstD("forest_grass_06__grass", .3f, .55f), FstD("forest_summer_grass_01__trees1", .35f, .6f), FstD("forest_grass_04__grass", .3f, .55f) };
        static readonly FstDef[] FstTallDefs = {
            FstD("forest_grass_15_10x20m__grass", .7f, 1.4f), FstD("forest_grass_17_20x20m__grass", .8f, 1.5f), FstD("forest_grass_31__grass", .6f, 1.2f),
            FstD("forest_grass_06__grass", .7f, 1.4f), FstD("forest_grass_04__grass", .7f, 1.3f), FstD("forest_grass_01__grass", .8f, 1.5f),
            FstD("forest_grass_02__grass", .6f, 1.2f), FstD("forest_grass_23__grass", .8f, 1.4f), FstD("forest_grass_23__graas1", .8f, 1.5f),
            FstD("forest_summer_grass_01__trees1", .8f, 1.4f), FstD("forest_grass_07__grass", .7f, 1.2f), FstD("forest_grass_30__grass", .6f, 1.1f),
            FstD("forest_grass_29__grass", .5f, .9f), FstD("forest_grass_03__grass", .7f, 1.2f) };

        bool fstScheduled, fstReady, fstDone, fstGrassBuilt, fstFrameArmed; int fstTries, fstLoadIdx; object fstGrassGraph;
        readonly List<FstModel> fstTree = new List<FstModel>(), fstBush = new List<FstModel>(), fstSmall = new List<FstModel>(), fstTall = new List<FstModel>();
        readonly List<int> fstNarrow = new List<int>();
        readonly List<Node> fstGrassNodes = new List<Node>();
        readonly Dictionary<long, int[]> fstSets = new Dictionary<long, int[]>();
        readonly Queue<IEnumerator<int>> fstQueue = new Queue<IEnumerator<int>>();
        readonly HashSet<string> fstRequested = new HashSet<string>();
        string fstWorstName = "", fstGrassPart = ""; double fstWorstMs;

        // ------------------------------------------------------------------ scheduling
        void FstSchedule()
        {
            if (fstScheduled) return; fstScheduled = true;
            try { FstPreloadAll(); } catch (System.Exception ex) { GD.PrintErr("Forest preload: " + ex.Message); }
            FstArmFrame();
            FstWait();
        }

        void FstWait()
        {
            var tree = GetTree(); if (tree == null) return;
            tree.CreateTimer(1.5).Timeout += FstPoll;
        }

        void FstPoll()
        {
            if (!GodotObject.IsInstanceValid(this) || !IsInsideTree()) return;
            fstTries++;
            try
            {
                FstArmFrame();
                if (!fstReady)
                {
                    // the models load in the background from the start (one mesh per frame); the swap starts as soon as they and the old scenery are there
                    if (scTree != null && scBush != null && fstLoadIdx >= FstTotalDefs()) { fstReady = true; FstFinishLoad(); }
                }
                else if (!fstDone) { var sw = System.Diagnostics.Stopwatch.StartNew(); FstPass(); FstTime("pass", sw); }
            }
            catch (System.Exception ex) { GD.PrintErr("Forest HD: " + ex.Message); }
            if (fstTries < 260 && !fstDone) FstWait();
        }

        int FstTotalDefs() { return FstTreeDefs.Length + FstBushDefs.Length + FstSmallDefs.Length + FstTallDefs.Length; }

        // ------------------------------------------------------------------ frame slicing
        void FstArmFrame()
        {
            if (fstFrameArmed) return;
            var tree = GetTree(); if (tree == null) return;
            fstFrameArmed = true;
            tree.ProcessFrame += FstOnFrame;
        }

        void FstEnqueue(IEnumerable<int> job) { fstQueue.Enqueue(job.GetEnumerator()); FstArmFrame(); }

        // keeps the slowest step for the status line
        void FstTime(string name, System.Diagnostics.Stopwatch sw)
        {
            double ms = sw.Elapsed.TotalMilliseconds;
            if (ms < FstSlowMs || ms <= fstWorstMs) return;
            fstWorstMs = ms; fstWorstName = name;
            GD.Print("Forest slow step: " + name + " " + (int)ms + " ms");
        }

        // "<FstBuildGrass>d__80" becomes "FstBuildGrass"
        static string FstJobName(object job)
        {
            string n = job.GetType().Name; int a = n.IndexOf('<'), b = n.IndexOf('>');
            return a >= 0 && b > a + 1 ? n.Substring(a + 1, b - a - 1) : n;
        }

        void FstOnFrame()
        {
            if (!GodotObject.IsInstanceValid(this) || !IsInsideTree()) return;
            var part = System.Diagnostics.Stopwatch.StartNew();
            try { LfTick(); } catch (System.Exception ex) { GD.PrintErr("Lazy forest: " + ex.Message); }      // builds / frees the nodes of the lazy patches (MainLazyForest.cs)
            FstTime("patches", part);
            if (!fstReady && !fstDone && fstScheduled && fstLoadIdx < FstTotalDefs())
            {
                part.Restart();
                try { FstLoadSome(1); } catch (System.Exception ex) { GD.PrintErr("Forest load: " + ex.Message); }
                FstTime("load", part);
            }
            if (fstQueue.Count == 0) return;
            var sw = System.Diagnostics.Stopwatch.StartNew();
            while (fstQueue.Count > 0 && sw.Elapsed.TotalMilliseconds < FstFrameMs)
            {
                var it = fstQueue.Peek(); bool more = false;
                part.Restart();
                try { more = it.MoveNext(); } catch (System.Exception ex) { GD.PrintErr("Forest job: " + ex.Message); }
                string job = FstJobName(it);
                FstTime(job == "FstBuildGrass" ? "grass " + fstGrassPart : job, part);
                if (!more) fstQueue.Dequeue();
            }
        }

        // ------------------------------------------------------------------ model loading
        void FstPre(HashSet<string> seen, FstDef d)
        {
            string path = FstDir + d.F + ".glb";
            if (!seen.Add(path) || !ResourceLoader.Exists(path)) return;
            ResourceLoader.LoadThreadedRequest(path);
            fstRequested.Add(path);
        }

        void FstPreloadAll()
        {
            var seen = new HashSet<string>();
            foreach (var d in FstTreeDefs) FstPre(seen, d);
            foreach (var d in FstBushDefs) FstPre(seen, d);
            foreach (var d in FstSmallDefs) FstPre(seen, d);
            foreach (var d in FstTallDefs) FstPre(seen, d);
        }

        PackedScene FstScene(string path)
        {
            PackedScene ps = null;
            if (fstRequested.Remove(path)) { try { ps = ResourceLoader.LoadThreadedGet(path) as PackedScene; } catch (System.Exception) { } }
            if (ps == null) ps = GD.Load<PackedScene>(path);
            return ps;
        }

        void FstLoadSome(int n)
        {
            int total = FstTotalDefs();
            for (int c = 0; c < n && fstLoadIdx < total; c++)
            {
                int i = fstLoadIdx; FstDef d; List<FstModel> dst; int cls;
                if (i < FstTreeDefs.Length) { d = FstTreeDefs[i]; dst = fstTree; cls = 0; }
                else if (i < FstTreeDefs.Length + FstBushDefs.Length) { d = FstBushDefs[i - FstTreeDefs.Length]; dst = fstBush; cls = 1; }
                else if (i < FstTreeDefs.Length + FstBushDefs.Length + FstSmallDefs.Length) { d = FstSmallDefs[i - FstTreeDefs.Length - FstBushDefs.Length]; dst = fstSmall; cls = 2; }
                else { d = FstTallDefs[i - FstTreeDefs.Length - FstBushDefs.Length - FstSmallDefs.Length]; dst = fstTall; cls = 2; }
                string path = FstDir + d.F + ".glb";
                if (fstRequested.Contains(path) && ResourceLoader.LoadThreadedGetStatus(path) == ResourceLoader.ThreadLoadStatus.InProgress) break;   // still reading in the background: next frame
                fstLoadIdx++;
                FstModel m = null;
                try { m = FstLoad(d, cls); } catch (System.Exception ex) { GD.PrintErr("Forest model " + d.F + ": " + ex.Message); }
                if (m != null) dst.Add(m);
            }
        }

        void FstFinishLoad()
        {
            int all = fstTree.Count + fstBush.Count + fstSmall.Count + fstTall.Count;
            if (all == 0) { fstDone = true; GD.Print("Forest HD: no models in " + FstDir + " (copy the .glb files there), scenery unchanged"); return; }
            var idx = new List<int>(); for (int i = 0; i < fstTree.Count; i++) idx.Add(i);
            idx.Sort((a, b) => (fstTree[a].HalfW / fstTree[a].H).CompareTo(fstTree[b].HalfW / fstTree[b].H));
            for (int i = 0; i < idx.Count && i < 5; i++) fstNarrow.Add(idx[i]);
            GD.Print("Forest HD: " + fstTree.Count + " trees, " + fstBush.Count + " shrubs, " + fstSmall.Count + " track weeds, " + fstTall.Count + " grasses loaded");
        }

        static MeshInstance3D FstFindMesh(Node n)
        {
            var m = n as MeshInstance3D; if (m != null && m.Mesh != null) return m;
            foreach (Node ch in n.GetChildren()) { var r = FstFindMesh(ch); if (r != null) return r; }
            return null;
        }

        // reads the 3 crossed cards of a .glb and rebuilds them with soft vertex shading and up-pointing normals
        FstModel FstLoad(FstDef d, int cls)
        {
            string path = FstDir + d.F + ".glb";
            if (!ResourceLoader.Exists(path)) return null;
            var ps = FstScene(path); if (ps == null) return null;
            Node root = ps.Instantiate(); if (root == null) return null;
            try
            {
                var mi = FstFindMesh(root); if (mi == null) return null;
                Transform3D xf = Transform3D.Identity; Node cur = mi;
                while (cur != null) { var n3 = cur as Node3D; if (n3 != null) xf = n3.Transform * xf; if (ReferenceEquals(cur, root)) break; cur = cur.GetParent(); }
                var mesh = mi.Mesh; if (mesh == null || mesh.GetSurfaceCount() < 1) return null;
                Texture2D tex = null;
                var bm = mesh.SurfaceGetMaterial(0) as BaseMaterial3D; if (bm == null) bm = mi.GetActiveMaterial(0) as BaseMaterial3D;
                if (bm != null) tex = bm.AlbedoTexture;
                if (tex == null) return null;
                var arr = mesh.SurfaceGetArrays(0);
                Vector3[] vtx = arr[(int)Mesh.ArrayType.Vertex].AsVector3Array();
                Vector2[] uv = arr[(int)Mesh.ArrayType.TexUV].AsVector2Array();
                int[] idx = null; var iv = arr[(int)Mesh.ArrayType.Index]; if (iv.VariantType != Variant.Type.Nil) idx = iv.AsInt32Array();
                if (vtx == null || vtx.Length < 3) return null;
                var tv = new Vector3[vtx.Length]; float top = 0f, hw = 0f;
                for (int i = 0; i < vtx.Length; i++)
                {
                    tv[i] = xf * vtx[i];
                    if (tv[i].Y > top) top = tv[i].Y;
                    hw = Mathf.Max(hw, Mathf.Max(Mathf.Abs(tv[i].X), Mathf.Abs(tv[i].Z)));
                }
                if (top < .01f || hw < .01f) return null;
                bool indexed = idx != null && idx.Length >= 3;
                int count = indexed ? idx.Length : vtx.Length;
                var st = new SurfaceTool(); st.Begin(Mesh.PrimitiveType.Triangles);
                for (int k = 0; k + 2 < count; k += 3)
                    for (int q = 0; q < 3; q++)
                    {
                        int vi = indexed ? idx[k + q] : k + q;
                        if (vi < 0 || vi >= tv.Length) continue;
                        Vector3 v = tv[vi]; Vector2 u = (uv != null && vi < uv.Length) ? uv[vi] : Vector2.Zero;
                        float f = Mathf.Clamp(v.Y / top, 0f, 1f);
                        float sh = cls == 2 ? Mathf.Lerp(.74f, 1f, f) : Mathf.Lerp(.58f, 1f, Mathf.Sqrt(f));
                        Vector3 nr = Vector3.Up;
                        if (cls != 2) { Vector3 rad = new Vector3(v.X, 0f, v.Z).Normalized(); nr = (Vector3.Up * .85f + rad * .35f).Normalized(); }
                        st.SetColor(new Color(sh, sh, sh)); st.SetNormal(nr); st.SetUV(u); st.AddVertex(v);
                    }
                var am = st.Commit(); if (am == null) return null;
                var mat = new StandardMaterial3D
                {
                    AlbedoTexture = tex, VertexColorUseAsAlbedo = true, Roughness = 1f, Metallic = 0f,
                    Transparency = BaseMaterial3D.TransparencyEnum.AlphaScissor, AlphaScissorThreshold = cls == 2 ? .35f : .42f,
                    CullMode = BaseMaterial3D.CullModeEnum.Disabled, TextureFilter = BaseMaterial3D.TextureFilterEnum.LinearWithMipmapsAnisotropic
                };
                return new FstModel { D = d, Mesh = am, Mat = mat, H = top, HalfW = hw };
            }
            finally { try { root.Free(); } catch (System.Exception) { } }
        }

        // ------------------------------------------------------------------ helpers
        static float FstTrackDist(Dictionary<long, List<Vector3>> g, Vector3 p)
        {
            int cx = Mathf.FloorToInt(p.X / 12f), cz = Mathf.FloorToInt(p.Z / 12f); float best = 1e12f;
            for (int dx = -1; dx <= 1; dx++)
                for (int dz = -1; dz <= 1; dz++)
                {
                    List<Vector3> l; if (!g.TryGetValue(ScKeyI(cx + dx, cz + dz), out l)) continue;
                    foreach (var q in l) { float ex = q.X - p.X, ez = q.Z - p.Z, d2 = ex * ex + ez * ez; if (d2 < best) best = d2; }
                }
            return best > 1e11f ? 99f : Mathf.Sqrt(best);
        }

        // every 450 m patch gets its own mix of "count" of the "n" varieties
        int[] FstCellSet(long ck, int n, int count, int salt)
        {
            long key = unchecked(ck * 8L + salt); int[] set;
            if (fstSets.TryGetValue(key, out set)) return set;
            count = Mathf.Clamp(count, 1, n);
            var rng = new RandomNumberGenerator { Seed = unchecked((ulong)(key * 2654435761L + 12345L)) };
            var all = new int[n]; for (int i = 0; i < n; i++) all[i] = i;
            for (int i = 0; i < count; i++) { int j = rng.RandiRange(i, n - 1); int t = all[i]; all[i] = all[j]; all[j] = t; }
            set = new int[count]; System.Array.Copy(all, set, count);
            fstSets[key] = set; return set;
        }

        static void FstPut(Dictionary<long, List<FstG>[]> cells, int nModels, long ck, int m, Transform3D t, Color c)
        {
            List<FstG>[] arr; if (!cells.TryGetValue(ck, out arr)) { arr = new List<FstG>[nModels]; cells[ck] = arr; }
            if (arr[m] == null) arr[m] = new List<FstG>();
            arr[m].Add(new FstG { T = t, C = c });
        }

        // Creates the MultiMeshes of every 450 m patch, the patch nearest to the camera first, and gives the frame back after every patch.
        // The new nodes are already at ground height: the embankment must not lower them again (they are marked one by one).
        // With LfEnabled the patch is only registered (MainLazyForest.cs): its nodes are made while the camera is near it (straight away if it is near now).
        IEnumerable<int> FstSpawnSliced(Dictionary<long, List<FstG>[]> cells, List<FstModel> models, float range, List<Node> keep)
        {
            var order = new List<KeyValuePair<float, long>>();
            Vector3 cp = cam != null ? cam.GlobalPosition : Vector3.Zero;
            foreach (var kv in cells)
            {
                float best = 1e12f;
                foreach (var l in kv.Value)
                {
                    if (l == null || l.Count == 0) continue;
                    Vector3 o = l[0].T.Origin; float dx = o.X - cp.X, dz = o.Z - cp.Z;
                    best = Mathf.Min(best, dx * dx + dz * dz);
                }
                order.Add(new KeyValuePair<float, long>(best, kv.Key));
            }
            order.Sort((a, b) => a.Key.CompareTo(b.Key));
            foreach (var oc in order)
            {
                var arr = cells[oc.Value];
                if (LfEnabled) LfAdd(arr, models, range);
                else
                    for (int m = 0; m < arr.Length && m < models.Count; m++)
                    {
                        var l = arr[m]; if (l == null || l.Count == 0) continue;
                        int before = GetChildCount();
                        var mm = MM(models[m].Mesh, models[m].Mat, l.Count, range, true);
                        for (int i = 0; i < l.Count; i++) { mm.SetInstanceTransform(i, l[i].T); mm.SetInstanceColor(i, l[i].C); }
                        FstMark(before, keep);
                    }
                yield return 0;
            }
        }

        // takes the replaced batches away a few at a time
        IEnumerable<int> FstDropSliced(List<MultiMeshInstance3D> olds)
        {
            int n = 0;
            foreach (var old in olds)
            {
                if (!GodotObject.IsInstanceValid(old)) continue;
                ScDrop(old);
                if (++n % FstDropPerStep == 0) yield return 0;
            }
        }

        void FstMark(int before, List<Node> keep)
        {
            int cnt = GetChildCount();
            for (int i = before; i < cnt; i++)
            {
                var ch = GetChild(i); if (keep != null) keep.Add(ch);
                if (ch is MultiMeshInstance3D) embSunk.Add(ch.GetInstanceId());
            }
        }

        static Color FstTint(float h1, float h2, float lo, float hi)
        {
            float g = lo + (hi - lo) * h1;
            return new Color(g * (.95f + .06f * h2), g, g * (.90f + .08f * h2));
        }

        static float FstH(Vector3 p, float k, int seed) { return ScH((int)(p.X * k), (int)(p.Z * k), seed); }

        // ------------------------------------------------------------------ the pass (every 1.5 s: late planted trees and rebuilt hedges are caught too)
        bool FstIsOld(Mesh m, ArrayMesh[] set, bool skipPalm)
        {
            var am = m as ArrayMesh; if (am == null || set == null) return false;
            for (int v = 0; v < set.Length; v++) { if (skipPalm && v == 3) continue; if (set[v] == am) return true; }
            return false;
        }

        IEnumerable<int> FstAnchorJob()
        {
            try { RefreshVisibilityAnchors(); } catch (System.Exception ex) { GD.PrintErr("Forest anchors: " + ex.Message); }
            yield break;
        }

        void FstPass()
        {
            if (fstQueue.Count > 0) return;                       // the last swap is still being built in slices
            if (!(embReady || embGiveUp) && fstTries < 90) return;
            var oldTrees = new List<MultiMeshInstance3D>(); var oldBushes = new List<MultiMeshInstance3D>();
            var hedges = new List<MultiMeshInstance3D>(); var tufts = new List<MultiMeshInstance3D>();
            var kids = GetChildren();
            for (int i = 0; i < kids.Count; i++)
            {
                var mi = kids[i] as MultiMeshInstance3D;
                if (mi == null || !GodotObject.IsInstanceValid(mi) || mi.Multimesh == null || mi.Multimesh.Mesh == null) continue;
                var ms = mi.Multimesh.Mesh;
                if (fstTree.Count > 0 && (FstIsOld(ms, scTree, FstKeepPalms) || (natMesh != null && FstIsOld(ms, natMesh, false)))) oldTrees.Add(mi);
                else if (fstBush.Count > 0 && FstIsOld(ms, scBush, false)) oldBushes.Add(mi);
                else if (bshMesh != null && bshDone)
                {
                    var am = ms as ArrayMesh;
                    if (am != null && fstBush.Count > 0 && (bshMesh[0] == am || bshMesh[1] == am || bshMesh[2] == am || bshMesh[3] == am)) hedges.Add(mi);
                    else if (am != null && fstTall.Count > 0 && bshMesh.Length > 5 && bshMesh[5] == am) tufts.Add(mi);
                }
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
        }

        // ------------------------------------------------------------------ trees
        bool FstPlaceTree(Dictionary<long, List<FstG>[]> cells, Dictionary<long, List<Vector3>> grid, Vector3 p)
        {
            long ck = ScKey(p.X, p.Z, 450f);
            int[] set = FstCellSet(ck, fstTree.Count, 9, 1);
            float h1 = FstH(p, 5.3f, 301), h2 = FstH(p, 3.1f, 302), h3 = FstH(p, 7.9f, 303), h4 = FstH(p, 9.7f, 305);
            float dist = FstTrackDist(grid, p);
            int pick = set[Mathf.Min(set.Length - 1, (int)(h1 * set.Length))];
            for (int attempt = 0; attempt < 3; attempt++)
            {
                int mi = pick;
                if (attempt > 0) { if (fstNarrow.Count == 0) break; mi = fstNarrow[(int)(h3 * fstNarrow.Count + attempt) % fstNarrow.Count]; }
                FstModel m = fstTree[mi];
                float s = Mathf.Lerp(m.D.H0, m.D.H1, h2) / m.H;
                float maxHalf = dist - 2.6f, need = m.HalfW * .92f;
                if (need * s > maxHalf) s = maxHalf / need;
                if (s * m.H < 4.5f) continue;
                float w = .92f + .16f * h4;
                var bs = new Basis(Vector3.Up, Mathf.Tau * h4) * Basis.FromScale(new Vector3(s * w, s * (.94f + .14f * h1), s * w));
                FstPut(cells, fstTree.Count, ck, mi, new Transform3D(bs, new Vector3(p.X, p.Y - .1f, p.Z)), FstTint(h3, h1, .86f, 1.06f));
                return true;
            }
            return false;
        }

        IEnumerable<int> FstReplaceTrees(List<MultiMeshInstance3D> olds, Dictionary<long, List<Vector3>> grid)
        {
            var cells = new Dictionary<long, List<FstG>[]>(); int kept = 0, dropped = 0, step = 0;
            foreach (var old in olds)
            {
                if (!GodotObject.IsInstanceValid(old)) continue;
                var mm = old.Multimesh; if (mm.TransformFormat != MultiMesh.TransformFormatEnum.Transform3D) continue;
                bool sunk = embSunk.Contains(old.GetInstanceId()); int n = mm.InstanceCount;
                for (int i = 0; i < n; i++)
                {
                    Transform3D t = mm.GetInstanceTransform(i);
                    if (t.Basis.Y.LengthSquared() < .0001f) continue;
                    Vector3 p = t.Origin; if (!sunk) p.Y -= EmbDepthAt(p);
                    if (FstPlaceTree(cells, grid, p)) kept++; else dropped++;
                    if ((++step & 127) == 0) { yield return 0; if (!GodotObject.IsInstanceValid(old)) break; }
                }
            }
            foreach (var w in FstSpawnSliced(cells, fstTree, FstTreeRange, null)) yield return w;
            foreach (var w in FstDropSliced(olds)) yield return w;
            GD.Print("Forest HD: " + kept + " trees planted, " + dropped + " left out (too close to the track)");
        }

        // ------------------------------------------------------------------ shrubs and hedges
        // hMul / wMul: size factors for the wanted height and width of the shrub (it is made narrower where a track is close)
        void FstPlaceBush(Dictionary<long, List<FstG>[]> cells, Dictionary<long, List<Vector3>> grid, Vector3 p, float hMul, float wMul)
        {
            long ck = ScKey(p.X, p.Z, 450f);
            float h1 = FstH(p, 6.1f, 311), h2 = FstH(p, 4.3f, 312), h3 = FstH(p, 8.3f, 313), h4 = FstH(p, 11.3f, 314);
            int mi = Mathf.Min(fstBush.Count - 1, (int)(h1 * fstBush.Count));
            FstModel m = fstBush[mi];
            float tH = Mathf.Lerp(m.D.H0, m.D.H1, h2) * hMul, tW = Mathf.Lerp(m.D.W0, m.D.W1, h3) * wMul;
            float sy = tH / m.H, sxz = tW / (2f * m.HalfW);
            float maxHalf = FstTrackDist(grid, p) - 2.0f;
            if (tW * .45f > maxHalf) sxz = maxHalf / (m.HalfW * .9f);
            if (sxz * 2f * m.HalfW < 1.2f) return;
            var bs = new Basis(Vector3.Up, Mathf.Tau * h4) * Basis.FromScale(new Vector3(sxz, sy, sxz));
            FstPut(cells, fstBush.Count, ck, mi, new Transform3D(bs, new Vector3(p.X, p.Y - .05f, p.Z)), FstTint(h3, h1, .84f, 1.08f));
        }

        IEnumerable<int> FstReplaceBushes(List<MultiMeshInstance3D> olds, Dictionary<long, List<Vector3>> grid)
        {
            var cells = new Dictionary<long, List<FstG>[]>(); int step = 0;
            foreach (var old in olds)
            {
                if (!GodotObject.IsInstanceValid(old)) continue;
                var mm = old.Multimesh; if (mm.TransformFormat != MultiMesh.TransformFormatEnum.Transform3D) continue;
                bool sunk = embSunk.Contains(old.GetInstanceId()), isRow = scBush != null && scBush.Length > 4 && old.Multimesh.Mesh == scBush[4];
                int n = mm.InstanceCount;
                for (int i = 0; i < n; i++)
                {
                    Transform3D t = mm.GetInstanceTransform(i);
                    float s = t.Basis.Y.Length(); if (s < .01f) continue;
                    Vector3 p = t.Origin; if (!sunk) p.Y -= EmbDepthAt(p);
                    float k = Mathf.Clamp(s / 1.2f, .8f, 1.4f);
                    if (isRow)
                    {
                        Vector3 ax = t.Basis.X; ax.Y = 0f; if (ax.LengthSquared() < 1e-6f) ax = Vector3.Right; ax = ax.Normalized();
                        for (int q = -1; q <= 1; q++) FstPlaceBush(cells, grid, p + ax * (q * 2.5f * Mathf.Max(.8f, s)), k, 1.1f);
                    }
                    else FstPlaceBush(cells, grid, p, k, k);
                    if ((++step & 63) == 0) { yield return 0; if (!GodotObject.IsInstanceValid(old)) break; }
                }
            }
            foreach (var w in FstSpawnSliced(cells, fstBush, FstBushRange, null)) yield return w;
            foreach (var w in FstDropSliced(olds)) yield return w;
        }

        IEnumerable<int> FstReplaceHedges(List<MultiMeshInstance3D> olds, Dictionary<long, List<Vector3>> grid)
        {
            var cells = new Dictionary<long, List<FstG>[]>(); float[] baseH = { 1f, .8f, 1.3f, 1f }; int step = 0;
            foreach (var old in olds)
            {
                if (!GodotObject.IsInstanceValid(old)) continue;
                var mm = old.Multimesh; if (mm.TransformFormat != MultiMesh.TransformFormatEnum.Transform3D) continue;
                int kind = 0; for (int k = 0; k < 4; k++) if (bshMesh[k] == old.Multimesh.Mesh) kind = k;
                int n = mm.InstanceCount;
                for (int i = 0; i < n; i++)
                {
                    Transform3D t = mm.GetInstanceTransform(i);
                    Vector3 dz = t.Basis.Z; if (dz.LengthSquared() < .0001f) continue; dz = dz.Normalized();
                    float sy = Mathf.Clamp(t.Basis.Y.Length(), .8f, 1.3f);
                    for (int q = -1; q <= 1; q++) FstPlaceBush(cells, grid, t.Origin + dz * (q * 2.5f), baseH[kind] * sy, 1.15f);
                    if ((++step & 63) == 0) { yield return 0; if (!GodotObject.IsInstanceValid(old)) break; }
                }
            }
            foreach (var w in FstSpawnSliced(cells, fstBush, FstBushRange, null)) yield return w;
            foreach (var w in FstDropSliced(olds)) yield return w;
        }

        // wild grass tufts of MainBushes.cs become grasses of the pack
        IEnumerable<int> FstReplaceTufts(List<MultiMeshInstance3D> olds)
        {
            var cells = new Dictionary<long, List<FstG>[]>(); int step = 0;
            foreach (var old in olds)
            {
                if (!GodotObject.IsInstanceValid(old)) continue;
                var mm = old.Multimesh; if (mm.TransformFormat != MultiMesh.TransformFormatEnum.Transform3D) continue;
                int n = mm.InstanceCount;
                for (int i = 0; i < n; i++)
                {
                    Transform3D t = mm.GetInstanceTransform(i); if (t.Basis.Y.LengthSquared() < .0001f) continue;
                    Vector3 p = t.Origin; FstPutGrass(cells, fstTall, p, p, FstTallRange, 1f, 450f);
                    if ((++step & 255) == 0) { yield return 0; if (!GodotObject.IsInstanceValid(old)) break; }
                }
            }
            foreach (var w in FstSpawnSliced(cells, fstTall, FstTallRange, null)) yield return w;
            foreach (var w in FstDropSliced(olds)) yield return w;
        }

        // ------------------------------------------------------------------ grass
        void FstPutGrass(Dictionary<long, List<FstG>[]> cells, List<FstModel> models, Vector3 p, Vector3 seedP, float unused, float hMul, float cell)
        {
            long ck = ScKey(p.X, p.Z, cell);
            int[] set = FstCellSet(ck, models.Count, Mathf.Min(models.Count, models == fstTall ? 6 : 4), models == fstTall ? 2 : 3);
            float h1 = FstH(seedP, 13.7f, 321), h2 = FstH(seedP, 9.1f, 322), h3 = FstH(seedP, 5.7f, 323);
            int mi = set[Mathf.Min(set.Length - 1, (int)(h1 * set.Length))];
            FstModel m = models[mi];
            float s = Mathf.Lerp(m.D.H0, m.D.H1, h2) * hMul / m.H, w = .9f + .25f * h3;
            var bs = new Basis(Vector3.Up, Mathf.Tau * h3 * 5f) * Basis.FromScale(new Vector3(s * w, s * (.9f + .25f * h1), s * w));
            FstPut(cells, models.Count, ck, mi, new Transform3D(bs, p), FstTint(h2, h1, .80f, 1.04f));
        }

        static void FstObAdd(Dictionary<long, List<FstOb>> d, float x, float z, float r)
        {
            long k = ScKey(x, z, 30f); List<FstOb> l; if (!d.TryGetValue(k, out l)) { l = new List<FstOb>(); d[k] = l; }
            l.Add(new FstOb { X = x, Z = z, R2 = r * r });
        }

        static bool FstBlocked(Dictionary<long, List<FstOb>> d, float x, float z)
        {
            int cx = Mathf.FloorToInt(x / 30f), cz = Mathf.FloorToInt(z / 30f);
            for (int dx = -1; dx <= 1; dx++)
                for (int dz = -1; dz <= 1; dz++)
                {
                    List<FstOb> l; if (!d.TryGetValue(ScKeyI(cx + dx, cz + dz), out l)) continue;
                    foreach (var o in l) { float ex = o.X - x, ez = o.Z - z; if (ex * ex + ez * ez < o.R2) return true; }
                }
            return false;
        }

        void FstClearGrass()
        {
            foreach (var n in fstGrassNodes)
            {
                if (n == null || !GodotObject.IsInstanceValid(n)) continue;
                var g = n as GeometryInstance3D; if (g != null) ScDrop(g); else n.QueueFree();
            }
            fstGrassNodes.Clear();
        }

        void FstGrassTick()
        {
            if (sc == null || sc.Graph == null || !secDone || (fstSmall.Count == 0 && fstTall.Count == 0)) return;
            if (fstGrassGraph != null && !ReferenceEquals(fstGrassGraph, sc.Graph)) { FstClearGrass(); fstGrassBuilt = false; }
            if (fstGrassBuilt) return;
            if (!(bwlBuilt && bwlPlanted) && fstTries < 120) return;       // the yard clutter first (its stacks are kept clear)
            fstGrassBuilt = true; fstGrassGraph = sc.Graph;
            FstEnqueue(FstBuildGrass());
        }

        IEnumerable<int> FstBuildGrass()
        {
            fstGrassPart = "track grid";
            var grid = BwlTrackGrid();
            yield return 0;
            fstGrassPart = "platforms and walls";
            var obs = new Dictionary<long, List<FstOb>>();
            foreach (var f in fxPlat) FstObAdd(obs, f.X, f.Z, 9f);
            foreach (var w in bwlWallPts) FstObAdd(obs, w.X, w.Z, 8f);
            yield return 0;
            fstGrassPart = "yard stacks";
            foreach (var a in BushStacks()) FstObAdd(obs, a.X, a.Z, 7f);
            yield return 0;
            fstGrassPart = "crossings";
            foreach (var x in BushCrossings()) FstObAdd(obs, x.X, x.Z, 22f);
            yield return 0;
            fstGrassPart = "track list";
            var edges = new List<TEdge>();
            foreach (var ed in sc.Graph.Edges.Values)
                if (ed != null && !ed.Virtual && ed.Length > 14f && !(ed.Id != null && ed.Id.StartsWith("r~", System.StringComparison.Ordinal))) edges.Add(ed);
            yield return 0;
            fstGrassPart = "placing";
            var small = new Dictionary<long, List<FstG>[]>(); var tall = new Dictionary<long, List<FstG>[]>();
            var rng = new RandomNumberGenerator { Seed = 7120 };
            int nSmall = 0, nTall = 0, ys = 0;
            foreach (var e in edges)
            {
                float s = rng.RandfRange(1f, 5f);
                while (s < e.Length - 1.5f && nSmall < 24000 && nTall < 28000)
                {
                    float step = rng.RandfRange(2.4f, 6.5f);
                    Vector3 d = e.DirAt(s); d.Y = 0f;
                    if (d.LengthSquared() > 1e-6f)
                    {
                        d = d.Normalized(); Vector3 c = e.PosAt(s); c.Y = 0f; Vector3 r = Right(d);
                        float patch = ScNoise(c.X * .018f, c.Z * .018f, 17), patch2 = ScNoise(c.X * .014f + 50f, c.Z * .014f, 23);
                        // low weeds on the track bed, in random patches
                        if (fstSmall.Count > 0 && patch > .38f)
                        {
                            int cnt = patch > .6f ? 2 : 1;
                            for (int k = 0; k < cnt; k++)
                            {
                                float lat = rng.Randf() < .62f ? rng.RandfRange(-1.25f, 1.25f) : (rng.Randf() < .5f ? -1f : 1f) * rng.RandfRange(1.45f, 2.25f);
                                Vector3 p = c + r * lat + d * rng.RandfRange(-1.4f, 1.4f); p.Y = .1f;
                                if (FstBlocked(obs, p.X, p.Z)) continue;
                                FstPutGrass(small, fstSmall, p, p, 0f, .8f + .4f * patch, 200f); nSmall++;
                            }
                        }
                        // grass, flowers and reeds beside the track
                        if (fstTall.Count > 0)
                            for (int side = -1; side <= 1; side += 2)
                            {
                                if (rng.Randf() > .30f + .55f * patch2) continue;
                                float lat = rng.Randf() < .8f ? rng.RandfRange(3.0f, 7.5f) : rng.RandfRange(7.5f, 13f);
                                Vector3 p = c + r * (side * lat) + d * rng.RandfRange(-2.2f, 2.2f); p.Y = 0f;
                                if (!BwlGridClear(grid, p, 2.6f) || FstBlocked(obs, p.X, p.Z) || PfFobZone(p)) continue;
                                p.Y = -EmbDepthAt(p);
                                FstPutGrass(tall, fstTall, p, p, 0f, .75f + .6f * patch2, 200f); nTall++;
                            }
                    }
                    s += step;
                    if ((++ys & 15) == 0) yield return 0;
                }
            }
            fstGrassPart = "weed patches";
            foreach (var w in FstSpawnSliced(small, fstSmall, FstSmallRange, fstGrassNodes)) yield return w;
            fstGrassPart = "tall patches";
            foreach (var w in FstSpawnSliced(tall, fstTall, FstTallRange, fstGrassNodes)) yield return w;
            fstGrassPart = "anchors";
            try { RefreshVisibilityAnchors(); } catch (System.Exception ex) { GD.PrintErr("Forest anchors: " + ex.Message); }
            GD.Print("Forest HD grass: " + nSmall + " weeds on the track bed, " + nTall + " clumps beside the tracks");
        }
    }
}
