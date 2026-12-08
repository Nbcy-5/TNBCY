using Godot;
using System.Collections.Generic;

namespace TNBCY
{
    // Track look update (helpers only; they are called from MainRealTrack.cs).
    //  - RTBallastCrown: one height for the top of the ballast. It was .34 and is now .38, so the 21 cm sleepers sit about 75 - 80 % inside the ballast.
    //    The sleepers, rails and rail fittings stay exactly where they were; only the ballast surface (bed, small stones, stones between sleepers) is higher.
    //  - Rail tread: the top of every running rail is built as its own thin mesh with a lighter, more steel-iron colour and a little shine.
    //    Only the flat top of the rail head uses it; web, foot and the sides of the head are unchanged.
    //  - Ballast fill: the ground between two (or more) parallel tracks is covered with the same ballast material, so it is ballast colour only.
    public partial class Main
    {
        public const float RTBallastCrown = .38f;

        // ------------------------------------------------------------------ rail tread (top of the rail head)
        StandardMaterial3D rtTreadMat;
        static readonly Color RTTreadColor = new Color(.50f, .49f, .48f);

        StandardMaterial3D RTTreadMaterial()
        {
            if (rtTreadMat == null)
                rtTreadMat = new StandardMaterial3D
                {
                    VertexColorUseAsAlbedo = true, AlbedoColor = Colors.White,
                    Metallic = .35f, MetallicSpecular = .5f, Roughness = .5f,
                    CullMode = BaseMaterial3D.CullModeEnum.Disabled
                };
            return rtTreadMat;
        }

        // Same as RailExtrude (MainWorld.cs), but the flat top of the rail head goes into its own SurfaceTool (tread).
        static void RTRailExtrude(SurfaceTool st, SurfaceTool tread, Vector3 p0, Vector3 p1, Vector3 r0, Vector3 r1, float xc, int gaugeSide)
        {
            const float y0 = .44f; int n = RailProfile.Length;
            for (int j = 0; j < n; j++)
            {
                Vector2 a = RailProfile[j], b = RailProfile[(j + 1) % n];
                Vector2 n2 = new Vector2(b.Y - a.Y, -(b.X - a.X)).Normalized();
                Vector3 nn = (r0 * n2.X + Vector3.Up * n2.Y).Normalized();
                float midX = (a.X + b.X) * .5f, highY = Mathf.Max(a.Y, b.Y), lowY = Mathf.Min(a.Y, b.Y);
                Color c = new Color(.27f, .18f, .13f);                                                     // web and under-head: rusty iron
                bool isTread = lowY >= .1745f;
                if (isTread)
                {
                    float k = .96f + .08f * RTNoise(p0.X * .7f + 3.1f, p0.Z * .7f + 1.3f, 61, 5301);      // a little wear variation along the rail
                    c = new Color(RTTreadColor.R * k, RTTreadColor.G * k, RTTreadColor.B * k);
                }
                else if (lowY >= .153f && Mathf.Abs(midX) >= .029f) c = new Color(.29f, .25f, .22f);       // smoothly rounded rail-head shoulders
                else if (highY >= .118f && Mathf.Abs(midX) >= .025f)
                    c = (gaugeSide != 0 && ((midX > 0f) == (gaugeSide > 0))) ? new Color(.34f, .31f, .29f) : new Color(.30f, .21f, .16f);
                else if (highY <= .030f) c = new Color(.16f, .12f, .09f);                                  // foot
                var target = isTread && tread != null ? tread : st;
                target.SetColor(c);
                Strip(target, p0 + r0 * (xc + a.X) + Vector3.Up * (y0 + a.Y), p0 + r0 * (xc + b.X) + Vector3.Up * (y0 + b.Y),
                              p1 + r1 * (xc + a.X) + Vector3.Up * (y0 + a.Y), p1 + r1 * (xc + b.X) + Vector3.Up * (y0 + b.Y), nn, 0f, 1f, 0f, 1f);
            }
        }

        // ------------------------------------------------------------------ ballast fill between parallel tracks
        sealed class RTGapPt { public TEdge E; public Vector2 P; }
        readonly Dictionary<long, List<RTGapPt>> rtGapGrid = new Dictionary<long, List<RTGapPt>>();
        object rtGapGridKey;
        const float RTGapCell = 16f, RTGapMax = 13f, RTGapMin = 4.4f;      // fill gaps whose centre-to-centre distance is 4.4 - 13 m
        const float RTGapIn = 2.10f;                                       // the fill starts at the ballast toe (2.15 m from the centre line)

        void RTGapGridEnsure()
        {
            if (sc == null || sc.Graph == null) return;
            if (rtGapGridKey == (object)sc.Graph && rtGapGrid.Count > 0) return;
            rtGapGridKey = sc.Graph; rtGapGrid.Clear();
            foreach (var o in sc.Graph.Edges.Values)
            {
                if (o.Virtual) continue;
                for (float s = 0f; s <= o.Length; s += 1.5f)
                {
                    Vector3 p = o.PosAt(s);
                    long key = RTKey(Mathf.FloorToInt(p.X / RTGapCell), Mathf.FloorToInt(p.Z / RTGapCell));
                    List<RTGapPt> l; if (!rtGapGrid.TryGetValue(key, out l)) { l = new List<RTGapPt>(); rtGapGrid[key] = l; }
                    l.Add(new RTGapPt { E = o, P = new Vector2(p.X, p.Z) });
                }
            }
        }

        // Nearest other track centre line on the right and on the left of edge e at point c (direction d, right vector r).
        void RTGapNearest(TEdge e, Vector3 c, Vector3 d, Vector3 r, out float dR, out TEdge eR, out float dL, out TEdge eL)
        {
            dR = 1e9f; dL = 1e9f; eR = null; eL = null;
            int cx = Mathf.FloorToInt(c.X / RTGapCell), cz = Mathf.FloorToInt(c.Z / RTGapCell);
            for (int ix = -1; ix <= 1; ix++)
                for (int iz = -1; iz <= 1; iz++)
                {
                    List<RTGapPt> l; if (!rtGapGrid.TryGetValue(RTKey(cx + ix, cz + iz), out l)) continue;
                    for (int k = 0; k < l.Count; k++)
                    {
                        var q = l[k]; if (q.E == e) continue;
                        float vx = q.P.X - c.X, vz = q.P.Y - c.Z;
                        float along = vx * d.X + vz * d.Z; if (along < -7f || along > 7f) continue;
                        float lat = vx * r.X + vz * r.Z, a = Mathf.Abs(lat);
                        if (a < 1.2f) continue;                      // the next or previous piece of the same line
                        if (lat > 0f) { if (a < dR) { dR = a; eR = q.E; } }
                        else if (a < dL) { dL = a; eL = q.E; }
                    }
                }
        }

        static bool RTInGap(float dist, TEdge o, float lat)
        {
            return o != null && dist >= RTGapMin && dist <= RTGapMax && lat < dist - RTGapIn;
        }

        // Covers the ground between this track and its neighbour with ballast. Each gap is filled once (by the edge with the smaller id).
        void RTGapFill(TEdge e)
        {
            if (e == null || e.Virtual || sc == null) return;
            try
            {
                RTGapGridEnsure();
                float uvOff = RTUvBase(e);
                int n = Mathf.Max(1, Mathf.CeilToInt(e.Length / 4f)); float ds = e.Length / n;
                var outR = new float[n + 1]; var outL = new float[n + 1];
                for (int i = 0; i <= n; i++)
                {
                    float s = i * ds; Vector3 c = e.PosAt(s), d = e.DirAt(s), r = Right(d);
                    float dR, dL; TEdge eR, eL;
                    RTGapNearest(e, c, d, r, out dR, out eR, out dL, out eL);
                    outR[i] = (eR != null && dR >= RTGapMin && dR <= RTGapMax && string.CompareOrdinal(e.Id, eR.Id) < 0) ? dR - RTGapIn : 0f;
                    outL[i] = (eL != null && dL >= RTGapMin && dL <= RTGapMax && string.CompareOrdinal(e.Id, eL.Id) < 0) ? dL - RTGapIn : 0f;
                }
                const float y = .04f;       // below the formation strips (.05 and up), above the ground (-.03)
                Vector3 up = Vector3.Up; Color white = Colors.White;
                for (int c0 = 0; c0 < n; c0 += 60)
                {
                    int c1 = Mathf.Min(n, c0 + 60);
                    var st = new SurfaceTool(); st.Begin(Mesh.PrimitiveType.Triangles); bool any = false;
                    for (int i = c0; i < c1; i++)
                    {
                        float sa = i * ds, sb = (i + 1) * ds;
                        Vector3 p0 = e.PosAt(sa), p1 = e.PosAt(sb), r0 = Right(e.DirAt(sa)), r1 = Right(e.DirAt(sb));
                        p0.Y = y; p1.Y = y;
                        float ua = (sa + uvOff) * .5f, ub = (sb + uvOff) * .5f;
                        for (int side = -1; side <= 1; side += 2)
                        {
                            float La = side > 0 ? outR[i] : outL[i], Lb = side > 0 ? outR[i + 1] : outL[i + 1];
                            if (La <= RTGapIn + .1f || Lb <= RTGapIn + .1f) continue;
                            float lo = side * RTGapIn, la = side * La, lb = side * Lb;
                            if (side > 0)
                                RTBand(st, p0 + r0 * lo, p0 + r0 * la, p1 + r1 * lo, p1 + r1 * lb, up, lo * .5f, (la + lb) * .25f, ua, ub, white, white);
                            else
                                RTBand(st, p0 + r0 * la, p0 + r0 * lo, p1 + r1 * lb, p1 + r1 * lo, up, (la + lb) * .25f, lo * .5f, ua, ub, white, white);
                            any = true;
                        }
                    }
                    if (!any) continue;
                    st.GenerateTangents();
                    var mi = new MeshInstance3D { Mesh = st.Commit(), MaterialOverride = matGravel }; AddChild(mi); Far(mi, 2600f);
                }
            }
            catch (System.Exception ex) { GD.PrintErr("Ballast fill between tracks not added: " + ex.Message); }
        }
    }
}
