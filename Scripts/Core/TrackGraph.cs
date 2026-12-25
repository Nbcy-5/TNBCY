using System.Collections.Generic;
using Godot;

namespace TNBCY
{
    public class TNode
    {
        public string Id = "", Name = "", Type = "plain";
        public Vector3 Pos;
        public List<TEdge> Outs = new List<TEdge>();
        public int Sel;                       // which outgoing edge the switch is set to
        public float PassedOdo = -1e9f;
        public bool IsSwitch { get { return Outs.Count > 1; } }

        // Name of position i of this switch: MAIN, CROSS (a crossover to the other main), LOOP or ROUTE n.
        public string PosLabel(int i)
        {
            if (i == 0) return "MAIN";
            if (i >= 0 && i < Outs.Count && Outs[i].Crossover) return "CROSS";
            return Outs.Count == 2 ? "LOOP" : "ROUTE " + (i + 1);
        }
        public string SelLabel { get { return PosLabel(Sel); } }
    }

    public class TEdge
    {
        public string Id = "";
        public TNode From, To;
        public List<Vector3> Pts = new List<Vector3>();
        public List<float> Cum = new List<float>();
        public List<Vector3> Tan = new List<Vector3>();
        public float Length, Gradient, CurveR, LimitKmh;   // Gradient in permil
        public float MaxY;                                   // DRAFT (raised track): the highest point of the edge above the ground (0 = flat on the ground, as every old edge is)
        public bool Turnout;                                 // loop line that diverges from / merges into a main line
        public float SkipStart, SkipEnd;                     // metres where the loop's inner rail would cross the main line (frog)
        public int InnerStart = 1, InnerEnd = 1;             // which rail of a turnout track is the inner one at the points / at the frog: +1 right, -1 left (+1 = loop on the left)
        // v5.29 (limits)
        public bool Virtual;                                 // hidden reverse-direction twin: same rails as Twin, opposite direction, never drawn, no masts
        public bool Crossover;                               // crossover between the Down and Up mains
        public TEdge Twin;                                   // the edge that shares these rails in the other direction
        public string BaseId = ""; public float BaseStart;   // the route-file edge this piece was cut from, and where on it this piece starts
        public char Dir = 'D';                               // direction of travel: 'D' = Down, 'U' = Up

        public void Finish()
        {
            Cum.Clear(); float c = 0f; Cum.Add(0f);
            for (int i = 1; i < Pts.Count; i++) { c += Pts[i].DistanceTo(Pts[i - 1]); Cum.Add(c); }
            Length = c;
            Tan.Clear();                       // smooth tangent at every point, so heading changes continuously along curves
            for (int i = 0; i < Pts.Count; i++)
            {
                Vector3 a = Pts[System.Math.Max(i - 1, 0)], b = Pts[System.Math.Min(i + 1, Pts.Count - 1)];
                Vector3 t = b - a; t.Y = 0f; Tan.Add(t.LengthSquared() < 1e-6f ? Vector3.Forward : t.Normalized());
            }
        }
        int Seg(float s)
        {
            int lo = 0, hi = Pts.Count - 2;
            while (lo < hi) { int mid = (lo + hi) / 2; if (s <= Cum[mid + 1]) hi = mid; else lo = mid + 1; }
            return lo;
        }
        public Vector3 PosAt(float s)
        {
            s = Mathf.Clamp(s, 0f, Length); int i = Seg(s);
            float l = Cum[i + 1] - Cum[i]; float u = l > 0.0001f ? (s - Cum[i]) / l : 0f;
            return Pts[i].Lerp(Pts[i + 1], u);
        }
        public Vector3 DirAt(float s)
        {
            s = Mathf.Clamp(s, 0f, Length); int i = Seg(s);
            float l = Cum[i + 1] - Cum[i]; float u = l > 0.0001f ? (s - Cum[i]) / l : 0f;
            Vector3 d = Tan[i].Lerp(Tan[i + 1], u); d.Y = 0f; return d.LengthSquared() < 1e-6f ? Tan[i] : d.Normalized();
        }
    }

    public class TSignal
    {
        public string Id = ""; public TEdge Edge; public float Offset, HoldSeconds, Timer;
        public bool Held, Red, Started, Passed;
        public bool Guard, Blocked;           // Guard = limit / crossover signal; Blocked = held red by the interlocking (opposing train on the track ahead)
        public char Dir = 'D';                // direction of travel this signal faces
        public bool Stop { get { return Red || Blocked; } }
        public int Aspect;                    // 0 green, 1 yellow, 2 red
    }
    public class TStation { public string Name = ""; public TEdge Edge; public float Offset, Dwell = 15f; public bool Done, Served, Stop = true; public string Side = "R"; }

    public class TrackGraph
    {
        public Dictionary<string, TNode> Nodes = new Dictionary<string, TNode>();
        public Dictionary<string, TEdge> Edges = new Dictionary<string, TEdge>();       // the drawn tracks (no hidden twins)
        public List<TEdge> AllEdges = new List<TEdge>();                                 // every edge, hidden twins included
        public Dictionary<string, TEdge> ById = new Dictionary<string, TEdge>();         // every edge by id
        public TEdge EdgeById(string id) { TEdge e; return id != null && ById.TryGetValue(id, out e) ? e : null; }
        public List<TNode> Switches = new List<TNode>();
        public List<TSignal> Signals = new List<TSignal>();
        public List<TStation> Stations = new List<TStation>();
        public Dictionary<TEdge, List<TSignal>> SigByEdge = new Dictionary<TEdge, List<TSignal>>();

        // First signal after (edge, offset) along the route the switches are currently set for.
        public TSignal NextSignal(TEdge e, float offset)
        {
            for (int hop = 0; hop < 10 && e != null; hop++)
            {
                List<TSignal> l;
                if (SigByEdge.TryGetValue(e, out l))
                    foreach (var s in l) if (s.Offset > offset + 0.5f) return s;
                e = e.To.Outs.Count > 0 ? e.To.Outs[e.To.Sel] : null; offset = -1f;
            }
            return null;
        }

        // 3-aspect colour light signalling: RED = stop, YELLOW = next signal is red (be ready to stop), GREEN = clear.
        public void UpdateAspects()
        {
            foreach (var s in Signals)
            {
                if (s.Stop) { s.Aspect = 2; continue; }
                var nx = NextSignal(s.Edge, s.Offset);
                s.Aspect = (nx != null && nx.Stop) ? 1 : 0;
            }
        }

        // Catmull-Rom smoothing so bends through "via" points are curves, not sharp corners.
        static List<Vector3> Smooth(List<Vector3> p)
        {
            if (p.Count < 3) return p;
            // v5.141: a via point almost on top of its neighbour made a small jog in the rails: leave it out
            var c = new List<Vector3> { p[0] };
            for (int i = 1; i < p.Count - 1; i++)
                if (p[i].DistanceTo(c[c.Count - 1]) >= 2f && p[i].DistanceTo(p[p.Count - 1]) >= 2f) c.Add(p[i]);
            c.Add(p[p.Count - 1]); p = c;
            var o = new List<Vector3>();
            for (int i = 0; i < p.Count - 1; i++)
            {
                Vector3 p0 = p[System.Math.Max(i - 1, 0)], p1 = p[i], p2 = p[i + 1], p3 = p[System.Math.Min(i + 2, p.Count - 1)];
                // v5.141: a much longer neighbouring step pushed the curve past its end and back again (the jog in the loop lines)
                float len = p1.DistanceTo(p2), d0 = p0.DistanceTo(p1), d3 = p3.DistanceTo(p2);
                if (d0 > 3f * len) p0 = p1 + (p0 - p1) * (len / d0);
                if (d3 > 3f * len) p3 = p2 + (p3 - p2) * (len / d3);
                int n = System.Math.Max(2, (int)(len / 5f));
                for (int k = 0; k < n; k++)
                {
                    float t = k / (float)n, t2 = t * t, t3 = t2 * t;
                    o.Add(0.5f * (2f * p1 + (p2 - p0) * t + (2f * p0 - 5f * p1 + 4f * p2 - p3) * t2 + (3f * p1 - p0 - 3f * p2 + p3) * t3));
                }
            }
            o.Add(p[p.Count - 1]); return o;
        }

        static float SideOf(Vector3 mainDir, Vector3 offset) { return new Vector3(-mainDir.Z, 0f, mainDir.X).Dot(offset); }

        // Direction of travel of an edge: given in the data (generated edges), else from its name (d... = Down, u... = Up), else from the way it runs.
        static char DirOf(EdgeSpec es, TEdge e)
        {
            if (!string.IsNullOrEmpty(es.dir)) return es.dir[0] == 'U' || es.dir[0] == 'u' ? 'U' : 'D';
            char c = es.id.Length > 0 ? es.id[0] : ' ';
            if (c == 'd' || c == 'D') return 'D';
            if (c == 'u' || c == 'U') return 'U';
            return e.To.Pos.Z < e.From.Pos.Z ? 'D' : 'U';
        }

        public static TrackGraph Build(NetworkSpec n)
        {
            var g = new TrackGraph();
            foreach (var ns in n.nodes)
                g.Nodes[ns.id] = new TNode { Id = ns.id, Type = ns.type ?? "plain", Pos = new Vector3(ns.x, MalkajgiriRaise.NodeHeight(ns.id), ns.z) };   // v5.192: raised Malkajgiri junctions
            foreach (var es in n.edges)
            {
                if (!g.Nodes.ContainsKey(es.fromNode) || !g.Nodes.ContainsKey(es.toNode)) { GD.PrintErr("Edge " + es.id + " uses unknown node"); continue; }
                var e = new TEdge { Turnout = !string.IsNullOrEmpty(es.turnout), Id = es.id, From = g.Nodes[es.fromNode], To = g.Nodes[es.toNode], Gradient = es.gradientPermil, CurveR = es.curveRadiusM, LimitKmh = es.speedLimitKmh,
                    Virtual = es.virt, Crossover = es.crossover, BaseId = string.IsNullOrEmpty(es.baseId) ? es.id : es.baseId, BaseStart = es.baseStart };
                var pts = new List<Vector3> { e.From.Pos };
                // DRAFT (raised track): a via point may carry a third number, its height above the ground in metres: [x, z, y]. Old via points have two numbers = height 0.
                if (es.via != null) foreach (var v in es.via) pts.Add(new Vector3(v[0], v.Count > 2 ? v[2] : 0f, v[1]));
                pts.Add(e.To.Pos);
                e.Pts = Smooth(pts); e.Finish();
                foreach (var q in e.Pts) if (q.Y > e.MaxY) e.MaxY = q.Y;
                e.Dir = DirOf(es, e);
                e.From.Outs.Add(e); g.AllEdges.Add(e); g.ById[es.id] = e;
                if (!e.Virtual) g.Edges[es.id] = e;
            }
            foreach (var es in n.edges)                          // pair every hidden twin with the real piece it shares its rails with
            {
                TEdge v, r;
                if (es.virt && !string.IsNullOrEmpty(es.twinOf) && g.ById.TryGetValue(es.id, out v) && g.ById.TryGetValue(es.twinOf, out r)) { v.Twin = r; r.Twin = v; }
            }
            foreach (var e in g.AllEdges)
            {
                if (!e.Turnout) continue;
                if (e.From.Outs.Count > 1)                       // diverging end: find where it clears the main line by one gauge
                {
                    var m = e.From.Outs[0];
                    for (float t = 2f; t < System.Math.Min(80f, System.Math.Min(e.Length, m.Length)); t += .5f)
                        if (e.PosAt(t).DistanceTo(m.PosAt(t)) >= 1.75f) { e.SkipStart = t; break; }
                    float ts = e.SkipStart > 0f ? e.SkipStart : System.Math.Min(10f, System.Math.Min(e.Length, m.Length));
                    e.InnerStart = SideOf(m.DirAt(ts), e.PosAt(ts) - m.PosAt(ts)) > 0f ? -1 : 1;     // loop on the right of its main = inner rail is the left one
                }
                foreach (var m in g.AllEdges)                    // merging end
                    if (!m.Turnout && m.To == e.To && m != e)
                        for (float t = 2f; t < System.Math.Min(80f, System.Math.Min(e.Length, m.Length)); t += .5f)
                            if (e.PosAt(e.Length - t).DistanceTo(m.PosAt(m.Length - t)) >= 1.75f)
                            {
                                e.SkipEnd = t;
                                e.InnerEnd = SideOf(m.DirAt(m.Length - t), e.PosAt(e.Length - t) - m.PosAt(m.Length - t)) > 0f ? -1 : 1;
                                break;
                            }
            }
            int k = 1;
            foreach (var ns in n.nodes)
            {
                var nd = g.Nodes[ns.id];
                if (nd.IsSwitch) { nd.Name = "SW" + k; k++; g.Switches.Add(nd); }
            }
            foreach (var s in n.signals)
            {
                TEdge se;
                if (!g.ById.TryGetValue(s.edge, out se)) continue;
                g.Signals.Add(new TSignal { Id = s.id, Edge = se, Offset = s.offsetM, Held = s.held, HoldSeconds = s.holdSeconds, Red = s.held, Guard = s.guard,
                    Dir = string.IsNullOrEmpty(s.dir) ? se.Dir : (s.dir[0] == 'U' || s.dir[0] == 'u' ? 'U' : 'D') });
            }
            foreach (var s in n.stations)
            {
                TEdge stationEdge;
                if (!g.ById.TryGetValue(s.edge, out stationEdge)) continue; // include hidden reverse twins so both directions can stop at the same platforms
                g.Stations.Add(new TStation { Name = s.name, Edge = stationEdge, Offset = s.offsetM, Stop = s.stop, Side = s.side ?? "R", Dwell = s.dwellS });
            }
            foreach (var sg in g.Signals)
            {
                List<TSignal> l;
                if (!g.SigByEdge.TryGetValue(sg.Edge, out l)) { l = new List<TSignal>(); g.SigByEdge[sg.Edge] = l; }
                l.Add(sg);
            }
            foreach (var l in g.SigByEdge.Values) l.Sort((a, b) => a.Offset.CompareTo(b.Offset));
            g.UpdateAspects();
            return g;
        }
    }
}
