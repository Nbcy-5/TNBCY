using Godot;
using System.Collections.Generic;
using System.Threading.Tasks;

namespace TNBCY
{
    // Platform edges and water pipes, after the Rajahmundry photo.
    //  - The stacked coping / red line / tactile / paving layers flickered. They are hidden and replaced by strips that lie
    //    side by side (never on top of each other): white lip, red tiles, yellow studded band, grey paving, red wall below.
    //    The tile and stud patterns fade out with distance, so they do not shimmer.
    //  - The small black water pipe is replaced by blue and white posts, a blue pipe on top and a hose at every post.
    // The repaint is done in small steps: after about 6 ms of work it waits for the next frame, so it causes no long freeze.
    public partial class BushAuto
    {
        public override void _Notification(int what)
        {
            if (what != NotificationReady) return;
            var timer = new Timer { WaitTime = 1.0, Autostart = true };
            timer.Timeout += () =>
            {
                var m = GetTree()?.CurrentScene as Main;
                if (m != null) Step("Platform paint", () => m.PntTick());
            };
            AddChild(timer);
        }
    }

    public partial class Main
    {
        const string PntShader = @"
shader_type spatial;
render_mode diffuse_lambert, specular_disabled, cull_disabled;
varying vec3 wp;
void vertex() { wp = (MODEL_MATRIX * vec4(VERTEX, 1.0)).xyz; }
void fragment() {
    vec3 c = COLOR.rgb;
    float px = max(fwidth(wp.x), fwidth(wp.z));
    if (COLOR.a < 0.9) {
        bool studs = COLOR.a < 0.5;
        float size = studs ? 0.12 : 0.45;
        float detail = 1.0 - smoothstep(size * 0.08, size * 0.3, px);
        vec2 f = fract(wp.xz / size);
        if (studs) {
            float dome = 1.0 - smoothstep(0.26, 0.36, length(f - 0.5));
            c *= mix(1.0, mix(0.78, 1.12, dome), detail);
        } else {
            float line = min(step(f.x, 0.04) + step(f.y, 0.04), 1.0);
            c *= 1.0 - 0.25 * line * detail;
        }
    }
    ALBEDO = c;
    ROUGHNESS = 0.9;
}";

        bool pntDone;
        ulong pntT0;

        internal void PntTick()
        {
            if (pntDone || !secDone) return;
            pntDone = true;
            PntRun();
        }

        async void PntRun()
        {
            try
            {
                pntT0 = Time.GetTicksUsec();
                FxInit();
                if (!await PntEdges()) return;
                if (!await PntPipes()) return;
                if (!await PntPause()) return;
                RefreshVisibilityAnchors();
            }
            catch (System.Exception ex) { GD.PrintErr("Platform paint: " + ex.Message); }
        }

        // waits for the next frame when this one has had enough work; false = the drive was left, so stop
        async Task<bool> PntPause()
        {
            if (Time.GetTicksUsec() - pntT0 < 6000) return true;
            await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
            if (!GodotObject.IsInstanceValid(this) || !IsInsideTree()) return false;
            pntT0 = Time.GetTicksUsec();
            return true;
        }

        // A box between two sideways offsets (x0..x1) and two heights, in the frame of q at o.
        static void PntBox(SurfaceTool st, Basis q, Vector3 o, float x0, float x1, float y0, float y1, float len, Color col)
        {
            Vector3 P(int i) => o + q.X * ((i & 1) == 0 ? x0 : x1) + q.Y * ((i & 2) == 0 ? y0 : y1) + q.Z * ((i & 4) == 0 ? -len * .5f : len * .5f);
            st.SetColor(col);
            void F(int a, int b, int c, int d, Vector3 n) => Quad(st, P(a), P(b), P(c), P(d), n, Vector2.Zero, Vector2.Right, Vector2.One, Vector2.Down);
            F(2, 3, 7, 6, q.Y); F(0, 1, 5, 4, -q.Y); F(1, 3, 7, 5, q.X); F(0, 2, 6, 4, -q.X); F(4, 5, 7, 6, q.Z); F(0, 1, 3, 2, -q.Z);
        }

        async Task<bool> PntEdges()
        {
            var chunks = new Dictionary<int, SurfaceTool>();
            SurfaceTool At(Vector3 p)
            {
                int key = Mathf.FloorToInt(p.Z / 200f) * 1000 + Mathf.FloorToInt(p.X / 200f);
                if (!chunks.TryGetValue(key, out var st)) { st = new SurfaceTool(); st.Begin(Mesh.PrimitiveType.Triangles); chunks[key] = st; }
                return st;
            }
            Color white = new Color(.86f, .85f, .80f), red = new Color(.68f, .22f, .13f, .7f), wall = new Color(.56f, .14f, .09f),
                  yellow = new Color(.92f, .70f, .09f, .3f), grey = new Color(.43f, .44f, .42f, .7f);

            // secRed[i] and secTac[i] belong to the same edge: the tactile strip shows which way is into the platform
            int n = Mathf.Min(secRed.Count, secTac.Count);
            for (int i = 0; i < n; i++)
            {
                if (!await PntPause()) return false;
                var t = secRed[i];
                Basis q = t.Basis.Orthonormalized(); float len = t.Basis.Z.Length();
                float inward = (secTac[i].Origin - t.Origin).Dot(q.X) > 0f ? 1f : -1f;
                Basis f = new Basis(q.X * inward, q.Y, q.Z);                        // local x runs from the edge into the platform
                float lift = q.Y.Y > .9999f ? .035f : .02f;                          // platform, or end ramp
                Vector3 o = t.Origin - q.Y * lift - f.X * .06f;                      // on the edge, level with the paving
                var st = At(o);
                PntBox(st, f, o, -.05f, .10f, -.16f, 0f, len, white);
                PntBox(st, f, o, .10f, .80f, -.06f, 0f, len, red);
                PntBox(st, f, o, .80f, 1.20f, -.06f, 0f, len, yellow);
                PntBox(st, f, o, -.04f, 0f, -1.0f, -.16f, len, wall);
            }
            // grey paving, cut back where an edge strip now lies
            for (int k = 0; k < secTopL.Count; k++)
            {
                if (!await PntPause()) return false;
                var t = secTopL[k];
                Basis q = t.Basis.Orthonormalized(); float w = t.Basis.X.Length(), len = t.Basis.Z.Length();
                float lift = q.Y.Y > .9999f ? .055f : .04f, x0 = -w * .5f, x1 = w * .5f;
                for (int side = -1; side <= 1; side += 2)
                {
                    Vector3 want = t.Origin + q.Y * lift + q.X * (side * (w * .5f + .34f));
                    if (!secRed.Exists(r => r.Origin.DistanceSquaredTo(want) < .01f)) continue;
                    if (side < 0) x0 += .8f; else x1 -= .8f;                         // paving began 0.4 m in, the strips reach 1.2 m
                }
                if (x1 - x0 > .05f) PntBox(At(t.Origin), q, t.Origin, x0, x1, -.04f, .02f, len, grey);
            }

            // the new strips are added first and the old layers hidden straight after, so no platform is ever left bare
            var mat = new ShaderMaterial { Shader = new Shader { Code = PntShader } };
            foreach (var st in chunks.Values)
            {
                if (!await PntPause()) return false;
                var mi = new MeshInstance3D { Mesh = st.Commit(), MaterialOverride = mat }; AddChild(mi); Far(mi, 2000f);
            }
            if (!await PntPause()) return false;
            var keys = new HashSet<Vector3I>();
            foreach (var list in new[] { secTopL, secCop, secRed, secTac })
                foreach (var t in list) keys.Add(Fob2Key(t.Origin));
            if (keys.Count > 0) Fob2Hide(this, keys);
            return true;
        }

        // Same stations and line as BuildWaterPipes (MainWorld.cs): between the two main lines.
        async Task<bool> PntPipes()
        {
            Color blue = new Color(.10f, .36f, .68f), white = new Color(.90f, .91f, .90f), hose = new Color(.10f, .14f, .28f);
            var oldKeys = new HashSet<Vector3I>();
            bool any = false;
            foreach (var stn in new List<TStation>(sc.Graph.Stations))
            {
                if (stn.Edge.Id.Length == 0 || stn.Edge.Id[0] != 'd') continue;
                if (!(stn.Name.StartsWith("Sec") || stn.Name.StartsWith("Char") || stn.Name.StartsWith("Ghat"))) continue;
                any = true;
                var e = stn.Edge; float lo = Mathf.Max(0f, stn.Offset - 620f), hi = Mathf.Min(e.Length, stn.Offset + 10f);
                Vector3 G(float t) => e.PosAt(t) + Right(e.DirAt(t)) * 2.25f;

                int cnt = Mathf.Max(2, Mathf.CeilToInt((hi - lo) / 2f));             // the old posts, taps and drips, to hide them
                for (int i = 0; i <= cnt; i++)
                {
                    Vector3 g = G(lo + (hi - lo) * i / cnt);
                    if (i % 3 == 0) foreach (float y in new[] { .225f, .725f, 1.01f }) oldKeys.Add(Fob2Key(g + Vector3.Up * y));
                    if (i % 12 == 4) foreach (float y in new[] { .96f, .45f }) oldKeys.Add(Fob2Key(g + Vector3.Up * y));
                }

                for (float c0 = lo; c0 < hi - 1f; c0 += 99f)
                {
                    if (!await PntPause()) return false;
                    float c1 = Mathf.Min(c0 + 99f, hi);
                    var frame = new SurfaceTool(); frame.Begin(Mesh.PrimitiveType.Triangles);
                    var fine = new SurfaceTool(); fine.Begin(Mesh.PrimitiveType.Triangles);
                    var top = new List<Vector3>();
                    for (float t = c0; t < c1; t += 3f) top.Add(G(t) + Vector3.Up * 1.52f);
                    top.Add(G(c1) + Vector3.Up * 1.52f);
                    frame.SetColor(blue); Tube(frame, top, .07f, 8);
                    for (float t = c0; t < c1; t += 3f)
                    {
                        Vector3 g = G(t), d = e.DirAt(t), r = Right(d);
                        AddBoxC(frame, g + Vector3.Up * .24f, new Vector3(.15f, .48f, .15f), white);
                        AddBoxC(frame, g + Vector3.Up * .70f, new Vector3(.15f, .44f, .15f), blue);
                        AddBoxC(frame, g + Vector3.Up * 1.11f, new Vector3(.15f, .38f, .15f), white);
                        AddBoxC(frame, g + Vector3.Up * 1.41f, new Vector3(.15f, .22f, .15f), blue);
                        AddBoxC(fine, g + d * .14f + Vector3.Up * 1.43f, new Vector3(.08f, .12f, .08f), white);
                        Vector3 a = g + d * .14f + r * .1f;
                        fine.SetColor(hose);
                        Tube(fine, new List<Vector3> { a + Vector3.Up * 1.45f, a + d * .06f + Vector3.Up * 1.0f, a + d * .10f + Vector3.Up * .55f,
                            a + d * .22f + Vector3.Up * .24f, a + d * .42f + Vector3.Up * .20f, a + d * .55f + Vector3.Up * .42f }, .028f, 6);
                    }
                    var m1 = new MeshInstance3D { Mesh = frame.Commit(), MaterialOverride = fxVert }; AddChild(m1); Far(m1, 900f);
                    var m2 = new MeshInstance3D { Mesh = fine.Commit(), MaterialOverride = fxVert }; AddChild(m2); Far(m2, 150f);
                }
            }
            if (!any) return true;
            if (!await PntPause()) return false;
            if (oldKeys.Count > 0) Fob2Hide(this, oldKeys);
            return await PntHideOldTube();
        }

        // hides the old black pipe: looks through every object, a few at a time
        async Task<bool> PntHideOldTube()
        {
            var todo = new Stack<Node>(); todo.Push(this);
            var old = new Color(.08f, .09f, .12f);
            int seen = 0;
            while (todo.Count > 0)
            {
                if ((++seen & 63) == 0 && !await PntPause()) return false;
                Node n = todo.Pop();
                if (!GodotObject.IsInstanceValid(n)) continue;
                if (n is MeshInstance3D mi && mi.MaterialOverride is StandardMaterial3D s && s.AlbedoColor.IsEqualApprox(old)) mi.Visible = false;
                foreach (Node ch in n.GetChildren()) todo.Push(ch);
            }
            return true;
        }
    }
}
