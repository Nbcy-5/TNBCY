using Godot;
using System.Collections.Generic;

namespace TNBCY
{
    // v5.80: level crossings. The crossing itself is drawn here (four striped boom gates and four flashing red lights);
    // when it opens and closes is decided by triggers (Scripts/Core/Triggers.cs, Data/triggers.json). The triggers themselves stay invisible.
    public partial class Main
    {
        class XingVisual
        {
            public LevelCrossingState St; public Node3D Root;
            public readonly List<Node3D> Booms = new List<Node3D>();
            public readonly List<Basis> Frames = new List<Basis>();
            public readonly List<Vector3> Pivots = new List<Vector3>();
            public StandardMaterial3D LampA, LampB; public float Last = -1f;
        }

        readonly List<XingVisual> xingVis = new List<XingVisual>();
        const float XingOpenAngle = 1.30f;      // gates up: about 75 degrees

        // Called when a drive starts (draws the crossings of the route) and when it ends (tg = null, removes them).
        void CcBuildCrossings(TriggerSystem tg)
        {
            foreach (var old in xingVis) if (old.Root != null && IsInstanceValid(old.Root)) old.Root.QueueFree();
            xingVis.Clear();
            if (tg == null) return;
            foreach (var st in tg.Crossings)
            {
                try { var v = BuildCrossing(st); if (v != null) xingVis.Add(v); }
                catch (System.Exception ex) { GD.PrintErr("Level crossing " + st.Spec.id + " not drawn: " + ex.Message); }
            }
        }

        XingVisual BuildCrossing(LevelCrossingState st)
        {
            if (st.Problem != "" || st.Edge == null) return null;
            var sp = st.Spec;
            Vector3 d = st.Dir, r = Right(d), c = st.Pos;
            var v = new XingVisual { St = st };
            v.Root = new Node3D(); AddChild(v.Root);
            var white = Mat(new Color(.93f, .93f, .90f)); var red = Mat(new Color(.82f, .08f, .06f));
            var steel = Mat(new Color(.20f, .21f, .23f)); var black = Mat(new Color(.05f, .05f, .06f));
            v.LampA = Mat(new Color(.30f, .03f, .03f)); v.LampB = Mat(new Color(.30f, .03f, .03f));
            Basis fr = Basis.LookingAt(d, Vector3.Up);
            float[] lateral = { -sp.spanLeftM, sp.spanRightM };
            float[] side = { -1f, 1f };
            for (int li = 0; li < 2; li++)
                for (int si = 0; si < 2; si++)
                {
                    float along = side[si] * sp.roadHalfM;                     // the gate stands at the outer edge of the road ...
                    Vector3 basePos = c + r * lateral[li] + d * along;
                    Vector3 arm = d * (-side[si]);                             // ... and its arm reaches towards the middle of the road
                    Vector3 pivotPos = basePos + Vector3.Up * 1.05f;
                    Basis frame = Basis.LookingAt(arm, Vector3.Up);
                    var pivot = new Node3D(); v.Root.AddChild(pivot);
                    pivot.Transform = new Transform3D(frame, pivotPos);
                    float len = Mathf.Max(1.5f, sp.roadHalfM - .15f); int segs = 6; float sl = len / segs;
                    for (int k = 0; k < segs; k++) Box(pivot, new Vector3(0f, 0f, -(k + .5f) * sl), Basis.Identity, new Vector3(.10f, .12f, sl), (k % 2 == 0) ? red : white);
                    Box(pivot, new Vector3(0f, 0f, .30f), Basis.Identity, new Vector3(.16f, .20f, .45f), black);      // counterweight
                    v.Booms.Add(pivot); v.Frames.Add(frame); v.Pivots.Add(pivotPos);

                    // post, lamp board and the two flashing lamps (they face the road, so outwards along the track's side direction)
                    Vector3 outward = r * (lateral[li] < 0f ? -1f : 1f);
                    Box(v.Root, basePos + Vector3.Up * 1.3f - arm * .30f, fr, new Vector3(.18f, 2.6f, .18f), steel);
                    Vector3 board = basePos + Vector3.Up * 2.35f - arm * .30f + outward * .12f;
                    Box(v.Root, board, fr, new Vector3(.06f, .36f, .85f), black);
                    Box(v.Root, board + outward * .06f - d * .22f, fr, new Vector3(.08f, .26f, .26f), v.LampA);
                    Box(v.Root, board + outward * .06f + d * .22f, fr, new Vector3(.08f, .26f, .26f), v.LampB);
                }
            ApplyGates(v, 0f);
            return v;
        }

        static void ApplyGates(XingVisual v, float level)
        {
            float ang = (1f - level) * XingOpenAngle;
            for (int i = 0; i < v.Booms.Count; i++)
                v.Booms[i].Transform = new Transform3D(v.Frames[i] * new Basis(Vector3.Right, ang), v.Pivots[i]);
            v.Last = level;
        }

        static void SetLamp(StandardMaterial3D m, bool on)
        {
            m.EmissionEnabled = on; m.Emission = Colors.Red;
            m.AlbedoColor = on ? new Color(1f, .15f, .10f) : new Color(.30f, .03f, .03f);
        }

        void CcUpdateCrossings(float dt)
        {
            if (xingVis.Count == 0) return;
            try
            {
                foreach (var v in xingVis)
                {
                    var st = v.St;
                    if (Mathf.Abs(st.Level - v.Last) > .001f) ApplyGates(v, st.Level);
                    bool on = st.Lamps, a = st.FlashA;
                    SetLamp(v.LampA, on && a); SetLamp(v.LampB, on && !a);
                }
            }
            catch (System.Exception ex) { GD.PrintErr("Level crossing update: " + ex.Message); }
        }
    }
}
