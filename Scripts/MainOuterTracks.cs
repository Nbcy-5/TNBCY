using Godot;
using System.Collections.Generic;

namespace TNBCY
{
    // DRAFT (v5.161): scenery of the two outer sidings (the tracks are made by Scripts/Core/OuterTracks.cs and drawn by the normal track code):
    //  - Down siding no_s_run: a buffer stop at its end (km 4.5) and a stabled ICF rake near it (the same pieces as NtBuffer / NtRake on the first Down stabling track),
    //  - Up siding us_run: it starts at its dead end, so the buffer stop and the rake are placed like the Up siding of MainUpTracks.cs (UtBuffer).
    // The rakes are scenery only (not part of the timetable). Started by BushAuto (twice a second). Everything is inside try / catch.
    public partial class Main
    {
        object otGraph; bool otBuilt; readonly List<TrainVis> otRakes = new List<TrainVis>();

        internal void OtTick()
        {
            try
            {
                if (sc == null || sc.Graph == null) return;
                if (!ReferenceEquals(otGraph, sc.Graph)) { otGraph = sc.Graph; otRakes.Clear(); otBuilt = false; }
                if (!otBuilt) { otBuilt = true; OtBuild(); return; }                // one try only
                foreach (var v in otRakes) UpdateTrain(v, false, 1f);              // keeps the coach wheels placed when the camera comes near
            }
            catch (System.Exception ex) { GD.PrintErr("Outer tracks scenery: " + ex.Message); }
        }

        void OtBuild()
        {
            TEdge dn, up;
            if (sc.Graph.Edges.TryGetValue("no_s_run", out dn))
            {
                try { NtBuffer(dn); } catch (System.Exception ex) { GD.PrintErr("Outer tracks Down buffer stop: " + ex.Message); }
                try { OtRake(dn, NtIcf, 22f, 0x1d3f8c, dn.Length - 75f); } catch (System.Exception ex) { GD.PrintErr("Outer tracks Down rake: " + ex.Message); }
            }
            if (sc.Graph.Edges.TryGetValue("us_run", out up))
            {
                try { UtBuffer(up); } catch (System.Exception ex) { GD.PrintErr("Outer tracks Up buffer stop: " + ex.Message); }
                try { OtRake(up, NtIcf, 22f, 0x1d3f8c, NtIcf.Length * 22f + 40f); } catch (System.Exception ex) { GD.PrintErr("Outer tracks Up rake: " + ex.Message); }
            }
            GD.Print("Outer tracks: buffer stops and stabled rakes built");
        }

        // a rake of coaches standing still; front = distance of its front end along the edge
        void OtRake(TEdge e, string[] ids, float len, int rgb, float front)
        {
            var cs = new ConsistSpec { name = "Stabled rake" };
            foreach (var id in ids)
                cs.vehicles.Add(new VehicleSpec { name = id, count = 1, lengthM = len, massTonnes = 40f, brakeForceKn = 45f, modelCoach = id, colorRgb = rgb });
            var t = new Train(cs, e, front);
            var vis = BuildTrain(t, null, null);
            UpdateTrain(vis, false, 1f);
            otRakes.Add(vis);
        }
    }
}
