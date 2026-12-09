using System.Collections.Generic;
using System.Text.Json;
using Godot;

namespace TNBCY
{
    // Diamonds.cs - v5.79: diamond crossings (two tracks crossing flat, no switch between them), as game rules.
    // The drawing is in MainDiamondCrossings.cs; this file finds the crossings and runs the crossing lock.

    // A hand-placed diamond in Data/diamonds.json: { "diamonds": [ { "a": "edgeId", "aOffsetM": 500, "b": "otherEdgeId", "bOffsetM": 520 } ] }
    // aOffsetM / bOffsetM are the distances along each edge to the point where the two centre lines cross.
    public class DiamondEntry { public string a = "", b = ""; public float aOffsetM, bOffsetM; }
    public class DiamondList { public List<DiamondEntry> diamonds = new List<DiamondEntry>(); }

    // A diamond by track id, so it can be looked up again after the track graph is rebuilt.
    public class DiamondRef { public string A = "", B = ""; public float AOff, BOff; }

    public class Diamond
    {
        public const float Zone = 14f;       // half-length of the shared crossing zone along each track (metres)
        public const float Reserve = 150f;   // a train this close to the crossing has claimed it
        public TEdge A, B;                   // the two tracks (real edges)
        public float AOff, BOff;             // distance along each edge to the crossing point
        public bool[] Blocked = new bool[2]; // Blocked[g]: the guard signals on the approaches of track g must show red

        public TEdge EdgeOf(int g) { return g == 0 ? A : B; }
        public float OffOf(int g) { return g == 0 ? AOff : BOff; }

        // 0 or 1 when e is that track or its hidden reverse twin (same rails, other direction); -1 otherwise.
        // offset: where the crossing lies along e, in e's own direction of travel.
        public int GroupOf(TEdge e, out float offset)
        {
            offset = 0f;
            if (e == null) return -1;
            for (int g = 0; g < 2; g++)
            {
                var m = EdgeOf(g);
                if (e == m) { offset = OffOf(g); return g; }
                if (m.Twin != null && e == m.Twin) { offset = m.Length - OffOf(g); return g; }
            }
            return -1;
        }

        // 0 when any part of the train is on the crossing zone of track g, the distance to the zone while it is still approaching on that track, a huge number otherwise.
        float TrainDistance(Train t, int g)
        {
            float best = 1e9f;
            var m = EdgeOf(g);
            for (int k = 0; k < 2; k++)
            {
                TEdge e = k == 0 ? m : m.Twin;
                if (e == null) continue;
                float off = k == 0 ? OffOf(g) : m.Length - OffOf(g);
                foreach (var seg in t.Trail)
                {
                    if (seg.Edge != e) continue;
                    float front = t.Odo - seg.StartOdo, rear = front - t.Length;
                    if (front < 0f || rear > e.Length) continue;           // this part of the trail is not under the train
                    float zs = off - Zone, ze = off + Zone;
                    if (front >= zs && rear <= ze) return 0f;              // on the crossing
                    if (front < zs && seg == t.FrontSeg) best = Mathf.Min(best, zs - front);   // still approaching it on this edge
                }
            }
            return best;
        }

        // Called every step. A train on the crossing blocks the other track; when trains of both tracks are close, the nearer one has the crossing.
        public void Update(IEnumerable<Train> trains)
        {
            float d0 = 1e9f, d1 = 1e9f;
            foreach (var t in trains)
            {
                if (t == null || t.Finished) continue;
                d0 = Mathf.Min(d0, TrainDistance(t, 0));
                d1 = Mathf.Min(d1, TrainDistance(t, 1));
            }
            Blocked[0] = false; Blocked[1] = false;
            bool in0 = d0 <= 0f, in1 = d1 <= 0f;
            if (in0 || in1) { Blocked[0] = in1; Blocked[1] = in0; if (in0 && in1) { Blocked[0] = true; Blocked[1] = true; } return; }
            if (d0 < Reserve && d1 < Reserve) { if (d0 <= d1) Blocked[1] = true; else Blocked[0] = true; }
        }
    }

    public static class DiamondFinder
    {
        struct Bounds2 { public float MinX, MaxX, MinZ, MaxZ; }

        static Bounds2 BoundsOf(TEdge e)
        {
            var b = new Bounds2 { MinX = 1e9f, MaxX = -1e9f, MinZ = 1e9f, MaxZ = -1e9f };
            foreach (var p in e.Pts)
            {
                if (p.X < b.MinX) b.MinX = p.X;
                if (p.X > b.MaxX) b.MaxX = p.X;
                if (p.Z < b.MinZ) b.MinZ = p.Z;
                if (p.Z > b.MaxZ) b.MaxZ = p.Z;
            }
            return b;
        }

        static bool Overlap(Bounds2 a, Bounds2 b)
        {
            return a.MinX <= b.MaxX + 1f && b.MinX <= a.MaxX + 1f && a.MinZ <= b.MaxZ + 1f && b.MinZ <= a.MaxZ + 1f;
        }

        static float Cross2(float ax, float az, float bx, float bz) { return ax * bz - az * bx; }

        static bool SegmentCrossing(Vector3 a, Vector3 b, Vector3 c, Vector3 d, out float ta, out float tb)
        {
            float rx = b.X - a.X, rz = b.Z - a.Z, vx = d.X - c.X, vz = d.Z - c.Z;
            float den = Cross2(rx, rz, vx, vz);
            ta = 0f; tb = 0f;
            if (Mathf.Abs(den) < 0.0001f) return false;
            float qx = c.X - a.X, qz = c.Z - a.Z;
            ta = Cross2(qx, qz, vx, vz) / den;
            tb = Cross2(qx, qz, rx, rz) / den;
            return ta >= 0f && ta <= 1f && tb >= 0f && tb <= 1f;
        }

        static string KeyOf(Vector3 p) { return Mathf.RoundToInt(p.X) + "|" + Mathf.RoundToInt(p.Z); }

        // Every flat crossing between real tracks: a crossover crossing any other track, two ordinary tracks crossing, and the diamonds in Data/diamonds.json.
        // Turnouts and tracks that meet at a node are junctions, not diamonds. A crossing at a different height (a bridge) is left out.
        public static List<Diamond> Find(TrackGraph g)
        {
            var list = new List<Diamond>();
            var seen = new HashSet<string>();
            var edges = new List<TEdge>(g.Edges.Values);
            var box = new Dictionary<TEdge, Bounds2>();
            foreach (var e in edges) if (e != null && e.Pts.Count >= 2) box[e] = BoundsOf(e);
            for (int i = 0; i < edges.Count; i++)
            {
                TEdge e = edges[i];
                if (e == null || e.Virtual || e.Pts.Count < 2) continue;
                for (int j = 0; j < edges.Count; j++)
                {
                    TEdge m = edges[j];
                    if (m == null || m == e || m.Virtual || m.Pts.Count < 2 || m.BaseId == e.BaseId) continue;
                    if (e.Crossover || m.Crossover)
                    {
                        if (!e.Crossover) continue;                                                // the crossover is always the first track of the pair
                        if (m.Crossover && string.CompareOrdinal(m.Id, e.Id) < 0) continue;       // two crossovers: count the pair once
                    }
                    else
                    {
                        if (j < i) continue;
                        if (e.Turnout || m.Turnout) continue;
                        if (e.From == m.From || e.From == m.To || e.To == m.From || e.To == m.To) continue;
                    }
                    if (!Overlap(box[e], box[m])) continue;
                    Scan(e, m, list, seen);
                }
            }
            try { AddFromData(g, list, seen); } catch (System.Exception ex) { GD.PrintErr("diamonds.json not applied: " + ex.Message); }
            return list;
        }

        static void Scan(TEdge e, TEdge m, List<Diamond> list, HashSet<string> seen)
        {
            for (int a = 0; a + 1 < e.Pts.Count; a++)
            {
                Vector3 a0 = e.Pts[a], a1 = e.Pts[a + 1]; float aLen = a0.DistanceTo(a1);
                if (aLen < 0.1f) continue;
                for (int b = 0; b + 1 < m.Pts.Count; b++)
                {
                    float ta, tb; Vector3 b0 = m.Pts[b], b1 = m.Pts[b + 1];
                    if (!SegmentCrossing(a0, a1, b0, b1, out ta, out tb)) continue;
                    float se = e.Cum[a] + ta * aLen;
                    float sm = m.Cum[b] + tb * b0.DistanceTo(b1);
                    if (se < 18f || e.Length - se < 18f || sm < 18f || m.Length - sm < 18f) continue;
                    Vector3 pe = e.PosAt(se), pm = m.PosAt(sm);
                    if (pe.DistanceTo(pm) > 0.75f) continue;                                      // different heights: a bridge, not a crossing
                    Vector3 de = e.DirAt(se), dm = m.DirAt(sm);
                    if (Mathf.Abs(de.X * dm.Z - de.Z * dm.X) < 0.10f) continue;                   // flatter than about 6 degrees: no diamond
                    if (!seen.Add(KeyOf(pe))) continue;
                    list.Add(new Diamond { A = e, AOff = se, B = m, BOff = sm });
                }
            }
        }

        static void AddFromData(TrackGraph g, List<Diamond> list, HashSet<string> seen)
        {
            DiamondList file;
            try
            {
                if (!Godot.FileAccess.FileExists("res://Data/diamonds.json")) return;
                using var f = Godot.FileAccess.Open("res://Data/diamonds.json", Godot.FileAccess.ModeFlags.Read);
                file = JsonSerializer.Deserialize<DiamondList>(f.GetAsText(), new JsonSerializerOptions { IncludeFields = true });
            }
            catch (System.Exception ex) { GD.PrintErr("diamonds.json not read: " + ex.Message); return; }
            if (file == null || file.diamonds == null) return;
            foreach (var d in file.diamonds)
            {
                TEdge ea, eb;
                if (d == null || !g.Edges.TryGetValue(d.a, out ea) || !g.Edges.TryGetValue(d.b, out eb)) { GD.PrintErr("Diamond skipped: unknown track id"); continue; }
                float sa = Mathf.Clamp(d.aOffsetM, 0f, ea.Length), sb = Mathf.Clamp(d.bOffsetM, 0f, eb.Length);
                if (!seen.Add(KeyOf(ea.PosAt(sa)))) continue;
                list.Add(new Diamond { A = ea, AOff = sa, B = eb, BOff = sb });
            }
        }
    }
}
