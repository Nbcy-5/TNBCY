using Godot;
using System.Collections.Generic;

namespace TNBCY
{
    // MainDiamondCrossings.cs - diamond crossings (two tracks crossing flat, no switch between them), drawn.
    // The crossings themselves are found in Core/Diamonds.cs (DiamondFinder), which also runs the crossing lock; this file only draws them.
    //
    // Each diamond is drawn at its four crossing points (one where each rail of one track meets each rail of the other):
    //  - a cast crossing: two tapered leaves (the noses) crossing in an X, flush with the rail heads,
    //  - wing rails on every arm, with a flangeway beside the through rail and flared ends,
    //  - check rails on both tracks (CheckRail).
    // v5.85: all the cast iron is rusty (patchy dark brown and orange rust, dull, not shiny) - see MainRustIron.cs. It was grey before.
    // The whole diamond is one mesh. For future routes a diamond can be placed by hand in Data/diamonds.json (see Core/Diamonds.cs).
    // Everything is inside try/catch at the call: a fault leaves a diamond out.
    public partial class Main
    {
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
            float spacing = 2f * RailG / Mathf.Abs(den);                    // distance between the crossing points along one rail
            float leaf = Mathf.Min(2.0f, spacing * .45f);                   // half-length of each cast leaf
            float wing = Mathf.Min(3.4f, spacing * .5f - 1.0f);             // how far the wing rails run from the crossing point
            var st = new SurfaceTool(); st.Begin(Mesh.PrimitiveType.Triangles);
            for (int i = -1; i <= 1; i += 2)
                for (int j = -1; j <= 1; j += 2)
                {
                    Vector3 qa = pa + ra * (i * RailG), qb = pb + rb * (j * RailG);
                    Vector3 w = qb - qa;
                    float t = (w.X * db.Z - w.Z * db.X) / den;      // where rail i of track a meets rail j of track b
                    Vector3 x = qa + da * t;
                    x.Y = pa.Y;
                    RTDiamondLeaf(st, x, da, leaf);
                    RTDiamondLeaf(st, x, db, leaf);
                    if (wing > leaf * .8f + .5f)
                    {
                        RTDiamondWings(st, x, da, leaf * .8f, wing);
                        RTDiamondWings(st, x, db, leaf * .8f, wing);
                    }
                }
            AddChild(new MeshInstance3D { Mesh = st.Commit(), MaterialOverride = RTRustMaterial() });
            for (int k = -1; k <= 1; k += 2) { CheckRail(a, sa, k * RailG); CheckRail(b, sb, k * RailG); }
        }

        // One cast leaf: a tapered nose along d, centred on x, with a rusty top flush with the rail heads and darker rusty sides.
        static void RTDiamondLeaf(SurfaceTool st, Vector3 x, Vector3 d, float len)
        {
            const float top = .44f + .172f + .004f, bot = .44f + .02f;
            Vector3 n = new Vector3(-d.Z, 0f, d.X), up = Vector3.Up;
            float[] t = { -len, -.45f * len, 0f, .45f * len, len };
            float[] w = { .02f, .075f, .095f, .075f, .02f };
            var pts = new List<Vector3>();
            for (int i = 0; i < 5; i++) { Vector3 p = x + d * t[i] - n * w[i]; pts.Add(new Vector3(p.X, x.Y + top, p.Z)); }
            for (int i = 4; i >= 0; i--) { Vector3 p = x + d * t[i] + n * w[i]; pts.Add(new Vector3(p.X, x.Y + top, p.Z)); }
            for (int i = 1; i < pts.Count - 1; i++) RTTriRust(st, pts[0], pts[i], pts[i + 1], up, 0);
            Vector3 ctr = new Vector3(x.X, x.Y + (top + bot) * .5f, x.Z);
            for (int i = 0; i < pts.Count; i++)
            {
                Vector3 pa = pts[i], pb = pts[(i + 1) % pts.Count];
                Vector3 pa0 = new Vector3(pa.X, x.Y + bot, pa.Z), pb0 = new Vector3(pb.X, x.Y + bot, pb.Z);
                Vector3 nn = (pb - pa).Cross(up).Normalized();
                if (nn.Dot((pa + pb) * .5f - ctr) < 0f) nn = -nn;
                RTTriRust(st, pa, pb, pb0, nn, 1); RTTriRust(st, pa, pb0, pa0, nn, 1);
            }
        }

        // Wing rails along both arms of the direction d: a flangeway (0.125 m) beside the through rail, flaring out to 0.24 m at the far end.
        static void RTDiamondWings(SurfaceTool st, Vector3 x, Vector3 d, float from, float to)
        {
            Vector3 n = new Vector3(-d.Z, 0f, d.X);
            for (int s = -1; s <= 1; s += 2)
                for (int k = -1; k <= 1; k += 2)
                {
                    Vector3 p0 = x + d * (s * from) + n * (k * .125f);
                    Vector3 p1 = x + d * (s * to) + n * (k * .125f);
                    Vector3 p2 = x + d * (s * (to + .8f)) + n * (k * .24f);
                    RTDiamondBar(st, p0, p1);
                    RTDiamondBar(st, p1, p2);
                }
        }

        // A thin rusty iron rail section from p to q, its top flush with the rail heads.
        static void RTDiamondBar(SurfaceTool st, Vector3 p, Vector3 q)
        {
            const float top = .44f + .172f + .004f, bot = .44f + .02f, hw = .035f;
            Vector3 d = q - p; d.Y = 0f;
            if (d.LengthSquared() < 1e-6f) return;
            d = d.Normalized();
            Vector3 n = new Vector3(-d.Z, 0f, d.X) * hw, up = Vector3.Up;
            Vector3 pl = p - n, pr = p + n, ql = q - n, qr = q + n;
            Vector3 a = new Vector3(pl.X, p.Y + top, pl.Z), b = new Vector3(pr.X, p.Y + top, pr.Z);
            Vector3 c = new Vector3(qr.X, p.Y + top, qr.Z), e = new Vector3(ql.X, p.Y + top, ql.Z);
            Vector3 a0 = new Vector3(pl.X, p.Y + bot, pl.Z), b0 = new Vector3(pr.X, p.Y + bot, pr.Z);
            Vector3 c0 = new Vector3(qr.X, p.Y + bot, qr.Z), e0 = new Vector3(ql.X, p.Y + bot, ql.Z);
            RTTriRust(st, a, b, c, up, 2); RTTriRust(st, a, c, e, up, 2);
            Vector3 nl = -n.Normalized(), nr = n.Normalized();
            RTTriRust(st, a, e, e0, nl, 2); RTTriRust(st, a, e0, a0, nl, 2);
            RTTriRust(st, b, c, c0, nr, 2); RTTriRust(st, b, c0, b0, nr, 2);
        }

        // Draws every diamond the game found (crossovers crossing tracks, ordinary tracks crossing, and Data/diamonds.json).
        // Crossings already drawn by RTCrossoverFrogs are skipped by RTDiamond's one-per-point rule.
        void RTPlainCrossings()
        {
            if (sc == null || sc.Diamonds == null) return;
            int count = 0;
            foreach (var d in sc.Diamonds)
            {
                if (d == null || d.A == null || d.B == null) continue;
                RTDiamond(d.A, d.AOff, d.B, d.BOff); count++;
            }
            GD.Print("Diamond crossings in the route: " + count);
        }

        // Hand-placed diamonds are loaded with the others by DiamondFinder, so there is nothing more to draw here.
        // v5.85: this is the last call of RTTurnouts, after every frog and diamond is built, so the single frogs are made rusty here.
        void RTDataDiamonds()
        {
            try { RTRustFrogs(); }
            catch (System.Exception ex) { GD.PrintErr("Rusty frogs not applied: " + ex.Message); }
        }
    }
}
