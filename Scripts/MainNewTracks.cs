using Godot;
using System.Collections.Generic;

namespace TNBCY
{
    // DRAFT: scenery of the new tracks beside the Down main (the tracks themselves are made by Scripts/Core/NewTracks.cs, drawn by the normal track code):
    //  - a cement "basement" wall between the loop track and the first stabling track (from the sketch: "this place is basement like wall in cement"),
    //  - a buffer stop at the end of both stabling tracks (km 5),
    //  - a stabled ICF rake on the first stabling track and a stabled LHB rake on the second one ("these tracks are for ... ICF / LHB coaches on tracks").
    // The coaches only stand there (they are not part of the timetable). A coach whose 3D model file is missing is drawn as the built-in coach.
    // These pieces are added after the route tiles were collected, so they stay in the scene all the time.
    // v5.171: the four stabled rakes (these two and the two of Moula Ali, MainMoulali.cs) are no longer built in one frame (about 2.5 s): each one is queued
    //    (ntLater / mlyLater) and NtTick builds ONE rake per tick (twice a second).
    // The Moula Ali scenery, the raised track and the wall / buffer stops here are built in separate ticks, not all in the first one.
    // Started from EmbTickSliced (twice a second). Everything is inside try / catch, so a fault here can never stop the game.
    public partial class Main
    {
        object ntGraph; bool ntBuilt; int ntStage; readonly List<TrainVis> ntRakes = new List<TrainVis>();
        readonly Queue<System.Action> ntLater = new Queue<System.Action>();      // v5.171: rakes still to be built

        static readonly string[] NtIcf = { "okha_blue_slr", "okha_blue_second", "okha_blue_slp", "okha_blue_ac2_cum_ac1", "okha_blue_pantry", "okha_blue_slp", "okha_blue_second", "okha_blue_slr" };
        static readonly string[] NtLhb = { "ir_lhb_blue_ac_100822", "ir_lhb_blue_100922", "ir_lhb_sl_100923", "ir_lhb_blue_100922", "ir_lhb_blue_ac_100822", "ir_lhb_sl_100923", "ir_lhb_blue_100922", "ir_lhb_blue_ac_100822" };

        internal void NtTick()
        {
            if (sc == null || sc.Graph == null) return;
            if (!ReferenceEquals(ntGraph, sc.Graph)) { ntGraph = sc.Graph; ntRakes.Clear(); ntLater.Clear(); ntBuilt = false; ntStage = 0; }
            ulong t0 = Time.GetTicksUsec();
            if (ntStage == 0)
            {
                // DRAFT: Moula Ali sketch rebuild scenery (Scripts/MainMoulali.cs); never throws. One group per tick.
                if (MlyTick()) ntStage = 1;
                EmbTime("Moula Ali walls, bridge and sheds", t0);
                return;
            }
            if (ntStage == 1)
            {
                // DRAFT (raised track): embankment and bridge under raised edges (Scripts/MainMalkajgiri.cs); one edge per tick, nothing while every edge is flat
                bool done = true;
                try { done = MjTick(); } catch (System.Exception ex) { GD.PrintErr("Raised track: " + ex.Message); }
                if (done) ntStage = 2;
                EmbTime("raised track", t0);
                return;
            }
            if (!ntBuilt) { ntBuilt = true; NtBuild(); EmbTime("new tracks wall and buffer stops", t0); return; }      // one try only
            // one stabled rake per tick, and nothing else from here in that tick
            if (mlyLater.Count > 0) { NtRunLater(mlyLater.Dequeue()); return; }
            if (ntLater.Count > 0) { NtRunLater(ntLater.Dequeue()); return; }
            MlyTick();                                                  // town steps and trees of Moula Ali
            EmbTime("Moula Ali town or trees", t0);
            foreach (var v in ntRakes) UpdateTrain(v, false, 1f);      // keeps the coach wheels placed when the camera comes near
        }

        // v5.171: builds one queued rake; a fault in it is only printed
        void NtRunLater(System.Action job)
        {
            ulong t0 = Time.GetTicksUsec();
            try { job(); } catch (System.Exception ex) { GD.PrintErr("Stabled rake: " + ex.Message); }
            StartTimerAuto.Acc("stabled rake (one per tick)", t0);      // timer line (only while the start-up timer is running)
            EmbTime("one stabled rake", t0);
        }

        void NtBuild()
        {
            TEdge l4, l5;
            if (!sc.Graph.Edges.TryGetValue("nt_l4_run", out l4) || !sc.Graph.Edges.TryGetValue("nt_l5_run", out l5)) return;     // the new tracks are not in this route
            try
            {
                var rc = new RouteCentre(sc.Graph); float s0 = rc.NodeS("D1200");
                if (s0 >= 0f) NtWall(rc, s0 + NewTracks.J4Gap + NewTracks.L4Out + 20f, NewTracks.EndS - 3f);
            }
            catch (System.Exception ex) { GD.PrintErr("New tracks wall: " + ex.Message); }
            try { NtBuffer(l4); NtBuffer(l5); } catch (System.Exception ex) { GD.PrintErr("New tracks buffer stops: " + ex.Message); }
            var rk4 = l4; var rk5 = l5;
            ntLater.Enqueue(() => { try { NtRake(rk4, NtIcf, 22f, 0x1d3f8c); } catch (System.Exception ex) { GD.PrintErr("New tracks ICF rake: " + ex.Message); } });
            ntLater.Enqueue(() => { try { NtRake(rk5, NtLhb, 22.4f, 0xa3262b); } catch (System.Exception ex) { GD.PrintErr("New tracks LHB rake: " + ex.Message); } });
            GD.Print("New tracks: wall and buffer stops built, two stabled rakes follow one per tick");
        }

        // a row of cement blocks 4 m long, 1.5 m high, 0.35 m thick, standing between the loop track and the first stabling track
        void NtWall(RouteCentre rc, float sa, float sb)
        {
            int n = Mathf.FloorToInt((sb - sa) / 4f); if (n < 1) return;
            var mm = MMBox(Mat(new Color(.60f, .59f, .56f)), n, 1500f);
            for (int i = 0; i < n; i++)
            {
                rc.At(sa + (i + .5f) * 4f, out Vector3 p, out Vector3 d);
                Vector3 pos = p + Right(d) * NewTracks.LatWall; pos.Y = .15f;
                mm.SetInstanceTransform(i, Xf(Basis.LookingAt(d, Vector3.Up), pos, new Vector3(.35f, 1.5f, 4.05f)));
            }
        }

        // red buffer beam on a concrete block with two buffers, just past the end of the track
        void NtBuffer(TEdge e)
        {
            Vector3 p = e.PosAt(e.Length), d = e.DirAt(e.Length), r = Right(d);
            var b = Basis.LookingAt(d, Vector3.Up);
            var red = Mat(new Color(.62f, .10f, .08f)); var conc = Mat(new Color(.55f, .54f, .52f)); var dark = Mat(new Color(.12f, .12f, .13f));
            Box(this, p + d * 1.0f + Vector3.Up * .95f, b, new Vector3(3.0f, .45f, .5f), red);
            Box(this, p + d * 1.45f + Vector3.Up * .45f, b, new Vector3(2.4f, .9f, .7f), conc);
            foreach (float sx in new[] { -.9f, .9f }) Box(this, p + d * .5f + r * sx + Vector3.Up * .95f, b, new Vector3(.32f, .32f, .5f), dark);
        }

        // a rake of coaches standing still near the buffer stop at the end of the edge
        void NtRake(TEdge e, string[] ids, float len, int rgb)
        {
            var cs = new ConsistSpec { name = "Stabled rake" };
            foreach (var id in ids)
                cs.vehicles.Add(new VehicleSpec { name = id, count = 1, lengthM = len, massTonnes = 40f, brakeForceKn = 45f, modelCoach = id, colorRgb = rgb });
            var t = new Train(cs, e, e.Length - 75f);
            var vis = BuildTrain(t, null, null);
            UpdateTrain(vis, false, 1f);
            ntRakes.Add(vis);
        }
    }
}
