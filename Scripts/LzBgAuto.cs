using Godot;
using System.Collections.Generic;
using System.Threading.Tasks;

namespace TNBCY
{
    // Autoload: ten times a second it lets Main prepare the rail / ballast pieces that are coming up.
    public partial class LzBgAuto : Node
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
                if (m != null) m.LzBgTick();
            }
            catch (System.Exception ex) { GD.PrintErr("LzBgAuto: " + ex.Message); }
        }
    }

    // Background track: the geometry of the lazy rail / ballast pieces (MainTrackLazy.cs) is worked out on a worker thread before the
    // piece is needed. The meshes and nodes are still made on the main thread, inside the same LzBuild call, so piece tracking,
    // freeing, distances and the look are unchanged. If a piece is needed before its data is ready (start of a drive), it is
    // worked out on the spot, as before.
    // Switch off: set LzBgEnabled to false.
    public partial class Main
    {
        static readonly bool LzBgEnabled = true;
        const float LzBgAhead = 400f;          // start preparing this far before the build distance
        const int LzBgMaxRunning = 2;

        sealed class LzBgData { public Godot.Collections.Array Bed, Rail, Tread, Far; }
        sealed class LzBgSpec
        {
            public TEdge E; public List<float> S; public int I0, I1; public float UvOff;
            public LzPiece Piece; public Task<LzBgData> Job;
        }
        readonly List<LzBgSpec> lzBgSpecs = new List<LzBgSpec>();
        bool lzBgAdopted;

        public void LzBgTick()
        {
            if (!LzBgEnabled || !lzReady || cam == null || sc == null) return;
            if (!lzBgAdopted) { lzBgAdopted = true; LzBgAdopt(); }
            Vector3 c = cam.GlobalPosition;
            int running = 0;
            foreach (var s in lzBgSpecs) if (s.Job != null && !s.Job.IsCompleted) running++;
            LzBgSpec next = null; float nextD = 1e9f;
            foreach (var s in lzBgSpecs)
            {
                float d = StrmDist(c, s.Piece.Ctr), inD = LzInDist(s.Piece);
                if (s.Job != null)
                {
                    if (s.Job.IsCompleted && (s.Piece.Nodes != null || d > inD + 2f * LzBgAhead)) s.Job = null;      // not needed any more
                }
                else if (s.Piece.Nodes == null && d < inD + LzBgAhead && d < nextD) { next = s; nextD = d; }
            }
            if (next != null && running < LzBgMaxRunning) { var n = next; n.Job = Task.Run(() => LzBgCompute(n)); }
        }

        // Takes over the rail / ballast pieces: the same pieces as RTRibbonsLazy made, with a new Make step.
        void LzBgAdopt()
        {
            lzBgSpecs.Clear();
            var byCentre = new Dictionary<Vector3, LzPiece>();
            foreach (var j in lzPieces)
                if (j.Make != null && j.Make.Method.Name.Contains("RTRibbonsLazy")) byCentre[j.Ctr] = j;
            foreach (var e in sc.Graph.Edges.Values)
            {
                var ss = new List<float> { 0f }; float s = 0f;
                while (s < e.Length - .01f)
                {
                    float k = Curv(e, s); s = Mathf.Min(e.Length, s + Mathf.Clamp(.126f / Mathf.Sqrt(k + 1e-6f), 3f, 25f)); ss.Add(s);
                }
                float uvOff = RTUvBase(e);
                int i0 = 0;
                while (i0 < ss.Count - 1)
                {
                    int i1 = i0 + 1; while (i1 < ss.Count - 1 && ss[i1] - ss[i0] < 150f) i1++;
                    LzPiece piece;
                    var ctr = e.PosAt((ss[i0] + ss[i1]) * .5f);
                    if (byCentre.TryGetValue(ctr, out piece))
                    {
                        byCentre.Remove(ctr);
                        var spec = new LzBgSpec { E = e, S = ss, I0 = i0, I1 = i1, UvOff = uvOff, Piece = piece };
                        lzBgSpecs.Add(spec);
                        piece.Make = () => LzBgMake(spec);
                    }
                    i0 = i1;
                }
            }
            GD.Print("Background track: " + lzBgSpecs.Count + " rail / ballast pieces");
        }

        // Main thread, called by LzBuild.
        void LzBgMake(LzBgSpec spec)
        {
            var job = spec.Job; spec.Job = null;
            LzBgData d = job != null && job.IsCompletedSuccessfully ? job.Result : LzBgCompute(spec);
            var mb = new MeshInstance3D { Mesh = LzBgMesh(d.Bed), MaterialOverride = matGravel }; AddChild(mb); Far(mb, 2600f);
            var mr = new MeshInstance3D { Mesh = LzBgMesh(d.Rail), MaterialOverride = matRail }; AddChild(mr); Lod(mr, 0f, 140f);
            RTAddTread(LzBgMesh(d.Tread));
            for (int t = 0; t < FarRailHalf.Length; t++)
            {
                var wm = LzBgWiden(d.Far, FarRailHalf[t] / .10f); if (wm == null) break;
                var node = new MeshInstance3D { Mesh = wm, MaterialOverride = rtFarRail };
                AddChild(node); Lod(node, FarRailEdges[t], FarRailEdges[t + 1]);
            }
        }

        // The same widening as FarWiden (MainFarFix.cs), but from the numbers already in memory, so no mesh is read back from the graphics engine.
        static ArrayMesh LzBgWiden(Godot.Collections.Array src, float f)
        {
            if (src == null) return null;
            if (src[(int)Mesh.ArrayType.Index].VariantType != Variant.Type.Nil) return null;
            var v = src[(int)Mesh.ArrayType.Vertex].AsVector3Array();       // a copy: the source stays as it is
            if (v == null || v.Length < 6 || v.Length % 6 != 0) return null;
            float g = (f - 1f) * .5f;
            for (int q = 0; q + 5 < v.Length; q += 6)
            {
                Vector3 a0 = v[q], b0 = v[q + 1], b1 = v[q + 2], a1 = v[q + 5];
                Vector3 s0 = (b0 - a0) * g, s1 = (b1 - a1) * g;
                v[q] = a0 - s0; v[q + 3] = a0 - s0; v[q + 1] = b0 + s0;
                v[q + 2] = b1 + s1; v[q + 4] = b1 + s1; v[q + 5] = a1 - s1;
            }
            var arrays = src.Duplicate();
            arrays[(int)Mesh.ArrayType.Vertex] = v;
            return LzBgMesh(arrays);
        }

        static ArrayMesh LzBgMesh(Godot.Collections.Array arrays)
        {
            var m = new ArrayMesh();
            if (arrays != null) m.AddSurfaceFromArrays(Mesh.PrimitiveType.Triangles, arrays);
            return m;
        }

        // Worker thread (or main thread as the fallback): numbers only, no nodes and no meshes.
        // The same geometry as RTRibbonPiece (MainTrackLazy.cs). A change to the track shape must be made in both places.
        LzBgData LzBgCompute(LzBgSpec spec)
        {
            TEdge e = spec.E; var ss = spec.S; float uvOff = spec.UvOff;
            var bed = new SurfaceTool(); bed.Begin(Mesh.PrimitiveType.Triangles);
            var rail = new SurfaceTool(); rail.Begin(Mesh.PrimitiveType.Triangles);
            var tread = new SurfaceTool(); tread.Begin(Mesh.PrimitiveType.Triangles);
            var far1 = new SurfaceTool(); far1.Begin(Mesh.PrimitiveType.Triangles);
            bool anyRail = false;
            for (int i = spec.I0; i < spec.I1; i++)
            {
                float sa = ss[i], sb = ss[i + 1];
                Vector3 p0 = e.PosAt(sa), p1 = e.PosAt(sb), r0 = Right(e.DirAt(sa)), r1 = Right(e.DirAt(sb)), up = Vector3.Up;
                const float tw = 1.72f, bw = 2.15f, h = RTBallastCrown, dp = -.18f;
                Vector3 nl = (-r0 * h + up * (bw - tw)).Normalized(), nr = (r0 * h + up * (bw - tw)).Normalized();
                float ua = (sa + uvOff) * .5f, ub = (sb + uvOff) * .5f;
                Color cToe = new Color(.50f, .44f, .37f), cShl = new Color(.80f, .75f, .68f), cOut = new Color(.95f, .93f, .90f), cGrs = new Color(.46f, .43f, .40f), cMid = new Color(.68f, .65f, .60f);
                RTBand(bed, p0 - r0 * (bw + .25f) + up * dp, p0 - r0 * bw, p1 - r1 * (bw + .25f) + up * dp, p1 - r1 * bw, nl, -(bw + .25f) * .5f, -bw * .5f, ua, ub, cToe, cToe);
                RTBand(bed, p0 - r0 * bw, p0 - r0 * tw + up * h, p1 - r1 * bw, p1 - r1 * tw + up * h, nl, -bw * .5f, -tw * .5f, ua, ub, cToe, cShl);
                float[] la = { -tw, -1.30f, -RailG, -.45f, .45f, RailG, 1.30f, tw };
                float[] lh = { h, h, h, h - RTBallastDip, h - RTBallastDip, h, h, h };
                Color[] lc = { cShl, cOut, cGrs, cMid, cMid, cGrs, cOut, cShl };
                for (int bi = 0; bi < la.Length - 1; bi++)
                    RTBand(bed, p0 + r0 * la[bi] + up * lh[bi], p0 + r0 * la[bi + 1] + up * lh[bi + 1], p1 + r1 * la[bi] + up * lh[bi], p1 + r1 * la[bi + 1] + up * lh[bi + 1], up, la[bi] * .5f, la[bi + 1] * .5f, ua, ub, lc[bi], lc[bi + 1]);
                RTBand(bed, p0 + r0 * tw + up * h, p0 + r0 * bw, p1 + r1 * tw + up * h, p1 + r1 * bw, nr, tw * .5f, bw * .5f, ua, ub, cShl, cToe);
                RTBand(bed, p0 + r0 * bw, p0 + r0 * (bw + .25f) + up * dp, p1 + r1 * bw, p1 + r1 * (bw + .25f) + up * dp, nr, bw * .5f, (bw + .25f) * .5f, ua, ub, cToe, cToe);
                for (int side = -1; side <= 1; side += 2)
                {
                    if (e.Turnout && ((e.SkipStart > 0f && sb <= TongueLen && side == e.InnerStart) || (e.SkipEnd > 0f && sa >= e.Length - TongueLen && side == e.InnerEnd))) continue;
                    RTRailExtrude(rail, tread, p0, p1, r0, r1, side * RailG, -side);
                    RTFarStrip(far1, p0, p1, r0, r1, side * RailG, .10f);
                    anyRail = true;
                }
            }
            bed.GenerateTangents();
            var data = new LzBgData { Bed = bed.CommitToArrays() };
            if (anyRail) { data.Rail = rail.CommitToArrays(); data.Tread = tread.CommitToArrays(); data.Far = far1.CommitToArrays(); }
            return data;
        }
    }
}
