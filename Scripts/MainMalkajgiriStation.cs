using Godot;
using System.Collections.Generic;

namespace TNBCY
{
    // v5.180 / APK 224: the plain Malkajgiri station (tracks are in Scripts/Core/MalkajgiriLine.cs).
    // Platform 1 = the Down platform line, on the NORTH side (left of the direction of travel); Platform 2 = the Up platform line, on the SOUTH side. The loop line runs between them.
    // Each platform is 300 m long, 8 m wide and 1.1 m high, with a yellow safety line along the edge and three yellow name boards (MALKAJGIRI / PLATFORM n) that face the track.
    // Shelters, the station building, lamps, clocks and overhead details come in the next version.
    // Started from CompassUpdate (MainCompass.cs) once the track graph holds the line (edge mk_d_plat); built once per graph, inside try / catch.
    public partial class Main
    {
        object mksGraph; string mksNote = "not run";
        readonly List<Node> mksNodes = new List<Node>();

        internal void MksTick()
        {
            if (sc == null || sc.Graph == null) return;
            if (mksGraph != null && !ReferenceEquals(mksGraph, sc.Graph)) MksClear();
            if (mksGraph != null) return;
            if (!MalkajgiriLine.Ready || !sc.Graph.Edges.ContainsKey("mk_d_plat")) return;
            mksGraph = sc.Graph;
            try { MksBuild(); } catch (System.Exception ex) { GD.PrintErr("Malkajgiri station: " + ex.Message); mksNote = "ERROR " + ex.Message; }
        }

        void MksClear()
        {
            foreach (var n in mksNodes) if (n != null && GodotObject.IsInstanceValid(n)) n.QueueFree();
            mksNodes.Clear(); mksNote = "not run"; mksGraph = null;
        }

        static StandardMaterial3D MksMat(Color c) { return new StandardMaterial3D { AlbedoColor = c, Roughness = .9f }; }

        static MeshInstance3D MksBox(Node3D parent, Vector3 pos, Basis b, Vector3 size, Material m)
        {
            var mi = new MeshInstance3D { Mesh = new BoxMesh { Size = size }, MaterialOverride = m, Transform = new Transform3D(b, pos), VisibilityRangeEnd = 1200f };
            parent.AddChild(mi); return mi;
        }

        void MksBuild()
        {
            var root = new Node3D(); AddChild(root); mksNodes.Add(root);
            Vector3 up = Vector3.Up, l = MalkajgiriLine.StLeft;
            Basis b = Basis.LookingAt(MalkajgiriLine.StDir, up);
            var conc = MksMat(new Color(.62f, .61f, .58f)); var yel = MksMat(new Color(.93f, .76f, .10f)); var post = MksMat(new Color(.20f, .21f, .23f));
            float u0 = MalkajgiriLine.PlatU0, u1 = MalkajgiriLine.PlatU1, len = u1 - u0, uc = (u0 + u1) * .5f;
            float edge = MalkajgiriLine.PlatEdge, w = MalkajgiriLine.PlatW, ph = MalkajgiriLine.PlatH;
            float[] boardU = { 190f, 285f, 380f };
            for (int side = 1; side >= -1; side -= 2)
            {
                // the platform slab and the yellow safety line along its track side
                MksBox(root, MalkajgiriLine.StPoint(uc, side * (edge + w * .5f)) + up * (ph * .5f), b, new Vector3(w, ph, len), conc);
                MksBox(root, MalkajgiriLine.StPoint(uc, side * (edge + .35f)) + up * (ph + .012f), b, new Vector3(.45f, .024f, len), yel);
                string text = "MALKAJGIRI\nPLATFORM " + (side > 0 ? 1 : 2);
                Vector3 toward = l * side;        // from the track towards the back of the platform: the label looks along this direction
                foreach (float u in boardU)
                {
                    Vector3 bp = MalkajgiriLine.StPoint(u, side * (edge + 1.5f));
                    for (int k = -1; k <= 1; k += 2) MksBox(root, bp + MalkajgiriLine.StDir * (k * 1.7f) + up * (ph + 1.3f), b, new Vector3(.12f, 2.6f, .12f), post);
                    MksBox(root, bp + up * (ph + 2.3f), b, new Vector3(.06f, .95f, 3.8f), yel);
                    var lab = new Label3D
                    {
                        Text = text, FontSize = 48, PixelSize = .0075f, Modulate = new Color(.04f, .04f, .05f), OutlineSize = 0,
                        Billboard = BaseMaterial3D.BillboardModeEnum.Disabled, VisibilityRangeEnd = 300f
                    };
                    root.AddChild(lab);
                    lab.Transform = new Transform3D(Basis.LookingAt(toward, up), bp + up * (ph + 2.3f) - toward * .05f);
                }
            }
            mksNote = "built: two platforms of " + (int)len + " m with name boards";
            GD.Print("Malkajgiri station: " + mksNote);
        }
    }
}
