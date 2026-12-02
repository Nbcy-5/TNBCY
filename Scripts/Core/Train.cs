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
        public bool NoCrossover;                                            // v5.29: the computer-driven train normally avoids crossovers
        public char AssignedDirection { get; private set; }                  // D or U for this service leg; independent of cab/reverser position
        public bool DirectionBlocked { get; private set; }                  // true only when movement is held at an invalid junction
        public TNode DirectionBlockedNode { get; private set; }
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
            AssignedDirection = startEdge != null ? char.ToUpperInvariant(startEdge.Dir) : '\0';
            if (AssignedDirection != 'D' && AssignedDirection != 'U') AssignedDirection = '\0';
            Phys = new TrainPhysics(spec); float off = 0f;
            foreach (var v in spec.vehicles)
                for (int i = 0; i < System.Math.Max(1, v.count); i++)
                { Cars.Add(new Car { Spec = v, Offset = off, Length = v.lengthM }); off += v.lengthM; }
            Trail.Add(new PathSeg { Edge = startEdge, StartOdo = 0f });
            Odo = Mathf.Max(startOffset, Length + 2f);
        }

        // Change direction only when a new service leg is deliberately assigned (for example, a
        // terminal turnback). The physical reverser used for backing up must not change this value.
        public bool SetAssignedDirection(char direction)
        {
            direction = char.ToUpperInvariant(direction);
            if (direction != 'D' && direction != 'U') return false;
            AssignedDirection = direction;
            DirectionBlocked = false;
            DirectionBlockedNode = null;
            return true;
        }

        public bool IsDirectionBlockedAt(TNode node)
        {
            return DirectionBlocked && DirectionBlockedNode == node;
        }

        bool DirectionMatches(TEdge edge)
        {
            return edge != null && (AssignedDirection != 'D' && AssignedDirection != 'U' || edge.Dir == AssignedDirection);
        }

        // The edge this train takes out of node n: the interlocking's switch setting, constrained by
        // the assigned service direction. A direction mismatch is held at the node, never silently routed.
        public TEdge PickNext(TNode n)
        {
            if (n == null || n.Outs.Count == 0) return null;
            var e = n.Outs[n.Sel >= 0 && n.Sel < n.Outs.Count ? n.Sel : 0];
            if (NoCrossover && e.Crossover && !e.Id.StartsWith("xo_SK_") && !e.Id.StartsWith("r~xo_SK_"))
            {
                TEdge alternative = null;
                foreach (var o in n.Outs)
                {
                    if (o.Crossover) continue;
                    if (alternative == null) alternative = o;
                    if (DirectionMatches(o)) { alternative = o; break; }
                }
                if (alternative != null) e = alternative; // retain the original fallback if no straight edge exists
            }
            return DirectionMatches(e) ? e : null;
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
                TEdge next = PickNext(n);
                if (next == null)
                {
                    // Hold at the junction. The dispatcher may correct this train's switch route here;
                    // no null path segment is added and the assigned service direction is preserved.
                    DirectionBlocked = AssignedDirection == 'D' || AssignedDirection == 'U';
                    DirectionBlockedNode = DirectionBlocked ? n : null;
                    EndSpeed = Phys.Speed;
                    Odo = nodeOdo;
                    Phys.Speed = 0f;
                    Phys.Throttle = 0f;
                    Phys.BrakeHandle = 1f;
                    return;
                }
                DirectionBlocked = false;
                DirectionBlockedNode = null;
                Trail.Add(new PathSeg { Edge = next, StartOdo = nodeOdo });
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
