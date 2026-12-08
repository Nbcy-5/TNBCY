using Godot;
using System.Collections.Generic;

namespace TNBCY
{
    // Track look update (helpers only; they are called from MainRealTrack.cs and MainBallastRocks.cs).
    //  - RTBallastCrown: one height for the top of the ballast. It was .34 and is now .38, so the 21 cm sleepers sit about 75 - 80 % inside the ballast.
    //    The sleepers, rails and rail fittings stay exactly where they were; only the ballast surface (bed, small stones, stones between sleepers) is higher.
    //  - RTBallastDip / RTBallastTop: between the two rails the ballast is 3 cm lower than at the rail seats, because the sleeper top dips in the middle.
    //    So the middle of every sleeper stays visible (about the same share as at the ends) instead of being flush with the ballast.
    //  - Rail tread: the top of every running rail is built as its own thin mesh with a lighter, more steel-iron colour and a little shine.
    //    The shine is only used close to the camera (RTTreadShineRange); further away the same tread is matte, so it cannot sparkle or flicker.
    //  - Ballast fill: the ground between two (or more) parallel tracks is covered with the same ballast material, so it is ballast colour only.
    //    It is left out beside crossovers and in the platform zones of stations.
    public partial class Main
    {
        public const float RTBallastCrown = .38f;
        public const float RTBallastDip = .03f;
        const float RTRailSeatX = .873f;           // distance of a rail from the track centre (same as RailG)

        // Height of the ballast surface across the flat top of the bed (lat = distance from the track centre line, 0 .. 1.72 m).
        static float RTBallastTop(float lat)
        {
            float a = Mathf.Abs(lat), lo = RTBallastCrown - RTBallastDip;
            if (a <= .45f) return lo;
            if (a <= RTRailSeatX) return Mathf.Lerp(lo, RTBallastCrown, (a - .45f) / (RTRailSeatX - .45f));
            return RTBallastCrown;
        }

        // ------------------------------------------------------------------ rail tread (top of the rail head)
        const float RTTreadShineRange = 45f;       // metres: the tread is shiny up to here and matte from here to 140 m
        StandardMaterial3D rtTreadMat, rtTreadFarMat;
        static readonly Color RTTreadColor = new Color(.50f, .49f, .48f);

        StandardMaterial3D RTTreadMaterial()
        {
            if (rtTreadMat == null)
                rtTreadMat = new StandardMaterial3D
                {
                    VertexColorUseAsAlbedo = true, AlbedoColor = Colors.White,
                    Metallic = .30f, MetallicSpecular = .5f, Roughness = .55f,
                    CullMode = BaseMaterial3D.CullModeEnum.Disabled
                };
            return rtTreadMat;
        }

        // Matte copy for the middle distance: about the same colour as the distant rail strips (rtFarRail), no shine.
        StandardMaterial3D RTTreadFarMaterial()
        {
            if (rtTreadFarMat == null)
                rtTreadFarMat = new StandardMaterial3D
                {
                    VertexColorUseAsAlbedo = true, AlbedoColor = new Color(.85f, .85f, .85f),
                    Metallic = 0f, Roughness = 1f, CullMode = BaseMaterial3D.CullModeEnum.Disabled
                };
            return rtTreadFarMat;
        }

        // The same tread mesh is shown twice: shiny close to the camera, matte further away (up to 140 m, where the flat far strips take over).
        void RTAddTread(ArrayMesh tm)
        {
            if (tm == null || tm.GetSurfaceCount() == 0) return;
            var near = new MeshInstance3D { Mesh = tm, MaterialOverride = RTTreadMaterial() }; AddChild(near); Lod(near, 0f, RTTreadShineRange);
            var far = new MeshInstance3D { Mesh = tm, MaterialOverride = RTTreadFarMaterial() }; AddChild(far); Lod(far, RTTreadShineRange, 140f);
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
        readonly Dictionary<long, List<Vector2>> rtGapPlat = new Dictionary<long, List<Vector2>>();
        object rtGapGridKey;
        const float RTGapCell = 16f, RTGapMax = 13f, RTGapMin = 4.4f;      // fill gaps whose centre-to-centre distance is 4.4 - 13 m
        const float RTGapIn = 2.10f;                                       // the fill starts at the ballast toe (2.15 m from the centre line)
        const float RTGapPlatformClear = 14f;                              // no fill within this distance of a station's platform zone

        void RTGapGridEnsure()
        {
            if (sc == null || sc.Graph == null) return;
            if (rtGapGridKey == (object)sc.Graph && rtGapGrid.Count > 0) return;
            rtGapGridKey = sc.Graph; rtGapGrid.Clear(); rtGapPlat.Clear();
            foreach (var o in sc.Graph.Edges.Values)
            {
                if (o.Virtual || o.Crossover) continue;       // a crossover only links two tracks: it is not a neighbour for the fill
                for (float s = 0f; s <= o.Length; s += 1.5f)
                {
                    Vector3 p = o.PosAt(s);
                    long key = RTKey(Mathf.FloorToInt(p.X / RTGapCell), Mathf.FloorToInt(p.Z / RTGapCell));
                    List<RTGapPt> l; if (!rtGapGrid.TryGetValue(key, out l)) { l = new List<RTGapPt>(); rtGapGrid[key] = l; }
                    l.Add(new RTGapPt { E = o, P = new Vector2(p.X, p.Z) });
                }
            }
            // platform zones (same length as the platforms: 620 m back from the stop)
            foreach (var stn in sc.Graph.Stations)
            {
                if (stn.Edge == null || stn.Edge.Virtual) continue;
                float z0 = Mathf.Max(0f, stn.Offset - 625f), z1 = Mathf.Min(stn.Edge.Length, stn.Offset + 12f);
                for (float z = z0; z <= z1; z += 4f)
                {
                    Vector3 p = stn.Edge.PosAt(z);
                    long key = RTKey(Mathf.FloorToInt(p.X / RTGapCell), Mathf.FloorToInt(p.Z / RTGapCell));
                    List<Vector2> l; if (!rtGapPlat.TryGetValue(key, out l)) { l = new List<Vector2>(); rtGapPlat[key] = l; }
                    l.Add(new Vector2(p.X, p.Z));
                }
            }
        }

        bool RTGapNearPlatform(Vector3 c)
        {
            if (rtGapPlat.Count == 0) return false;
            int cx = Mathf.FloorToInt(c.X / RTGapCell), cz = Mathf.FloorToInt(c.Z / RTGapCell); float r2 = RTGapPlatformClear * RTGapPlatformClear;
            for (int ix = -1; ix <= 1; ix++)
                for (int iz = -1; iz <= 1; iz++)
                {
                    List<Vector2> l; if (!rtGapPlat.TryGetValue(RTKey(cx + ix, cz + iz), out l)) continue;
                    foreach (var q in l) { float dx = q.X - c.X, dz = q.Y - c.Z; if (dx * dx + dz * dz < r2) return true; }
                }
            return false;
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
            if (e == null || e.Virtual || e.Crossover || sc == null) return;
            try
            {
                RTGapGridEnsure();
                float uvOff = RTUvBase(e);
                int n = Mathf.Max(1, Mathf.CeilToInt(e.Length / 4f)); float ds = e.Length / n;
                var outR = new float[n + 1]; var outL = new float[n + 1];
                for (int i = 0; i <= n; i++)
                {
                    float sPos = i * ds; Vector3 cPos = e.PosAt(sPos), dPos = e.DirAt(sPos), rPos = Right(dPos);
                    if (RTGapNearPlatform(cPos)) continue;
                    float dR, dL; TEdge eR, eL;
                    RTGapNearest(e, cPos, dPos, rPos, out dR, out eR, out dL, out eL);
                    outR[i] = (eR != null && dR >= RTGapMin && dR <= RTGapMax && string.CompareOrdinal(e.Id, eR.Id) < 0) ? dR - RTGapIn : 0f;
                    outL[i] = (eL != null && dL >= RTGapMin && dL <= RTGapMax && string.CompareOrdinal(e.Id, eL.Id) < 0) ? dL - RTGapIn : 0f;
                }
                const float gy = .04f;      // below the formation strips (.05 and up), above the ground (-.03)
                Vector3 up = Vector3.Up; Color white = Colors.White;
                for (int c0 = 0; c0 < n; c0 += 60)
                {
                    int c1 = Mathf.Min(n, c0 + 60);
                    var st = new SurfaceTool(); st.Begin(Mesh.PrimitiveType.Triangles); bool any = false;
                    for (int i = c0; i < c1; i++)
                    {
                        float sa = i * ds, sb = (i + 1) * ds;
                        Vector3 p0 = e.PosAt(sa), p1 = e.PosAt(sb), r0 = Right(e.DirAt(sa)), r1 = Right(e.DirAt(sb));
                        p0.Y = gy; p1.Y = gy;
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
