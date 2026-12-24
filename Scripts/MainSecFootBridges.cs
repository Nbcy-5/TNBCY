using Godot;
using System.Collections.Generic;

namespace TNBCY
{
    // Two foot-over-bridges at Secunderabad, one near each platform end, from Platform 1 to Platform 10,
    // with stairs to all six platform blocks. They replace the short middle bridge (RTSecBuildFob), which is hidden.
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
        bool fob2Done;
        Node3D fob2Old;

        internal void SecTwoFobTick()
        {
            if (fob2Old != null && GodotObject.IsInstanceValid(fob2Old)) fob2Old.Visible = false;
            if (fob2Done || !secDone || fxVert == null) return;
            if (!sc.Graph.Edges.TryGetValue("d0", out var d0)) return;
            foreach (var st in sc.Graph.Stations)
            {
                if (st.Edge.Id != "d0" || !RTIsSec(st)) continue;
                fob2Done = true;
                if (secFobOk) fob2Old = Fob2FindOld(this);
                if (fob2Old != null) fob2Old.Visible = false;
                // platform runs from Offset + 10 back 620 m; each bridge is 45 m in from an end, stairs toward the middle
                Fob2Build(d0, Mathf.Clamp(st.Offset - 35f, 60f, d0.Length - 60f), 1f);
                Fob2Build(d0, Mathf.Clamp(st.Offset - 565f, 60f, d0.Length - 60f), -1f);
                RefreshVisibilityAnchors();
                return;
            }
        }

        Node3D Fob2FindOld(Node n)
        {
            foreach (Node ch in n.GetChildren())
            {
                if (ch is MeshInstance3D mi && mi.MaterialOverride == fxVert && mi.GetParent() is Node3D p && p.GlobalPosition.DistanceTo(ToGlobal(secFobC)) < .1f) return p;
                var found = Fob2FindOld(ch);
                if (found != null) return found;
            }
            return null;
        }

        // Removes shed roof, columns, lights, benches and number boards' backing where the new stairs come down.
        void Fob2Clear(Vector3 c, Vector3 d, float g)
        {
            var hide = new HashSet<Vector3I>();
            foreach (var list in new[] { shdSlab, shdVal, secRoof, secBeam, secCol, secLight, secSeat, secBack, secLeg })
                foreach (var t in list)
                {
                    Vector3 v = t.Origin - c;
                    float a = v.Dot(-d) * g, x = v.Dot(Right(d));
                    if (a < -6f || a > 18f || t.Origin.Y < 1.5f) continue;
                    foreach (var xc in Fob2Blocks)
                        if (Mathf.Abs(x - xc) < 3.6f) { hide.Add(Fob2Key(t.Origin)); break; }
                }
            if (hide.Count > 0) Fob2Hide(this, hide);
        }

        static Vector3I Fob2Key(Vector3 p) => new Vector3I(Mathf.RoundToInt(p.X * 20f), Mathf.RoundToInt(p.Y * 20f), Mathf.RoundToInt(p.Z * 20f));

        void Fob2Hide(Node n, HashSet<Vector3I> hide)
        {
            if (n is MultiMeshInstance3D mi && mi.Multimesh != null)
            {
                var mm = mi.Multimesh;
                for (int i = 0; i < mm.InstanceCount; i++)
                {
                    var t = mm.GetInstanceTransform(i);
                    if (hide.Contains(Fob2Key(t.Origin)))
                        mm.SetInstanceTransform(i, new Transform3D(Basis.FromScale(Vector3.One * .001f), new Vector3(t.Origin.X, -20f, t.Origin.Z)));
                }
            }
            foreach (Node ch in n.GetChildren()) Fob2Hide(ch, hide);
        }

        // Local frame: x = across the tracks, y up, +z = backwards along the down line. g = side the stairs go down to.
        void Fob2Build(TEdge e, float s, float g)
        {
            Vector3 d = e.DirAt(s), c = e.PosAt(s) + Right(d) * 2.25f;
            Fob2Clear(c, d, g);
            var mesh = BuildMesh(st =>
            {
                Color deck = new Color(.66f, .65f, .61f), blue = new Color(.13f, .36f, .59f), steel = new Color(.25f, .27f, .30f),
                      roof = new Color(.19f, .49f, .72f), white = new Color(.92f, .92f, .88f), tread = new Color(.60f, .60f, .57f);
                const float yD = 8.0f, yT = 8.2f, xA = -9f, xB = 68.7f, gz = 1.45f, hgt = 1.1f, bay = 1.5f;
                float mid = (xA + xB) * .5f, span = xB - xA;
                AddBoxC(st, new Vector3(mid, yD + .1f, 0f), new Vector3(span, .2f, 3.0f), deck);
                for (float x = xA + .5f; x < xB; x += 3f) AddBoxC(st, new Vector3(x, yD - .12f, 0f), new Vector3(.15f, .24f, 3.0f), steel);
                for (int sd = -1; sd <= 1; sd += 2)
                {
                    float z = sd * gz;
                    RTBar(st, new Vector3(xA, yT + hgt, z), new Vector3(xB, yT + hgt, z), .12f, blue);
                    RTBar(st, new Vector3(xA, yT, z), new Vector3(xB, yT, z), .14f, blue);
                    int i = 0;
                    for (float x = xA; x < xB - .1f; x += bay, i++)
                    {
                        float x1 = Mathf.Min(x + bay, xB);
                        RTBar(st, new Vector3(x, yT, z), new Vector3(x, yT + hgt, z), .08f, steel);
                        RTBar(st, new Vector3(x, (i & 1) == 0 ? yT : yT + hgt, z), new Vector3(x1, (i & 1) == 0 ? yT + hgt : yT, z), .07f, steel);
                        if (i % 2 == 0) RTBar(st, new Vector3(x, yT + hgt, z), new Vector3(x, yT + 1.95f, sd * 1.75f), .06f, steel);
                    }
                }
                AddBoxC(st, new Vector3(mid, yT + 2.0f, 0f), new Vector3(span + .6f, .06f, 3.9f), roof);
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
                        RTBar(st, new Vector3(x, yT - .12f, z0), new Vector3(x, SecTop + .04f, zE), .16f, steel);
                        RTBar(st, new Vector3(x, yT + .95f, z0), new Vector3(x, SecTop + .95f, zE), .06f, white);
                        RTBar(st, new Vector3(x, yT + .50f, z0), new Vector3(x, SecTop + .50f, zE), .04f, white);
                        for (int k = 0; k <= N; k += 6)
                        {
                            float zz = z0 + g * k * run, yy = yT - k * rise;
                            RTBar(st, new Vector3(x, yy, zz), new Vector3(x, yy + .95f, zz), .035f, steel);
                        }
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
            Far(FxText(root, "FOOT OVER BRIDGE", new Vector3(30f, 9.3f, 1.52f), .7f, Colors.White), 160f);
        }
    }
}
