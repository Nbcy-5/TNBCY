using Godot;
using System.Collections.Generic;

namespace TNBCY
{
    // DRAFT (v5.160): scenery of the siding beside the Up main (the tracks themselves are made by Scripts/Core/UpTracks.cs and drawn by the normal track code):
    //  - a buffer stop at the dead end of the siding (km 5.0), which is the START of edge ul4_run (the siding flows from its dead end towards Secunderabad),
    //  - a stabled LHB rake of 8 coaches standing 40 m from that buffer stop (scenery only: it is not part of the timetable).
    // The same pieces as the Down side (MainNewTracks.cs), mirrored for an edge that starts at the buffer. Started by BushAuto (twice a second). Everything is inside try / catch.
    public partial class Main
    {
        object utGraph; bool utBuilt; readonly List<TrainVis> utRakes = new List<TrainVis>();

        internal void UtTick()
        {
            try
            {
                if (sc == null || sc.Graph == null) return;
                if (!ReferenceEquals(utGraph, sc.Graph)) { utGraph = sc.Graph; utRakes.Clear(); utBuilt = false; }
                if (!utBuilt) { utBuilt = true; UtBuild(); return; }                // one try only
                foreach (var v in utRakes) UpdateTrain(v, false, 1f);              // keeps the coach wheels placed when the camera comes near
            }
            catch (System.Exception ex) { GD.PrintErr("Up tracks scenery: " + ex.Message); }
        }

        void UtBuild()
        {
            TEdge run;
            if (!sc.Graph.Edges.TryGetValue("ul4_run", out run)) return;           // the Up side tracks are not in this route
            try { UtBuffer(run); } catch (System.Exception ex) { GD.PrintErr("Up tracks buffer stop: " + ex.Message); }
            try { UtRake(run, NtLhb, 22.4f, 0x1d3f8c); } catch (System.Exception ex) { GD.PrintErr("Up tracks rake: " + ex.Message); }
            GD.Print("Up tracks: buffer stop and a stabled rake built");
        }

        // red buffer beam on a concrete block with two buffers, just past the START of the edge (d points out beyond the dead end)
        void UtBuffer(TEdge e)
        {
            Vector3 p = e.PosAt(0f), d = -e.DirAt(0f); d.Y = 0f; d = d.Normalized();
            Vector3 r = Right(d);
            var b = Basis.LookingAt(d, Vector3.Up);
            var red = Mat(new Color(.62f, .10f, .08f)); var conc = Mat(new Color(.55f, .54f, .52f)); var dark = Mat(new Color(.12f, .12f, .13f));
            Box(this, p + d * 1.0f + Vector3.Up * .95f, b, new Vector3(3.0f, .45f, .5f), red);
            Box(this, p + d * 1.45f + Vector3.Up * .45f, b, new Vector3(2.4f, .9f, .7f), conc);
            foreach (float sx in new[] { -.9f, .9f }) Box(this, p + d * .5f + r * sx + Vector3.Up * .95f, b, new Vector3(.32f, .32f, .5f), dark);
        }

        // a rake of coaches standing still, its tail 40 m from the buffer stop at the start of the edge (the front of the train points down the edge)
        void UtRake(TEdge e, string[] ids, float len, int rgb)
        {
            var cs = new ConsistSpec { name = "Stabled rake" };
            foreach (var id in ids)
                cs.vehicles.Add(new VehicleSpec { name = id, count = 1, lengthM = len, massTonnes = 40f, brakeForceKn = 45f, modelCoach = id, colorRgb = rgb });
            var t = new Train(cs, e, ids.Length * len + 40f);
            var vis = BuildTrain(t, null, null);
            UpdateTrain(vis, false, 1f);
            utRakes.Add(vis);
        }
    }
}
