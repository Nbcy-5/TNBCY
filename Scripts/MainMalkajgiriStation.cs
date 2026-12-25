using Godot;
using System.Collections.Generic;

namespace TNBCY
{
    // v5.180 / APK 224: the Malkajgiri station scenery (tracks are in Scripts/Core/MalkajgiriLine.cs).
    // v5.188 / APK 232: Malkajgiri (MJF) is a real station now, so the game's own platform builder (MainPlatforms.cs) builds the two platforms (Platform 1 on the Down line, north side;
    // Platform 2 on the Up line, south side; the loop line runs between them). This file only adds the yellow name boards (MALKAJGIRI / PLATFORM n) that face the track.
    // Shelters, the station building and lamps come in a later version.
    // Started from CompassUpdate (MainCompass.cs) once the track graph holds the line (edge d_mk_p1); built once per graph, inside try / catch.
    // v5.193: it also starts the level crossing near Moula Ali (MainMalkajgiriCrossing.cs). v5.194: and Malkajgiri town (MainMalkajgiriTown.cs).
    public partial class Main
    {
        object mksGraph; string mksNote = "not run";
        readonly List<Node> mksNodes = new List<Node>();

        internal void MksTick()
        {
            MkxEnsure();
            MktTick();
            if (sc == null || sc.Graph == null) return;
            if (mksGraph != null && !ReferenceEquals(mksGraph, sc.Graph)) MksClear();
            if (mksGraph != null) return;
            if (!MalkajgiriLine.Ready || !sc.Graph.Edges.ContainsKey("d_mk_p1")) return;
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
            var yel = MksMat(new Color(.93f, .76f, .10f)); var post = MksMat(new Color(.20f, .21f, .23f));
            float edge = MalkajgiriLine.PlatEdge, ph = 1.45f;       // the platform top built by MainPlatforms.cs is 1.44 m above the rail level
            float deck = MalkajgiriRaise.Raised ? MalkajgiriLine.DeckY : 0f;      // v5.192: the station stands at flyover height
            float[] boardU = { 260f, 445f, 630f };
            int boards = 0;
            for (int side = 1; side >= -1; side -= 2)
            {
                string text = "MALKAJGIRI\nPLATFORM " + (side > 0 ? 1 : 2);
                Vector3 toward = l * side;        // from the track towards the back of the platform: the label looks along this direction
                foreach (float u in boardU)
                {
                    Vector3 bp = MalkajgiriLine.StPoint(u, side * (edge + 1.5f));
                    bp.Y = deck;
                    for (int k = -1; k <= 1; k += 2) MksBox(root, bp + MalkajgiriLine.StDir * (k * 1.7f) + up * (ph + 1.3f), b, new Vector3(.12f, 2.6f, .12f), post);
                    MksBox(root, bp + up * (ph + 2.3f), b, new Vector3(.06f, .95f, 3.8f), yel);
                    var lab = new Label3D
                    {
                        Text = text, FontSize = 48, PixelSize = .0075f, Modulate = new Color(.04f, .04f, .05f), OutlineSize = 0,
                        Billboard = BaseMaterial3D.BillboardModeEnum.Disabled, VisibilityRangeEnd = 300f
                    };
                    root.AddChild(lab);
                    lab.Transform = new Transform3D(Basis.LookingAt(toward, up), bp + up * (ph + 2.3f) - toward * .05f);
                    boards++;
                }
            }
            mksNote = "built: " + boards + " name boards (the platforms come from the station build)";
            GD.Print("Malkajgiri station: " + mksNote);
        }
    }
}
