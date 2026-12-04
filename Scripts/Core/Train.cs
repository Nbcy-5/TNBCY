using System.Collections.Generic;
using Godot;

namespace TNBCY
{
    public class PathSeg { public TEdge Edge; public float StartOdo; }
    public class Car { public VehicleSpec Spec; public float Offset, Length; }

    // A train moving along the track graph. Forces come from TrainPhysics; this class follows the path through switches.
    public class Train
    {
        public readonly TrainPhysics Phys;
        public List<Car> Cars = new List<Car>();
        public List<PathSeg> Trail = new List<PathSeg>();
        public bool Finished; public int EndKind; public float EndSpeed;   // EndKind 1 = end of line, 2 = buffer stop
        public bool NoCrossover;                                            // v5.29: the computer-driven train never takes a crossover, whatever the switch is set to
        public float TrailKeep = 30f;                                       // v5.82: metres of track behind the rear that the trail remembers (the player's train keeps more so it can back up)
        public System.Func<TEdge, TEdge> PrevEdge;                          // v5.82: the track piece that leads into an edge (set for the player's train, used when backing up past the trail)
        public bool BackStopped;                                            // v5.82: a reversing train reached the end of the track behind it and was stopped

        public float Length { get { return Phys.LengthM; } }
        public float Speed { get { return Phys.Speed; } }
        public float Odo { get { return Phys.Position; } set { Phys.Position = value; } }
        public PathSeg FrontSeg { get { return Trail[Trail.Count - 1]; } }
        public float FrontOffset { get { return Odo - FrontSeg.StartOdo; } }

        public Train(ConsistSpec spec, TEdge startEdge, float startOffset)
        {
            Phys = new TrainPhysics(spec); float off = 0f;
            foreach (var v in spec.vehicles)
                for (int i = 0; i < System.Math.Max(1, v.count); i++)
                { Cars.Add(new Car { Spec = v, Offset = off, Length = v.lengthM }); off += v.lengthM; }
            Trail.Add(new PathSeg { Edge = startEdge, StartOdo = 0f });
            Odo = Mathf.Max(startOffset, Length + 2f);
        }

        // The edge this train takes out of node n: the switch setting, except that a computer-driven train skips crossovers.
        // DRAFT (sketch station): the Secunderabad throat is made only of crossovers (xo_SK_*), so the computer-driven train follows them when the switch is set to one.
        // v5.84: and no train ever turns onto the other line (a Down train onto the Up line's rails or the reverse), whatever the switch says - the last safety net behind the controller.
        // v5.92: the rule itself is Choose (below), shared with the route checker.
        public TEdge PickNext(TNode n)
        {
            if (n.Outs.Count == 0) return null;
            return Choose(n, n.Sel < n.Outs.Count ? n.Sel : 0, FrontSeg.Edge.Dir, NoCrossover);
        }

        // v5.92: false for a crossover that a computer-driven train may not take (only the Secunderabad throat crossovers xo_SK_ are allowed).
        public static bool AiMayUse(TEdge e)
        {
            return !e.Crossover || e.Id.StartsWith("xo_SK_") || e.Id.StartsWith("r~xo_SK_");
        }

        // v5.92: the edge a train of direction dir takes out of node n when the switch is at position sel.
        // PickNext uses it, and so does the route checker (RouteChecker), so the checker always tests the rule the trains really follow.
        public static TEdge Choose(TNode n, int sel, char dir, bool noCrossover)
        {
            var e = n.Outs[sel];
            if (noCrossover && !AiMayUse(e))
                foreach (var o in n.Outs) if (!o.Crossover) return o;
            if (LineRules.WrongLine(e, dir))
                foreach (var o in n.Outs) if (!LineRules.WrongLine(o, dir)) return o;
            return e;
        }

        // True while any part of this train (front to rear) is on edge e.
        public bool OnEdge(TEdge e)
        {
            if (e == null) return false;
            float front = Odo, rear = Odo - Length;
            foreach (var seg in Trail)
            {
                if (seg.Edge != e) continue;
                if (front > seg.StartOdo - 0.01f && rear < seg.StartOdo + e.Length) return true;
            }
            return false;
        }

        // Puts the train back where a saved session left it.
        public void Restore(List<PathSeg> trail, float odo) { Trail = trail; Phys.Position = odo; Finished = false; }

        PathSeg SegAt(float odo)
        {
            for (int i = Trail.Count - 1; i >= 0; i--) if (Trail[i].StartOdo <= odo) return Trail[i];
            return Trail[0];
        }
        public void PointAt(float odo, out Vector3 pos, out Vector3 dir)
        {
            var s = SegAt(odo); float off = odo - s.StartOdo;
            pos = s.Edge.PosAt(off); dir = s.Edge.DirAt(off);
        }

        public void Update(float dt)
        {
            if (Finished) return;
            var mid = SegAt(Odo - Length * .5f);
            Phys.Step(dt, mid.Edge.Gradient / 1000f, mid.Edge.CurveR);
            if (Phys.Dir < 0) Retreat(); else Advance();
            while (Trail.Count > 2 && Trail[1].StartOdo < Odo - Length - TrailKeep) Trail.RemoveAt(0);
        }

        void Advance()
        {
            while (true)
            {
                var seg = FrontSeg;
                if (Odo - seg.StartOdo < seg.Edge.Length) return;
                float nodeOdo = seg.StartOdo + seg.Edge.Length;
                var n = seg.Edge.To; n.PassedOdo = nodeOdo;
                if (n.Outs.Count == 0)
                {
                    EndSpeed = Phys.Speed; Odo = nodeOdo; Phys.Speed = 0f;
                    Finished = true; EndKind = n.Type == "buffer" ? 2 : 1; return;
                }
                Trail.Add(new PathSeg { Edge = PickNext(n), StartOdo = nodeOdo });
            }
        }

        // v5.82: reverse running. The front backs up over the start of its edge (it is on the piece before again) and the rear backs onto the track behind;
        // when the remembered trail runs out, the piece of track that leads into the oldest edge is added in front of it.
        void Retreat()
        {
            for (int guard = 0; guard < 16; guard++)
            {
                while (Trail.Count > 1 && Odo < FrontSeg.StartOdo) Trail.RemoveAt(Trail.Count - 1);
                if (Odo - Length >= Trail[0].StartOdo) return;
                TEdge prev = PrevEdge != null ? PrevEdge(Trail[0].Edge) : null;
                if (prev == null || prev.Length < 0.5f)
                {
                    Odo = Trail[0].StartOdo + Length; Phys.Speed = 0f; BackStopped = true; return;      // no track behind: stop here
                }
                Trail.Insert(0, new PathSeg { Edge = prev, StartOdo = Trail[0].StartOdo - prev.Length });
            }
        }
    }
}
