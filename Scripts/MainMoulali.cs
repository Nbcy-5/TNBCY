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
    // v5.149: walls, tank and sheds are weathered (MainMoulaliLook.cs); two foot over bridges with real steps.
    // v5.159: the station building on the Up side and the town at both ends (roads, lamps, poles, walls, fences, houses): MainMoulaliTown.cs, built in five steps by MtTownStep.
    // v5.171: the two stabled rakes are queued in mlyLater and built one per tick by NtTick (MainNewTracks.cs), not together with the walls in one frame.
    // The walls, bridges, sheds, tank and rail ends are built one group per tick (mlySteps), not all in one frame.
    // FIX: MtTreeTick (MainMoulaliLife.cs) plants the street trees as real Forest HD trees and takes plants off the town roads.
    // Built once, twice a second tick (MlyTick is called from NtTick). Everything is inside try / catch, so a fault here can never stop the game.
    public partial class Main
    {
        object mlyGraph; bool mlyBuilt; readonly List<TrainVis> mlyRakes = new List<TrainVis>();
        readonly Queue<System.Action> mlyLater = new Queue<System.Action>();      // v5.171: rakes still to be built
        readonly Queue<System.Action> mlySteps = new Queue<System.Action>();      // scenery groups still to be built
        const float MlyZ0 = -7012f, MlyZ1 = -7682f;            // both platforms stand between these two z values
        static readonly Color MlyCement = new Color(.60f, .59f, .56f);

        // false = the walls and buildings are not all built yet: call again
        internal bool MlyTick()
        {
            try
            {
                if (sc == null || sc.Graph == null) return false;
                if (!ReferenceEquals(mlyGraph, sc.Graph)) { mlyGraph = sc.Graph; mlyRakes.Clear(); mlyLater.Clear(); mlySteps.Clear(); mlyBuilt = false; mtEnabled = false; mtStage = 0; mtTreePts = null; mtTreesDone = false; mtTreeWait = 0; mtClean = 0; }
                if (!mlyBuilt) { mlyBuilt = true; MlyBuild(); return mlySteps.Count == 0; }      // one try only
                if (mlySteps.Count > 0) { mlySteps.Dequeue()(); return mlySteps.Count == 0; }
                MtTownStep();                                                // one step of the town per tick (the building, then the roads and houses of each side)
                try { MtTreeTick(); } catch (System.Exception ex) { GD.PrintErr("Moula Ali trees tick: " + ex.Message); }
                foreach (var v in mlyRakes) UpdateTrain(v, false, 1f);       // keeps the coach wheels placed when the camera comes near
            }
            catch (System.Exception ex) { GD.PrintErr("Moula Ali scenery: " + ex.Message); }
            return true;
        }

        void MlyBuild()
        {
            TEdge y1, y2;
            if (!MoulaliStation.Applied) return;
            if (!sc.Graph.Edges.TryGetValue(MoulaliStation.EdgeY1, out y1) || !sc.Graph.Edges.TryGetValue(MoulaliStation.EdgeY2, out y2)) return;     // the rebuild is not in this route
            mtEnabled = true;
            mlySteps.Enqueue(() => { try { MlyWalls(); } catch (System.Exception ex) { GD.PrintErr("Moula Ali walls: " + ex.Message); } });
            mlySteps.Enqueue(() => { try { MlyFootbridge(); } catch (System.Exception ex) { GD.PrintErr("Moula Ali foot over bridge: " + ex.Message); } });
            mlySteps.Enqueue(() =>
            {
                try
                {
                    MlyShed(-314f, -304f, -7110f, -7390f, 6.5f, new Color(.52f, .46f, .40f), new Color(.30f, .33f, .36f));      // loco shed, west of the second coach track
                    MlyShed(-277f, -288.5f, -7150f, -7400f, 5.5f, MlyCement, new Color(.32f, .35f, .38f));                       // workshop shed, between the first coach track and the wall
                }
                catch (System.Exception ex) { GD.PrintErr("Moula Ali sheds: " + ex.Message); }
            });
            mlySteps.Enqueue(() => MlyBuildEnd(y1, y2));
        }

        // water tank and rail ends, then the two rakes are queued
        void MlyBuildEnd(TEdge y1, TEdge y2)
        {
            try { MlyTank(); } catch (System.Exception ex) { GD.PrintErr("Moula Ali water tank: " + ex.Message); }
            try { NtBuffer(y1); NtBuffer(y2); } catch (System.Exception ex) { GD.PrintErr("Moula Ali buffer stops: " + ex.Message); }
            try
            {
                TEdge t1, t4;
                if (sc.Graph.Edges.TryGetValue(MoulaliStation.EdgeT1, out t1)) NtBuffer(t1);      // rail end of the Down tail
                if (sc.Graph.Edges.TryGetValue(MoulaliStation.EdgeT4, out t4)) NtBuffer(t4);      // rail end of the Up tail
            }
            catch (System.Exception ex) { GD.PrintErr("Moula Ali tail buffer stops: " + ex.Message); }
            var rk1 = y1; var rk2 = y2;
            mlyLater.Enqueue(() => { try { MlyRake(rk1, NtIcf, 22f, 0x1d3f8c); } catch (System.Exception ex) { GD.PrintErr("Moula Ali ICF rake: " + ex.Message); } });
            mlyLater.Enqueue(() => { try { MlyRake(rk2, NtLhb, 22.4f, 0xa3262b); } catch (System.Exception ex) { GD.PrintErr("Moula Ali LHB rake: " + ex.Message); } });
            GD.Print("Moula Ali: walls, foot over bridge, sheds, water tank and rail ends built, two stabled rakes follow one per tick");
        }

        // one box standing on the ground (y = 0), axis-aligned; tiltX turns it about the X axis (stairs)
        void MlyBox(Vector3 c, Vector3 size, Color col, float tiltX = 0f)
        {
            Basis rot = Mathf.Abs(tiltX) > 1e-4f ? new Basis(Vector3.Right, tiltX) : Basis.Identity;
            var mi = Box(this, c, rot, size, Mat(col));
            mi.VisibilityRangeEnd = 1800f;
        }

        // an open-fronted shed: back wall, two end walls, a roof that overhangs the open front, and columns along the front. zA is the end nearer Secunderabad (larger z).
        void MlyShed(float xBack, float xFront, float zA, float zB, float h, Color wallC, Color roofC)
        {
            float cx = (xBack + xFront) * .5f, w = Mathf.Abs(xFront - xBack), len = zA - zB, cz = (zA + zB) * .5f;
            float outDir = xFront > xBack ? 1f : -1f;
            var wm = MlyWeather(wallC, 1.3f);
            MlyBoxM(new Vector3(xBack, h * .5f, cz), new Vector3(.4f, h, len), wm);
            MlyBoxM(new Vector3(cx, h * .5f, zA), new Vector3(w, h, .4f), wm);
            MlyBoxM(new Vector3(cx, h * .5f, zB), new Vector3(w, h, .4f), wm);
            MlyBox(new Vector3(cx + outDir * .6f, h + .1f, cz), new Vector3(w + 1.2f, .25f, len + .8f), roofC);
            for (float z = zA - 5f; z > zB + 2f; z -= 15f) MlyBoxM(new Vector3(xFront, h * .5f, z), new Vector3(.35f, h, .35f), wm);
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
