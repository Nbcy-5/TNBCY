using Godot;
using System.Collections.Generic;

namespace TNBCY
{
    // DRAFT: scenery of the Moula Ali sketch rebuild (the tracks are made by Scripts/Core/MoulaliStation.cs, the platforms by MainPlatforms.cs):
    //  - a cement wall behind each platform ("big-medium cement wall" on the west, "cement wall big" on the east),
    //  - a foot over bridge between platform 1 and platform 2 with a stair at each end,
    //  - a loco shed and a workshop shed beside the two yard coach tracks, a buffer stop (rail end) at the end of each,
    //  - a buffer stop at the end of the Down tail and of the Up tail behind the start throat,
    //  - a stabled ICF rake on the first and a stabled LHB rake on the second coach track (scenery only, not part of the timetable),
    //  - a water tank on legs at the far end of platform 1.
    // Built once, twice a second tick (MlyTick is called from NtTick). Everything is inside try / catch, so a fault here can never stop the game.
    public partial class Main
    {
        object mlyGraph; bool mlyBuilt; readonly List<TrainVis> mlyRakes = new List<TrainVis>();
        const float MlyZ0 = -7012f, MlyZ1 = -7682f;            // both platforms stand between these two z values
        static readonly Color MlyCement = new Color(.60f, .59f, .56f);

        internal void MlyTick()
        {
            try
            {
                if (sc == null || sc.Graph == null) return;
                if (!ReferenceEquals(mlyGraph, sc.Graph)) { mlyGraph = sc.Graph; mlyRakes.Clear(); mlyBuilt = false; }
                if (!mlyBuilt) { mlyBuilt = true; MlyBuild(); return; }      // one try only
                foreach (var v in mlyRakes) UpdateTrain(v, false, 1f);       // keeps the coach wheels placed when the camera comes near
            }
            catch (System.Exception ex) { GD.PrintErr("Moula Ali scenery: " + ex.Message); }
        }

        void MlyBuild()
        {
            TEdge y1, y2;
            if (!MoulaliStation.Applied) return;
            if (!sc.Graph.Edges.TryGetValue(MoulaliStation.EdgeY1, out y1) || !sc.Graph.Edges.TryGetValue(MoulaliStation.EdgeY2, out y2)) return;     // the rebuild is not in this route
            try { MlyWalls(); } catch (System.Exception ex) { GD.PrintErr("Moula Ali walls: " + ex.Message); }
            try { MlyFootbridge(); } catch (System.Exception ex) { GD.PrintErr("Moula Ali foot over bridge: " + ex.Message); }
            try
            {
                MlyShed(-314f, -304f, -7110f, -7390f, 6.5f, new Color(.52f, .46f, .40f), new Color(.30f, .33f, .36f));      // loco shed, west of the second coach track
                MlyShed(-277f, -288.5f, -7150f, -7400f, 5.5f, MlyCement, new Color(.32f, .35f, .38f));                       // workshop shed, between the first coach track and the wall
            }
            catch (System.Exception ex) { GD.PrintErr("Moula Ali sheds: " + ex.Message); }
            try { MlyTank(); } catch (System.Exception ex) { GD.PrintErr("Moula Ali water tank: " + ex.Message); }
            try { NtBuffer(y1); NtBuffer(y2); } catch (System.Exception ex) { GD.PrintErr("Moula Ali buffer stops: " + ex.Message); }
            try
            {
                TEdge t1, t4;
                if (sc.Graph.Edges.TryGetValue(MoulaliStation.EdgeT1, out t1)) NtBuffer(t1);      // rail end of the Down tail
                if (sc.Graph.Edges.TryGetValue(MoulaliStation.EdgeT4, out t4)) NtBuffer(t4);      // rail end of the Up tail
            }
            catch (System.Exception ex) { GD.PrintErr("Moula Ali tail buffer stops: " + ex.Message); }
            try { MlyRake(y1, NtIcf, 22f, 0x1d3f8c); } catch (System.Exception ex) { GD.PrintErr("Moula Ali ICF rake: " + ex.Message); }
            try { MlyRake(y2, NtLhb, 22.4f, 0xa3262b); } catch (System.Exception ex) { GD.PrintErr("Moula Ali LHB rake: " + ex.Message); }
            GD.Print("Moula Ali: walls, foot over bridge, sheds, water tank, rail ends and two stabled rakes built");
        }

        // one box standing on the ground (y = 0), axis-aligned; tiltX turns it about the X axis (stairs)
        void MlyBox(Vector3 c, Vector3 size, Color col, float tiltX = 0f)
        {
            Basis rot = Mathf.Abs(tiltX) > 1e-4f ? new Basis(Vector3.Right, tiltX) : Basis.Identity;
            var mi = Box(this, c, rot, size, Mat(col));
            mi.VisibilityRangeEnd = 1800f;
        }

        void MlyWalls()
        {
            float wz0 = MlyZ0 + 150f, wz1 = MlyZ1 - 120f, len = wz0 - wz1, cz = (wz0 + wz1) * .5f;
            MlyBox(new Vector3(-268.5f, 1.5f, cz), new Vector3(.3f, 3.0f, len), MlyCement);       // behind platform 1 (west)
            MlyBox(new Vector3(-221.2f, 1.8f, cz), new Vector3(.3f, 3.6f, len), MlyCement);       // behind platform 2 (east)
        }

        void MlyFootbridge()
        {
            float zf = (MlyZ0 + MlyZ1) * .5f, xW = -261.5f, xE = -228.2f, deckY = 6.6f, platTop = 1.44f;
            float cx = (xW + xE) * .5f, span = xE - xW + 3.6f;
            var conc = new Color(.58f, .57f, .54f); var steel = new Color(.30f, .32f, .35f); var roof = new Color(.20f, .34f, .52f);
            MlyBox(new Vector3(cx, deckY, zf), new Vector3(span, .35f, 3.2f), conc);                    // deck
            MlyBox(new Vector3(cx, deckY + .75f, zf - 1.5f), new Vector3(span, 1.0f, .1f), steel);      // rails
            MlyBox(new Vector3(cx, deckY + .75f, zf + 1.5f), new Vector3(span, 1.0f, .1f), steel);
            MlyBox(new Vector3(cx, deckY + 3.1f, zf), new Vector3(span, .15f, 4.0f), roof);             // roof
            for (float x = xW - 1.5f; x <= xE + 1.6f; x += 9f)
            {
                MlyBox(new Vector3(x, deckY + 1.6f, zf - 1.7f), new Vector3(.15f, 3.0f, .15f), steel);   // roof posts
                MlyBox(new Vector3(x, deckY + 1.6f, zf + 1.7f), new Vector3(.15f, 3.0f, .15f), steel);
            }
            foreach (float px in new[] { xW, xE })
            {
                MlyBox(new Vector3(px, deckY * .5f, zf - 1.3f), new Vector3(.5f, deckY, .5f), conc);    // columns on the platform
                MlyBox(new Vector3(px, deckY * .5f, zf + 1.3f), new Vector3(.5f, deckY, .5f), conc);
                foreach (float sg in new[] { 1f, -1f })                                                  // a stair down each way along the platform
                {
                    float run = 14f, rise = deckY - platTop, ang = Mathf.Atan2(rise, run), len = Mathf.Sqrt(run * run + rise * rise);
                    MlyBox(new Vector3(px, (deckY + platTop) * .5f, zf + sg * (1.6f + run * .5f)), new Vector3(2.4f, .25f, len), conc, sg * ang);
                }
            }
        }

        // an open-fronted shed: back wall, two end walls, a roof that overhangs the open front, and columns along the front. zA is the end nearer Secunderabad (larger z).
        void MlyShed(float xBack, float xFront, float zA, float zB, float h, Color wallC, Color roofC)
        {
            float cx = (xBack + xFront) * .5f, w = Mathf.Abs(xFront - xBack), len = zA - zB, cz = (zA + zB) * .5f;
            float outDir = xFront > xBack ? 1f : -1f;
            MlyBox(new Vector3(xBack, h * .5f, cz), new Vector3(.4f, h, len), wallC);
            MlyBox(new Vector3(cx, h * .5f, zA), new Vector3(w, h, .4f), wallC);
            MlyBox(new Vector3(cx, h * .5f, zB), new Vector3(w, h, .4f), wallC);
            MlyBox(new Vector3(cx + outDir * .6f, h + .1f, cz), new Vector3(w + 1.2f, .25f, len + .8f), roofC);
            for (float z = zA - 5f; z > zB + 2f; z -= 15f) MlyBox(new Vector3(xFront, h * .5f, z), new Vector3(.35f, h, .35f), wallC);
        }

        // a round tank on a steel stand, beyond the far end of platform 1 and clear of the rails
        void MlyTank()
        {
            float x = -262f, z = -7735f;
            var leg = new Color(.38f, .36f, .34f); var tankC = new Color(.50f, .52f, .55f); var capC = new Color(.34f, .36f, .38f);
            foreach (float dx in new[] { -2.6f, 2.6f })
                foreach (float dz in new[] { -2.6f, 2.6f })
                    MlyBox(new Vector3(x + dx, 4.5f, z + dz), new Vector3(.4f, 9f, .4f), leg);
            MlyBox(new Vector3(x, 9.2f, z), new Vector3(6.4f, .4f, 6.4f), leg);
            var body = new MeshInstance3D { Mesh = new CylinderMesh { TopRadius = 3.2f, BottomRadius = 3.2f, Height = 5f, RadialSegments = 24 }, MaterialOverride = Mat(tankC) };
            AddChild(body); body.Position = new Vector3(x, 11.9f, z); body.VisibilityRangeEnd = 2000f;
            var cap = new MeshInstance3D { Mesh = new CylinderMesh { TopRadius = 0.1f, BottomRadius = 3.4f, Height = 1.2f, RadialSegments = 24 }, MaterialOverride = Mat(capC) };
            AddChild(cap); cap.Position = new Vector3(x, 15.0f, z); cap.VisibilityRangeEnd = 2000f;
            MlyBox(new Vector3(x + 3.4f, 5.5f, z), new Vector3(.15f, 11f, .8f), leg);       // ladder
        }

        // a rake of coaches standing still near the buffer stop at the end of the edge
        void MlyRake(TEdge e, string[] ids, float len, int rgb)
        {
            var cs = new ConsistSpec { name = "Stabled rake" };
            foreach (var id in ids)
                cs.vehicles.Add(new VehicleSpec { name = id, count = 1, lengthM = len, massTonnes = 40f, brakeForceKn = 45f, modelCoach = id, colorRgb = rgb });
            var t = new Train(cs, e, e.Length - 75f);
            var vis = BuildTrain(t, null, null);
            UpdateTrain(vis, false, 1f);
            mlyRakes.Add(vis);
        }
    }
}
