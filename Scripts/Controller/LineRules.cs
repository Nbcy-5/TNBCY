using Godot;
using System.Collections.Generic;

namespace TNBCY
{
    // v5.84: the way from a train to its own line, over any switch positions.
    public sealed class LinePath
    {
        public List<TNode> Nodes = new List<TNode>();      // the switches on the way ...
        public List<int> Sels = new List<int>();           // ... the position each must be in
        public List<float> Dist = new List<float>();       // ... and how far ahead each one is (metres from the front of the train)
    }

    // v5.84: one rule for every train - a Down train belongs on the Down line, an Up train on the Up line.
    // The line an edge lies on is told by the rails it uses (a hidden reverse twin shares the rails of its real edge):
    //   Up line   = u1.. u16, the Up loops (ul_...) and the Up link into Secunderabad (sk_up_link)
    //   Down line = d1.. d17, the Down loops (dl_...) and the Down link out of Secunderabad (sk_down_link)
    // The station tracks (platforms, throat, crossovers) belong to neither line: trains pass through them in both directions.
    public static class LineRules
    {
        static string Rails(TEdge e) { return e.Virtual && e.Twin != null ? e.Twin.Id : e.Id; }
        static bool Digit(string s, int i) { return s.Length > i && s[i] >= '0' && s[i] <= '9'; }
        static bool Starts(string s, string p) { return s.StartsWith(p, System.StringComparison.Ordinal); }

        public static bool IsUpLine(TEdge e)
        {
            if (e == null || e.Crossover) return false;
            string r = Rails(e);
            if (r == "sk_up_link" || Starts(r, "ul_")) return true;
            return r.Length > 1 && r[0] == 'u' && Digit(r, 1) && !(r == "u17" || Starts(r, "u17~"));
        }

        public static bool IsDownLine(TEdge e)
        {
            if (e == null || e.Crossover) return false;
            string r = Rails(e);
            if (r == "sk_down_link" || Starts(r, "dl_")) return true;
            return r.Length > 1 && r[0] == 'd' && Digit(r, 1) && !(r == "d0" || Starts(r, "d0~"));
        }

        // the edge is on the other line for a train running in direction dir ('D' or 'U')
        public static bool WrongLine(TEdge e, char dir) { return dir == 'D' ? IsUpLine(e) : (dir == 'U' ? IsDownLine(e) : false); }

        // the edge is on the train's own line
        public static bool OwnLine(TEdge e, char dir) { return dir == 'D' ? IsDownLine(e) : (dir == 'U' ? IsUpLine(e) : false); }

        sealed class Step { public TEdge Edge; public Step Prev; public TNode Node; public int Out; public float Dist; }

        // The shortest way from the front of train t to its own line, over any switch positions and never over the other line. Null when there is none.
        public static LinePath FindToLine(Train t, char dir)
        {
            var start = t.FrontSeg.Edge;
            var open = new List<Step> { new Step { Edge = start, Dist = System.Math.Max(0f, start.Length - t.FrontOffset) } };
            var done = new HashSet<TEdge>();
            int guard = 0;
            while (open.Count > 0 && guard++ < 600)
            {
                int bi = 0;
                for (int i = 1; i < open.Count; i++) if (open[i].Dist < open[bi].Dist) bi = i;
                var cur = open[bi]; open.RemoveAt(bi);
                if (!done.Add(cur.Edge)) continue;
                if (cur.Prev != null && OwnLine(cur.Edge, dir)) return Build(cur);
                if (cur.Dist > 5000f) continue;
                var n = cur.Edge.To;
                for (int i = 0; i < n.Outs.Count; i++)
                {
                    var o = n.Outs[i];
                    if (done.Contains(o) || WrongLine(o, dir)) continue;
                    open.Add(new Step { Edge = o, Prev = cur, Node = n, Out = i, Dist = cur.Dist + o.Length });
                }
            }
            return null;
        }

        static LinePath Build(Step goal)
        {
            var rev = new List<Step>();
            for (var s = goal; s != null && s.Prev != null; s = s.Prev) rev.Add(s);
            var p = new LinePath();
            for (int i = rev.Count - 1; i >= 0; i--)
            {
                var st = rev[i];
                if (st.Node.Outs.Count < 2) continue;
                p.Nodes.Add(st.Node); p.Sels.Add(st.Out); p.Dist.Add(st.Prev.Dist);
            }
            return p;
        }
    }
}
