using System.Collections.Generic;
using Godot;

namespace TNBCY
{
    // v5.180 / APK 224: the Malkajgiri line from the hand-drawn sketch, first version = tracks and a plain station.
    // v5.183 / APK 227: the line is joined to the Secunderabad mains: Down to Down at node D900, Up to Up at node U900.
    //
    //   Secunderabad (west)                                                                                                                       Moula Ali (east)
    //   D900 / U900  >>  550 m connection (flat, crosses the Up main once)  >>  ramp ~1 km  >>  FLYOVER km 3.0 - 3.3 over the mains  >>  descent in an S-bend  >>  MALKAJGIRI station (about 600 m north of the mains)  >>  buffer
    //
    //  - A Down track (mk_d_run, left of the direction of travel) and an Up track (mk_u_run, 4.5 m beside it) run as ONE raised edge each: the via points carry the height
    //    (see TrackGraph.Build: [x, z, y]); the nodes stand on the ground, so the climb, the flyover and the descent are all inside the one edge. The embankment and the bridge deck come from MainMalkajgiri.cs.
    //  - The flyover axis is the same straight line as the scenery of MainRailFlyover.cs (truss, pillars): A = 90 m south of the mains at km 3.0, B = 90 m north at km 3.3, the rails 10.6 m above the ground
    //    (the deck underside is then 9.5 m above the rails of the mains, clear of the 25 kV wire at 7.15 m).
    //  - The connection to Secunderabad (v5.183): the Malkajgiri pair peels off the two mains as a pair. D900 (the end of the Secunderabad throat, where every platform track leaves towards Ghatkesar) gets a second route out,
    //    mk_d_c1 (turnout R, 25 m) + mk_d_c2: the Down track swings south in an S-curve (smoothstep over ConnLen = 550 m) to the ramp start and crosses the Up main once, flat (the game finds that crossing by itself, see Diamonds.cs).
    //    U900 (the start of the Up main P2 and of the yard entry to P3-P6) gets a second route in, mk_u_c (turnout L): so an Up train from Malkajgiri can take any platform exactly like a Ghatkesar train, and Down trains from every
    //    platform reach the line through D900. Both switches default to MAIN (the old main edge is first out of D900; the main edge u16b is the one the turnout merges into), so nothing changes for the timetable trains.
    //  - The station (heading east, like the mains): three tracks, Platform 1 = Down line (north side, 6 m left of the middle), Platform 2 = Up line (south side), and a loop line in the middle that the
    //    Down line enters and leaves through points at both ends. First edge out of MK_D_S is the platform line (MAIN), the loop is the turnout. The east end still stops at buffers: the junction to Moula Ali, the Up crossovers
    //    to the loop, signals and the station building come later.
    //  - Geography: -Z is east, +X is south (see MainCompass.cs); RouteCentre.Off(s, lat) puts lat metres to the RIGHT of the Down main = SOUTH of it.
    // Added to the plain route data by ExtraSignals.Add, after OuterTracks. Everything runs inside try / catch; when something does not fit or clashes with an existing track nothing is added, Ready stays false and a line is
    // written to the output. Enabled = false switches it off.
    public static class MalkajgiriLine
    {
        public static bool Enabled = true, Ready;
        public const float Km0 = 3000f, Km1 = 3300f, Side = 90f, DeckY = 10.6f, Half = 2.25f;
        const float RampLat = 147f, ConnLen = 550f, ConnX = 25f, JoinLen = 330f, Lead = 40f, AlphaDeg = 60f, R1 = 300f, R2 = 250f, EaseK = .12f;
        const float SpreadLen = 120f, LoopLen = 130f, PlatLat = 6f, StraightLen = 330f, UE = 570f, UX = 650f;
        public const float PlatU0 = 135f, PlatU1 = 435f, PlatEdge = 7.7f, PlatW = 8f, PlatH = 1.1f;

        public static Vector3 FlyA, FlyB, FlyDir, StO, StDir, StLeft;      // flyover start / end / direction, station origin / direction / left (north) side
        public static float FlyLen;

        static float Sm(float t) { t = Mathf.Clamp(t, 0f, 1f); return t * t * (3f - 2f * t); }
        static Vector3 LeftOf(Vector3 d) { return new Vector3(d.Z, 0f, -d.X); }
        static Vector3 Flat(Vector3 v) { v.Y = 0f; return v; }

        // eased rise 0..1: the slope grows over the first k of the way, stays constant, then falls over the last k (vertical curves)
        static float Ease(float u, float k)
        {
            u = Mathf.Clamp(u, 0f, 1f); float n = 1f - k, v;
            if (u < k) v = .5f * u * u / k;
            else if (u < 1f - k) v = .5f * k + (u - k);
            else { float w = u - (1f - k); v = .5f * k + (1f - 2f * k) + w - .5f * w * w / k; }
            return Mathf.Clamp(v / n, 0f, 1f);
        }

        public static Vector3 StPoint(float u, float v) { return StO + StDir * u + StLeft * v; }

        // lateral position (left of the direction of travel is positive) of the Down platform line and of the loop, along the station
        static float PlatV(float u)
        {
            if (u <= SpreadLen) return Half + (PlatLat - Half) * Sm(u / SpreadLen);
            if (u <= SpreadLen + StraightLen) return PlatLat;
            return Half + (PlatLat - Half) * (1f - Sm((u - SpreadLen - StraightLen) / SpreadLen));
        }
        static float LoopV(float u)
        {
            if (u <= LoopLen) return Half * (1f - Sm(u / LoopLen));
            if (u <= UE - LoopLen) return 0f;
            return Half * Sm((u - (UE - LoopLen)) / LoopLen);
        }

        // true when a point stands on the flyover (used to leave the generic bridge piers out there, the flyover has its own)
        public static bool InFlyover(Vector3 p)
        {
            if (!Ready) return false;
            Vector3 r = Flat(p - FlyA); float t = r.Dot(FlyDir);
            if (t < -2f || t > FlyLen + 2f) return false;
            Vector3 perp = r - FlyDir * t;
            return perp.LengthSquared() < 100f;
        }

        static void Put(List<Vector3> L, Vector3 p)
        {
            p.Y = 0f;
            if (L.Count > 0 && L[L.Count - 1].DistanceTo(p) < 1f) { L[L.Count - 1] = p; return; }
            L.Add(p);
        }

        static void Arc(List<Vector3> C, ref Vector3 p, ref Vector3 d, float radius, float ang, bool left)
        {
            Vector3 l = LeftOf(d); float sign = left ? 1f : -1f, len = radius * ang;
            int n = Mathf.Max(2, Mathf.CeilToInt(len / 8f));
            Vector3 p0 = p, d0 = d;
            for (int i = 1; i <= n; i++)
            {
                float f = ang * i / n;
                Put(C, p0 + radius * (d0 * Mathf.Sin(f) + l * sign * (1f - Mathf.Cos(f))));
            }
            p = p0 + radius * (d0 * Mathf.Sin(ang) + l * sign * (1f - Mathf.Cos(ang)));
            d = (d0 * Mathf.Cos(ang) + l * sign * Mathf.Sin(ang)).Normalized();
        }

        static NodeSpec Nd(string id, Vector3 p, string type) { return new NodeSpec { id = id, x = p.X, z = p.Z, type = type }; }

        // pts includes both end points (they are the nodes); the points in between become via points, with the height when withY
        static EdgeSpec Ed(string id, string from, string to, char dir, float limit, string turnout, List<Vector3> pts, bool withY)
        {
            var es = new EdgeSpec { id = id, fromNode = from, toNode = to, turnout = turnout, gradientPermil = 0f, curveRadiusM = 0f, speedLimitKmh = limit, dir = dir.ToString(), baseId = id, baseStart = 0f };
            for (int i = 1; i < pts.Count - 1; i++)
                es.via.Add(withY ? new List<float> { pts[i].X, pts[i].Z, pts[i].Y } : new List<float> { pts[i].X, pts[i].Z });
            return es;
        }

        static List<Vector3> Line(float u0, float u1, System.Func<float, float> v)
        {
            var L = new List<Vector3>(); int n = Mathf.Max(2, Mathf.CeilToInt(Mathf.Abs(u1 - u0) / 10f));
            for (int i = 0; i <= n; i++) { float u = u0 + (u1 - u0) * i / n; L.Add(StPoint(u, v(u))); }
            return L;
        }

        // the id of an existing track that comes closer than minDist to one of the points, or null
        static string Clash(TrackGraph g, List<Vector3> pts, float minDist)
        {
            float m2 = minDist * minDist;
            foreach (var q in pts)
                foreach (var e in g.Edges.Values)
                {
                    if (e.Virtual) continue;
                    foreach (var p in e.Pts) { float dx = p.X - q.X, dz = p.Z - q.Z; if (dx * dx + dz * dz < m2) return e.Id; }
                }
            return null;
        }

        public static void Add(NetworkSpec net)
        {
            try
            {
                Ready = false;
                if (!Enabled || net == null || net.nodes == null || net.edges == null) return;
                if (net.edges.Exists(e => e.id == "mk_d_run")) throw new System.Exception("the edges exist already");
                if (!net.nodes.Exists(x => x.id == "D900") || !net.nodes.Exists(x => x.id == "U900")) throw new System.Exception("the Secunderabad nodes D900 / U900 are missing");
                var g = TrackGraph.Build(net);
                var rc = new RouteCentre(g, "D0", 0f);
                float dS = rc.NodeS("D900");
                float s0 = NewTracks.Datum + Km0, s1 = NewTracks.Datum + Km1, sQ = s0 - JoinLen, sW = dS + ConnLen;
                if (dS < 100f || sQ - sW < 450f || s1 + 400f > rc.Total) throw new System.Exception("km 3.0 to 3.3 does not fit the route (D900 at " + Mathf.RoundToInt(dS) + " m, " + Mathf.RoundToInt(rc.Total) + " m long)");

                // flyover axis: the same straight line as the scenery
                Vector3 A = rc.Off(s0, Side), B = rc.Off(s1, -Side);
                Vector3 ab = Flat(B - A); float flyLen = ab.Length();
                if (flyLen < 100f) throw new System.Exception("flyover too short");
                Vector3 a = ab / flyLen;

                // 1) ramp: parallel to the mains, RampLat metres south of them, from the end of the connection (sW) to Q
                Vector3 pq, dq; rc.At(sQ, out pq, out dq);
                Vector3 Q = rc.Off(sQ, RampLat);
                var C = new List<Vector3>();
                for (float s = sW; s < sQ - 1f; s += 10f) Put(C, rc.Off(s, RampLat));
                Put(C, Q);
                // 2) join: a cubic Hermite curve from Q (heading of the mains) to A (heading of the flyover)
                float dl = Q.DistanceTo(A); int nj = Mathf.Max(4, Mathf.CeilToInt(dl / 10f));
                for (int i = 1; i <= nj; i++)
                {
                    float t = (float)i / nj, t2 = t * t, t3 = t2 * t;
                    Vector3 p = (2f * t3 - 3f * t2 + 1f) * Q + (t3 - 2f * t2 + t) * dl * dq + (-2f * t3 + 3f * t2) * A + (t3 - t2) * dl * a;
                    Put(C, p);
                }
                int iA = C.Count - 1;
                // 3) the flyover itself, straight
                for (float t = 10f; t < flyLen - 1f; t += 10f) Put(C, A + a * t);
                Put(C, B);
                int iB = C.Count - 1;
                // 4) descent in an S-bend: a short lead, a left bend, then a right bend that turns the track to the heading of the mains
                Vector3 pe, eSt; rc.At(s1 + 300f, out pe, out eSt);
                float theta = Mathf.Atan2(a.Dot(LeftOf(eSt)), a.Dot(eSt));       // the flyover heads theta to the left of the mains
                float alpha = Mathf.DegToRad(AlphaDeg), beta = alpha + theta;
                if (beta < .3f || beta > 2.6f) throw new System.Exception("the S-bend does not fit (right bend " + Mathf.RoundToInt(Mathf.RadToDeg(beta)) + " degrees)");
                Vector3 cp = B, cd = a;
                for (float t = 8f; t < Lead + .5f; t += 8f) Put(C, B + a * t);
                cp = B + a * Lead;
                Arc(C, ref cp, ref cd, R1, alpha, true);
                Arc(C, ref cp, ref cd, R2, beta, false);
                if (cd.DistanceTo(eSt) > .08f) throw new System.Exception("the S-bend does not end along the mains");

                int n = C.Count;
                if (n < 40) throw new System.Exception("path too short");
                var cum = new float[n]; for (int i = 1; i < n; i++) cum[i] = cum[i - 1] + C[i].DistanceTo(C[i - 1]);
                float dA = cum[iA], dB = cum[iB], dEnd = cum[n - 1];
                var hs = new float[n];
                for (int i = 0; i < n; i++)
                    hs[i] = i <= iA ? DeckY * Ease(cum[i] / dA, EaseK) : (i <= iB ? DeckY : DeckY * (1f - Ease((cum[i] - dB) / (dEnd - dB), EaseK)));
                hs[0] = 0f; hs[n - 1] = 0f;

                // station frame: the origin is the end of the path, the direction its last heading
                StO = C[n - 1]; StDir = cd; StLeft = LeftOf(cd);

                // nothing may clash with an existing track on the ground (the flyover is high above the mains, so it is left out)
                var chk = new List<Vector3>();
                for (int i = 0; i < n; i++) if (hs[i] < 6f) chk.Add(C[i]);
                for (float u = 0f; u <= UX; u += 10f) { chk.Add(StPoint(u, 0f)); chk.Add(StPoint(u, 14f)); chk.Add(StPoint(u, -14f)); }
                string clash = Clash(g, chk, 12f);
                if (clash != null) throw new System.Exception("the line would clash with the existing track " + clash);

                // the two raised tracks: Down on the left of the direction of travel, Up on the right
                var dn = new List<Vector3>(); var up = new List<Vector3>();
                for (int i = 0; i < n; i++)
                {
                    Vector3 hd = Flat(C[Mathf.Min(i + 1, n - 1)] - C[Mathf.Max(i - 1, 0)]).Normalized(); Vector3 lf = LeftOf(hd);
                    Vector3 pd = C[i] + lf * Half, pu = C[i] - lf * Half; pd.Y = hs[i]; pu.Y = hs[i];
                    dn.Add(pd); up.Add(pu);
                }
                up.Reverse();

                // 5) the connection to the Secunderabad mains: the pair peels off D900 (Down, lat 0) and U900 (Up, lat 4.5) and swings south to the ramp start
                //    (centre line of the pair: lat 2.25 -> RampLat, smoothstep over ConnLen metres of the Down main)
                System.Func<float, float> cLat = s => Half + (RampLat - Half) * Sm((s - dS) / ConnLen);
                float sX = dS + ConnX;
                var cd1 = new List<Vector3>(); var cd2 = new List<Vector3>(); var cu = new List<Vector3>();
                for (float s = dS; s < sX - .5f; s += 8f) cd1.Add(Flat(rc.Off(s, cLat(s) - Half)));
                cd1.Add(Flat(rc.Off(sX, cLat(sX) - Half)));
                cd2.Add(cd1[cd1.Count - 1]);
                for (float s = sX + 10f; s < sW - 1f; s += 10f) cd2.Add(Flat(rc.Off(s, cLat(s) - Half)));
                cd2.Add(Flat(dn[0]));
                for (float s = sW - 10f; s > dS + 1f; s -= 10f) cu.Add(Flat(rc.Off(s, cLat(s) + Half)));
                cu.Insert(0, Flat(up[up.Count - 1]));
                cu.Add(Flat(rc.Off(dS, Half + Half)));
                // the connection crosses only the Up main (just east of U900); everything else must stay clear of it
                var chk2 = new List<Vector3>();
                for (float s = dS + 120f; s <= sW; s += 10f) { chk2.Add(Flat(rc.Off(s, cLat(s) - Half))); chk2.Add(Flat(rc.Off(s, cLat(s) + Half))); }
                string clash2 = Clash(g, chk2, 8f);
                if (clash2 != null) throw new System.Exception("the connection to Secunderabad would clash with the existing track " + clash2);

                var nodes = new List<NodeSpec>
                {
                    Nd("MK_D_W", dn[0], "plain"), Nd("MK_U_W", up[up.Count - 1], "plain"), Nd("MK_D_X", cd1[cd1.Count - 1], "plain"),
                    Nd("MK_D_S", StPoint(0f, Half), "plain"), Nd("MK_U_S", StPoint(0f, -Half), "plain"),
                    Nd("MK_D_E", StPoint(UE, Half), "plain"), Nd("MK_U_E", StPoint(UE, -Half), "plain"),
                    Nd("MK_D_X2", StPoint(UX, Half), "buffer"), Nd("MK_U_X2", StPoint(UX, -Half), "buffer")
                };
                foreach (var nd in nodes) if (net.nodes.Exists(x => x.id == nd.id)) throw new System.Exception("node " + nd.id + " exists already");
                // the order matters: the first edge out of MK_D_S (the platform line) is MAIN, the loop line is the turnout; D900 keeps d1 as its first (MAIN) route
                var edges = new List<EdgeSpec>
                {
                    Ed("mk_d_run", "MK_D_W", "MK_D_S", 'D', 45f, "", dn, true),
                    Ed("mk_u_run", "MK_U_S", "MK_U_W", 'U', 45f, "", up, true),
                    Ed("mk_d_plat", "MK_D_S", "MK_D_E", 'D', 45f, "", Line(0f, UE, PlatV), false),
                    Ed("mk_d_loop", "MK_D_S", "MK_D_E", 'D', 40f, "L", Line(0f, UE, LoopV), false),
                    Ed("mk_d_out", "MK_D_E", "MK_D_X2", 'D', 40f, "", Line(UE, UX, u => Half), false),
                    Ed("mk_u_in", "MK_U_X2", "MK_U_E", 'U', 40f, "", Line(UX, UE, u => -Half), false),
                    Ed("mk_u_plat", "MK_U_E", "MK_U_S", 'U', 45f, "", Line(UE, 0f, u => -PlatV(u)), false),
                    Ed("mk_d_c1", "D900", "MK_D_X", 'D', 40f, "R", cd1, false),
                    Ed("mk_d_c2", "MK_D_X", "MK_D_W", 'D', 40f, "", cd2, false),
                    Ed("mk_u_c", "MK_U_W", "U900", 'U', 40f, "L", cu, false)
                };
                net.nodes.AddRange(nodes); net.edges.AddRange(edges);

                FlyA = A; FlyB = B; FlyDir = a; FlyLen = flyLen; Ready = true;
                GD.Print("Malkajgiri line added: connection at D900 / U900 + ramp + flyover km 3.0-3.3 + descent + station (" + Mathf.RoundToInt(dEnd) + " m of raised track, deck " + DeckY + " m)");
            }
            catch (System.Exception ex) { Ready = false; GD.PrintErr("Malkajgiri line not added: " + ex.Message); }
        }
    }
}
