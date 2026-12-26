using Godot;
using System.Collections.Generic;
using System.Threading.Tasks;

namespace TNBCY
{
    // Two foot-over-bridges at Secunderabad, one near each platform end, from Platform 1 to Platform 10,
    // with stairs to all six platform blocks. They replace the short middle bridge (RTSecBuildFob), which is hidden.
    // Colours after the reference photo: blue and white striped roof, white panels, grey-blue steel.
    // Also: the platform roof edges are grey-blue instead of green, and the roof gap left by the old bridge is filled.
    // The work is done in small steps: after about 6 ms it waits for the next frame. The scene is searched once
    // (it used to be searched four times in one frame, which froze the game for most of a second).
    public partial class BushAuto
    {
        public override void _EnterTree()
        {
            var timer = new Timer { WaitTime = 1.0, Autostart = true };
            timer.Timeout += () =>
            {
                var m = GetTree()?.CurrentScene as Main;
                if (m != null) Step("Foot bridges", () => m.SecTwoFobTick());
            };
            AddChild(timer);
        }
    }

    public partial class Main
    {
        // centre of each platform block, metres across from the middle of the two main lines: 1, 2-3, 4-5, 6-7, 8-9, 10
        static readonly float[] Fob2Blocks = { -7.45f, 7.45f, 22.35f, 37.25f, 52.15f, 67.05f };
        static readonly Color Fob2Steel = new Color(.34f, .46f, .56f), Fob2Blue = new Color(.25f, .50f, .77f), Fob2White = new Color(.93f, .94f, .95f);
        bool fob2Done;
        Node3D fob2Old;
        ulong fob2T0;

        internal void SecTwoFobTick()
        {
            if (fob2Old != null && GodotObject.IsInstanceValid(fob2Old)) fob2Old.Visible = false;
            if (fob2Done || !secDone || fxVert == null) return;
            if (!sc.Graph.Edges.TryGetValue("d0", out var d0)) return;
            foreach (var st in sc.Graph.Stations)
            {
                if (st.Edge.Id != "d0" || !RTIsSec(st)) continue;
                fob2Done = true;
                Fob2Run(d0, st.Offset);
                return;
            }
        }

        async void Fob2Run(TEdge d0, float offset)
        {
            try
            {
                fob2T0 = Time.GetTicksUsec();
                if (secFobOk) Fob2FillGap();                  // first, so that the search below also finds what it adds

                // one search of the whole scene: every batch, and the old middle bridge
                var batches = new List<MultiMeshInstance3D>();
                var todo = new Stack<Node>(); todo.Push(this);
                Vector3 oldAt = secFobOk ? ToGlobal(secFobC) : Vector3.Zero;
                int seen = 0;
                while (todo.Count > 0)
                {
                    if ((++seen & 63) == 0 && !await Fob2Pause()) return;
                    Node n = todo.Pop();
                    if (!GodotObject.IsInstanceValid(n)) continue;
                    if (n is MultiMeshInstance3D mmi) batches.Add(mmi);
                    else if (secFobOk && fob2Old == null && n is MeshInstance3D om && om.MaterialOverride == fxVert
                        && om.GetParent() is Node3D op && op.GlobalPosition.DistanceTo(oldAt) < .1f) { fob2Old = op; op.Visible = false; }
                    foreach (Node ch in n.GetChildren()) todo.Push(ch);
                }

                // the two bridges: platform runs from Offset + 10 back 620 m; each is 45 m in from an end, stairs toward the middle
                float s1 = Mathf.Clamp(offset - 35f, 60f, d0.Length - 60f), s2 = Mathf.Clamp(offset - 565f, 60f, d0.Length - 60f);
                var hide = new HashSet<Vector3I>();
                Fob2Clear(d0, s1, 1f, hide);
                Fob2Clear(d0, s2, -1f, hide);

                // the green strips along the platform roofs are the shed valances (shdVal): give their MultiMesh the grey-blue
                var roof = new HashSet<Vector3I>();
                foreach (var t in shdVal) roof.Add(Fob2Key(t.Origin));
                Material steel = roof.Count > 0 ? Mat(Fob2Steel) : null;

                foreach (var mi in batches)
                {
                    if (!await Fob2Pause()) return;
                    if (!GodotObject.IsInstanceValid(mi) || mi.Multimesh == null) continue;
                    if (steel != null && mi.Multimesh.InstanceCount > 0 && roof.Contains(Fob2Key(mi.Multimesh.GetInstanceTransform(0).Origin)))
                        mi.MaterialOverride = steel;
                    if (hide.Count > 0) Fob2HideIn(mi.Multimesh, hide);
                }

                if (!await Fob2Pause()) return;
                Fob2Build(d0, s1, 1f);
                await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
                if (!GodotObject.IsInstanceValid(this) || !IsInsideTree()) return;
                Fob2Build(d0, s2, -1f);
                await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
                if (!GodotObject.IsInstanceValid(this) || !IsInsideTree()) return;
                RefreshVisibilityAnchors();
            }
            catch (System.Exception ex) { GD.PrintErr("Foot bridges: " + ex.Message); }
        }

        // waits for the next frame when this one has had enough work; false = the drive was left, so stop
        async Task<bool> Fob2Pause()
        {
            if (Time.GetTicksUsec() - fob2T0 < 6000) return true;
            await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
            if (!GodotObject.IsInstanceValid(this) || !IsInsideTree()) return false;
            fob2T0 = Time.GetTicksUsec();
            return true;
        }

        // Copies the roof, columns, lights and benches from 30 m back into the space that was left for the old bridge.
        void Fob2FillGap()
        {
            var sheet = new ShaderMaterial { Shader = new Shader { Code = ShdShader } };
            var lamp = new StandardMaterial3D { AlbedoColor = new Color(.96f, .96f, .92f), EmissionEnabled = true, Emission = new Color(1f, .96f, .82f), EmissionEnergyMultiplier = 1.2f };
            Material red = Mat(new Color(.62f, .20f, .16f));
            var sets = new (List<Transform3D> list, Material mat)[] { (shdSlab, sheet), (shdVal, Mat(Fob2Steel)), (secCol, Mat(new Color(.25f, .27f, .30f))),
                (secLight, lamp), (secSeat, red), (secBack, red), (secLeg, Mat(new Color(.22f, .24f, .27f))) };
            foreach (var set in sets)
            {
                var add = new List<Transform3D>();
                foreach (var t in set.list)
                {
                    float a = (t.Origin - secFobC).Dot(secFobD);
                    if (a < -34.5f || a >= -4.5f) continue;
                    Vector3 to = t.Origin + secFobD * 30f;
                    if (!set.list.Exists(o => o.Origin.DistanceTo(to) < 4f && Mathf.Abs((o.Origin - to).Dot(Right(secFobD))) < .5f))
                        add.Add(new Transform3D(t.Basis, to));
                }
                FillMM(add, set.mat);
            }
        }

        // Adds to "hide" the shed roof, columns, lights and benches where the stairs of the bridge at s come down.
        void Fob2Clear(TEdge e, float s, float g, HashSet<Vector3I> hide)
        {
            Vector3 d = e.DirAt(s), c = e.PosAt(s) + Right(d) * 2.25f;
            foreach (var list in new[] { shdSlab, shdVal, secRoof, secBeam, secCol, secLight, secSeat, secBack, secLeg })
                foreach (var t in list)
                {
                    Vector3 v = t.Origin - c;
                    float a = v.Dot(-d) * g, x = v.Dot(Right(d));
                    if (a < -6f || a > 18f || t.Origin.Y < 1.5f) continue;
                    foreach (var xc in Fob2Blocks)
                        if (Mathf.Abs(x - xc) < 3.6f) { hide.Add(Fob2Key(t.Origin)); break; }
                }
        }

        static Vector3I Fob2Key(Vector3 p) => new Vector3I(Mathf.RoundToInt(p.X * 20f), Mathf.RoundToInt(p.Y * 20f), Mathf.RoundToInt(p.Z * 20f));

        static void Fob2HideIn(MultiMesh mm, HashSet<Vector3I> hide)
        {
            for (int i = 0; i < mm.InstanceCount; i++)
            {
                var t = mm.GetInstanceTransform(i);
                if (hide.Contains(Fob2Key(t.Origin)))
                    mm.SetInstanceTransform(i, new Transform3D(Basis.FromScale(Vector3.One * .001f), new Vector3(t.Origin.X, -20f, t.Origin.Z)));
            }
        }

        // whole-tree version, used by the platform repaint (MainPlatformPaint.cs)
        void Fob2Hide(Node n, HashSet<Vector3I> hide)
        {
            if (n is MultiMeshInstance3D mi && mi.Multimesh != null) Fob2HideIn(mi.Multimesh, hide);
            foreach (Node ch in n.GetChildren()) Fob2Hide(ch, hide);
        }

        // Local frame: x = across the tracks, y up, +z = backwards along the down line. g = side the stairs go down to.
        void Fob2Build(TEdge e, float s, float g)
        {
            Vector3 d = e.DirAt(s), c = e.PosAt(s) + Right(d) * 2.25f;
            var mesh = BuildMesh(st =>
            {
                Color deck = new Color(.66f, .65f, .61f), tread = new Color(.60f, .60f, .57f), steel = Fob2Steel;
                const float yD = 8.0f, yT = 8.2f, xA = -9f, xB = 68.7f, gz = 1.45f, hgt = 1.9f, bay = 1.5f;
                float mid = (xA + xB) * .5f, span = xB - xA;
                AddBoxC(st, new Vector3(mid, yD + .1f, 0f), new Vector3(span, .2f, 3.0f), deck);
                for (int sd = -1; sd <= 1; sd += 2)
                {
                    float z = sd * gz;
                    AddBoxC(st, new Vector3(mid, yD - .05f, z), new Vector3(span, .65f, .16f), steel);       // deep side girder
                    AddBoxC(st, new Vector3(mid, yT + .55f, z), new Vector3(span, .55f, .06f), Fob2White);   // white panels
                    RTBar(st, new Vector3(xA, yT + 1.2f, z), new Vector3(xB, yT + 1.2f, z), .06f, steel);
                    RTBar(st, new Vector3(xA, yT + hgt, z), new Vector3(xB, yT + hgt, z), .14f, steel);
                    for (float x = xA; x <= xB; x += bay)
                        RTBar(st, new Vector3(x, yT, z), new Vector3(x, yT + hgt, z), .09f, steel);
                }
                int stripe = 0;
                for (float x = xA; x < xB; x += bay, stripe++)                                               // arched striped roof
                {
                    Color col = (stripe & 1) == 0 ? Fob2Blue : Fob2White;
                    float w = Mathf.Min(bay, xB - x), xm = x + w * .5f;
                    AddBoxC(st, new Vector3(xm, yT + 2.35f, 0f), new Vector3(w, .08f, 1.6f), col);
                    for (int sd = -1; sd <= 1; sd += 2)
                    {
                        AddBoxC(st, new Vector3(xm, yT + 2.22f, sd * 1.25f), new Vector3(w, .08f, .9f), col);
                        AddBoxC(st, new Vector3(xm, yT + 2.02f, sd * 1.85f), new Vector3(w, .08f, .35f), col);
                    }
                }
                const int N = 42; float rise = (yT - SecTop) / N, run = .30f, z0 = g * 2.0f;
                foreach (var xc in Fob2Blocks)
                {
                    for (int cx = -1; cx <= 1; cx += 2)
                        for (int sd = -1; sd <= 1; sd += 2)
                            AddBoxC(st, new Vector3(xc + cx * 1.25f, (SecTop + yD) * .5f, sd * 1.3f), new Vector3(.3f, yD - SecTop, .3f), steel);
                    AddBoxC(st, new Vector3(xc, yT - .1f, z0 - g * .25f), new Vector3(2.0f, .2f, .5f), deck);          // landing
                    for (int k = 0; k < N; k++)
                        AddBoxC(st, new Vector3(xc, yT - (k + 1) * rise - .03f, z0 + g * (k + .5f) * run), new Vector3(2.0f, .06f, run), tread);
                    float zE = z0 + g * N * run;
                    for (int sg = -1; sg <= 1; sg += 2)
                    {
                        float x = xc + sg * .98f;
                        RTBar(st, new Vector3(x, yT - .12f, z0), new Vector3(x, SecTop + .04f, zE), .2f, steel);
                        RTBar(st, new Vector3(x, yT + .95f, z0), new Vector3(x, SecTop + .95f, zE), .06f, steel);
                        RTBar(st, new Vector3(x, yT + .50f, z0), new Vector3(x, SecTop + .50f, zE), .04f, steel);
                        for (int k = 0; k <= N; k += 6)
                        {
                            float zz = z0 + g * k * run, yy = yT - k * rise;
                            RTBar(st, new Vector3(x, yy, zz), new Vector3(x, yy + 2.4f, zz), .06f, steel);              // baluster and roof post
                        }
                    }
                    for (int k = 0; k < N; k += 3)                                                                    // striped stair roof
                    {
                        float zz = z0 + g * (k + 1.5f) * run, yy = yT - (k + 1.5f) * rise + 2.45f;
                        AddBoxC(st, new Vector3(xc, yy, zz), new Vector3(2.4f, .08f, 3f * run), (k / 3 & 1) == 0 ? Fob2Blue : Fob2White);
                    }
                    for (int k = 14; k < N; k += 14)
                    {
                        float zz = z0 + g * k * run, yy = yT - k * rise - .15f;
                        AddBoxC(st, new Vector3(xc, (SecTop + yy) * .5f, zz), new Vector3(1.9f, yy - SecTop, .15f), steel);
                    }
                }
            });
            var root = FxRoot(Basis.LookingAt(d, Vector3.Up), c);
            var mi = new MeshInstance3D { Mesh = mesh, MaterialOverride = fxVert }; root.AddChild(mi); Far(mi, 900f);
            Far(FxText(root, "FOOT OVER BRIDGE", new Vector3(30f, 8.75f, 1.52f), .45f, Fob2Steel), 160f);
        }
    }
}
