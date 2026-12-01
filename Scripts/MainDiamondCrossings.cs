using Godot;
using System.Collections.Generic;
using System.Text.Json;

namespace TNBCY
{
    // MainDiamondCrossings.cs - v5.78: diamond crossings (two tracks crossing flat, no switch between them).
    //
    // A diamond is drawn automatically wherever two physical tracks cross at the same height without meeting at a junction:
    //  - a crossover crossing another track (called from RTCrossoverFrogs in MainRealTrack.cs), and
    //  - two ordinary tracks that cross each other (RTPlainCrossings below).
    // For future routes, a diamond can also be placed by hand in Data/diamonds.json:
    //   { "diamonds": [ { "a": "edgeId", "aOffsetM": 500, "b": "otherEdgeId", "bOffsetM": 520 } ] }
    // aOffsetM / bOffsetM are the distances along each edge to where the two centre lines cross.
    // Each diamond gets four cast crossings (one where each rail of one track meets each rail of the other),
    // flush with the rail heads, and check rails on both tracks. Everything is inside try/catch: a fault leaves the diamond out.
    public partial class Main
    {
        public class DiamondData { public string a = "", b = ""; public float aOffsetM, bOffsetM; }
        public class DiamondFile { public List<DiamondData> diamonds = new List<DiamondData>(); }

        const float DiamondMinSin = 0.08f;                                   // flatter than about 4.6 degrees: keep the old single frog
        readonly HashSet<string> rtDiamondKeys = new HashSet<string>();      // one diamond per crossing point, whichever pass finds it first

        void RTDiamond(TEdge a, float sa, TEdge b, float sb)
        {
            Vector3 pa = a.PosAt(sa), pb = b.PosAt(sb);
            string key = Mathf.RoundToInt(pa.X) + "|" + Mathf.RoundToInt(pa.Z);
            if (!rtDiamondKeys.Add(key)) return;
            Vector3 da = a.DirAt(sa), db = b.DirAt(sb);
            da.Y = 0f; db.Y = 0f;
            if (da.LengthSquared() < 1e-6f || db.LengthSquared() < 1e-6f) return;
            da = da.Normalized(); db = db.Normalized();
            float den = da.X * db.Z - da.Z * db.X;
            if (Mathf.Abs(den) < DiamondMinSin) { RTAddFrog(a, sa, b, sb); return; }
            Vector3 ra = Right(da), rb = Right(db);
            var cast = Mat(new Color(.30f, .28f, .27f));
            for (int i = -1; i <= 1; i += 2)
                for (int j = -1; j <= 1; j += 2)
                {
                    Vector3 qa = pa + ra * (i * RailG), qb = pb + rb * (j * RailG);
                    Vector3 w = qb - qa;
                    float t = (w.X * db.Z - w.Z * db.X) / den;      // where rail i of track a meets rail j of track b
                    Vector3 x = qa + da * t;
                    x.Y = pa.Y;
                    Vector3 at = x + Vector3.Up * .538f;            // flush with the rail heads (top at 0.616 m)
                    Box(this, at, Basis.LookingAt(da, Vector3.Up), new Vector3(.22f, .156f, 2.4f), cast);
                    Box(this, at, Basis.LookingAt(db, Vector3.Up), new Vector3(.22f, .156f, 2.4f), cast);
                }
            for (int k = -1; k <= 1; k += 2) { CheckRail(a, sa, k * RailG); CheckRail(b, sb, k * RailG); }
        }

        // Two ordinary tracks (not crossovers, not turnouts, not hidden twins) that cross without sharing a node.
        void RTPlainCrossings()
        {
            if (sc == null || sc.Graph == null) return;
            var edges = new List<TEdge>(sc.Graph.Edges.Values);
            int count = 0;
            for (int i = 0; i < edges.Count; i++)
            {
                TEdge e = edges[i];
                if (e == null || e.Virtual || e.Crossover || e.Turnout || e.Pts.Count < 2) continue;
                for (int j = i + 1; j < edges.Count; j++)
                {
                    TEdge m = edges[j];
                    if (m == null || m.Virtual || m.Crossover || m.Turnout || m.Pts.Count < 2 || m.BaseId == e.BaseId) continue;
                    if (e.From == m.From || e.From == m.To || e.To == m.From || e.To == m.To) continue;      // they meet at a node: a junction, not a diamond
                    for (int a = 0; a + 1 < e.Pts.Count; a++)
                    {
                        Vector3 a0 = e.Pts[a], a1 = e.Pts[a + 1]; float aLen = a0.DistanceTo(a1);
                        if (aLen < 0.1f) continue;
                        for (int b = 0; b + 1 < m.Pts.Count; b++)
                        {
                            float ta, tb; Vector3 b0 = m.Pts[b], b1 = m.Pts[b + 1];
                            if (!RTSegmentCrossing(a0, a1, b0, b1, out ta, out tb)) continue;
                            float se = e.Cum[a] + ta * aLen;
                            float sm = m.Cum[b] + tb * b0.DistanceTo(b1);
                            if (se < 18f || e.Length - se < 18f || sm < 18f || m.Length - sm < 18f) continue;
                            Vector3 pe = e.PosAt(se), pm = m.PosAt(sm);
                            if (pe.DistanceTo(pm) > 0.75f) continue;                                      // different heights: a bridge, not a crossing
                            Vector3 de = e.DirAt(se), dm = m.DirAt(sm);
                            if (Mathf.Abs(de.X * dm.Z - de.Z * dm.X) < 0.10f) continue;
                            RTDiamond(e, se, m, sm); count++;
                        }
                    }
                }
            }
            GD.Print("Diamond crossings between ordinary tracks: " + count);
        }

        // Diamonds placed by hand in Data/diamonds.json (for routes added later).
        void RTDataDiamonds()
        {
            if (sc == null || sc.Graph == null) return;
            DiamondFile file;
            try
            {
                if (!Godot.FileAccess.FileExists("res://Data/diamonds.json")) return;
                using var f = Godot.FileAccess.Open("res://Data/diamonds.json", Godot.FileAccess.ModeFlags.Read);
                file = JsonSerializer.Deserialize<DiamondFile>(f.GetAsText(), new JsonSerializerOptions { IncludeFields = true });
            }
            catch (System.Exception ex) { GD.PrintErr("diamonds.json not read: " + ex.Message); return; }
            if (file == null || file.diamonds == null) return;
            int count = 0;
            foreach (var d in file.diamonds)
            {
                TEdge a, b;
                if (d == null || !sc.Graph.Edges.TryGetValue(d.a, out a) || !sc.Graph.Edges.TryGetValue(d.b, out b)) { GD.PrintErr("Diamond skipped: unknown track id"); continue; }
                RTDiamond(a, Mathf.Clamp(d.aOffsetM, 0f, a.Length), b, Mathf.Clamp(d.bOffsetM, 0f, b.Length)); count++;
            }
            GD.Print("Diamond crossings from diamonds.json: " + count);
        }
    }
}
