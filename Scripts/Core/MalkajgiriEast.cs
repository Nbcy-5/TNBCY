using System.Collections.Generic;
using Godot;

namespace TNBCY
{
    // v5.191 / APK 235: two additions to the Malkajgiri line (MalkajgiriLine.cs, which is not changed). Each one is all-or-nothing and has its own try / catch.
    //  1. The loop line is joined to the Up line at both ends. The Down loop is cut into three pieces (the middle piece keeps the id dl_mk_loop), the middle piece gets a hidden
    //     reverse twin, and two crossovers lead from the Up line into it (east end, node MK_U_E) and back out (west end, node MK_U_S). Every switch still defaults to MAIN.
    //  2. The Down and Up lines carry on east past the old buffers: a long diagonal that passes north of Moula Ali station and yard and joins the mains at D3900 / U3900,
    //     beyond the end throat. Trains from Malkajgiri do not enter Moula Ali station. The Up branch crosses the Down main once, flat (Diamonds.cs finds it and adds the guard signals).
    // NOTE: written without a compiler or a test run: look for "Malkajgiri loop joined" and "Malkajgiri extension added" in the Output panel.
    public static class MalkajgiriEast
    {
        public static bool Enabled = true;
        const float LoopLen = 130f, UE = 880f, UX = 960f, LoopW = 130f, LoopE = 750f;     // station distances, as in MalkajgiriLine
        const float Lat = 62f, ConnLen = 460f, JoinPiece = 50f, ParallelFromBeforeJoin = 1965f;

        static float Sm(float t) { t = Mathf.Clamp(t, 0f, 1f); return t * t * (3f - 2f * t); }

        static NodeSpec Nd(string id, Vector3 p) { return new NodeSpec { id = id, x = p.X, z = p.Z, type = "plain" }; }

        static EdgeSpec Ed(string id, string from, string to, string dir, float limit, string turnout, List<Vector3> pts)
        {
            var es = new EdgeSpec { id = id, fromNode = from, toNode = to, turnout = turnout, gradientPermil = 0f, curveRadiusM = 0f, speedLimitKmh = limit, dir = dir, baseId = id, baseStart = 0f };
            for (int i = 1; i < pts.Count - 1; i++) es.via.Add(new List<float> { pts[i].X, pts[i].Z });
            return es;
        }

        static List<Vector3> StLine(float u0, float u1, System.Func<float, float> v)
        {
            var l = new List<Vector3>(); int n = Mathf.Max(2, Mathf.CeilToInt(Mathf.Abs(u1 - u0) / 10f));
            for (int i = 0; i <= n; i++) { float u = u0 + (u1 - u0) * i / n; l.Add(MalkajgiriLine.StPoint(u, v(u))); }
            return l;
        }

        static float Len(List<Vector3> l) { float s = 0f; for (int i = 1; i < l.Count; i++) s += l[i].DistanceTo(l[i - 1]); return s; }

        static void Sig(NetworkSpec net, string id, string edge, float off, float len, string dir)
        {
            if (net.signals == null) return;
            off = Mathf.Min(off, len - 8f);
            if (off < 5f || net.signals.Exists(s => s.id == id)) return;
            net.signals.Add(new NetSignalSpec { id = id, edge = edge, offsetM = off, held = false, holdSeconds = 20f, dir = dir, guard = false });
        }

        public static void Add(NetworkSpec net)
        {
            if (!Enabled || !MalkajgiriLine.Ready || net == null || net.nodes == null || net.edges == null) return;
            try { Loop(net); }
            catch (System.Exception ex) { GD.PrintErr("Malkajgiri loop not joined to the Up line: " + ex.Message); }
            try { Extend(net); }
            catch (System.Exception ex) { GD.PrintErr("Malkajgiri extension not added: " + ex.Message); }
        }

        static void Loop(NetworkSpec net)
        {
            float h = MalkajgiriLine.Half;
            EdgeSpec old = net.edges.Find(e => e.id == "dl_mk_loop");
            if (old == null || net.edges.Exists(e => e.id == "mk_u_x1")) throw new System.Exception("the loop line is not as expected");

            var a = StLine(0f, LoopW, u => h * (1f - Sm(u / LoopLen)));
            var m = StLine(LoopW, LoopE, u => 0f);
            var b = StLine(LoopE, UE, u => h * Sm((u - LoopE) / LoopLen));
            var back = new List<Vector3>(m); back.Reverse();
            var x1 = StLine(UE, LoopE, u => -h * (1f - Sm((UE - u) / LoopLen)));
            var x2 = StLine(LoopW, 0f, u => -h * (1f - Sm(u / LoopLen)));

            var nodes = new List<NodeSpec> { Nd("MK_L_W", m[0]), Nd("MK_L_E", m[m.Count - 1]), Nd("MK_R_W", m[0]), Nd("MK_R_E", m[m.Count - 1]) };
            var twin = Ed("r~dl_mk_loop", "MK_R_E", "MK_R_W", "U", 40f, "", back);
            twin.virt = true; twin.twinOf = "dl_mk_loop";
            var edges = new List<EdgeSpec>
            {
                Ed("dl_mk_loop_a", "MK_D_S", "MK_L_W", "D", 40f, "L", a),
                Ed("dl_mk_loop", "MK_L_W", "MK_L_E", "D", 40f, "", m),
                Ed("dl_mk_loop_b", "MK_L_E", "MK_D_E", "D", 40f, "L", b),
                twin,
                Ed("mk_u_x1", "MK_U_E", "MK_R_E", "U", 30f, "L", x1),
                Ed("mk_u_x2", "MK_R_W", "MK_U_S", "U", 30f, "L", x2)
            };

            net.edges.Remove(old);                 // the new pieces go to the end of the list, so the platform lines stay MAIN
            net.nodes.AddRange(nodes); net.edges.AddRange(edges);
            if (net.signals != null) net.signals.RemoveAll(s => s.id == "MK-D-ST2");
            Sig(net, "MK-D-ST2", "dl_mk_loop_b", 70f, Len(b), "D");        // starter at the east end of the loop, beyond the stopping place
            Sig(net, "MK-U-STL", "mk_u_x2", 25f, Len(x2), "U");             // starter for Up trains leaving the loop westwards
            GD.Print("Malkajgiri loop joined to the Up line at both ends");
        }

        static void Extend(NetworkSpec net)
        {
            NodeSpec xd = net.nodes.Find(n => n.id == "MK_D_X2"), xu = net.nodes.Find(n => n.id == "MK_U_X2");
            if (xd == null || xu == null) throw new System.Exception("the east ends of the station are missing");
            if (!net.nodes.Exists(n => n.id == "D3900") || !net.nodes.Exists(n => n.id == "U3900")) throw new System.Exception("the Moula Ali nodes D3900 / U3900 are missing");
            if (net.edges.Exists(e => e.id == "mk_d_ext")) throw new System.Exception("the extension exists already");

            float h = MalkajgiriLine.Half;
            var g = TrackGraph.Build(net);
            var rc = new RouteCentre(g, "D0", 0f);
            float dJ = rc.NodeS("D3900"), sA = dJ - ParallelFromBeforeJoin, sB = dJ - ConnLen;
            Vector3 p0 = MalkajgiriLine.StPoint(UX, 0f), d0 = MalkajgiriLine.StDir;
            if (dJ < 0f || sA < 6000f || dJ > rc.Total) throw new System.Exception("D3900 is not where it was expected");

            // centre line of the pair: a long smooth diagonal from the station, then parallel to the mains Lat metres north of them, then into the mains
            Vector3 pa, da; rc.At(sA, out pa, out da);
            Vector3 p1 = rc.Off(sA, -Lat);
            float dl = p0.DistanceTo(p1); int n = Mathf.Max(8, Mathf.CeilToInt(dl / 10f));
            var c = new List<Vector3>();
            for (int i = 0; i <= n; i++)
            {
                float t = (float)i / n, t2 = t * t, t3 = t2 * t;
                Vector3 p = (2f * t3 - 3f * t2 + 1f) * p0 + (t3 - 2f * t2 + t) * dl * d0 + (-2f * t3 + 3f * t2) * p1 + (t3 - t2) * dl * da;
                p.Y = 0f; c.Add(p);
            }
            for (float s = sA + 10f; s < sB - 5f; s += 10f) c.Add(rc.Off(s, -Lat));

            var dn = new List<Vector3>(); var up = new List<Vector3>();
            for (int i = 0; i < c.Count; i++)
            {
                Vector3 hd = c[Mathf.Min(i + 1, c.Count - 1)] - c[Mathf.Max(i - 1, 0)]; hd.Y = 0f; hd = hd.Normalized();
                Vector3 lf = new Vector3(hd.Z, 0f, -hd.X);
                dn.Add(c[i] + lf * h); up.Add(c[i] - lf * h);
            }
            // into the mains: centre lat (right of the Down main) from -Lat to +Half; Down ends on lat 0, Up ends on lat 2 x Half
            System.Func<float, float> cl = s => h - (Lat + h) * Sm((dJ - s) / ConnLen);
            for (float s = sB; s < dJ - JoinPiece - 5f; s += 10f) { dn.Add(rc.Off(s, cl(s) - h)); up.Add(rc.Off(s, cl(s) + h)); }
            float sj = dJ - JoinPiece;
            dn.Add(rc.Off(sj, cl(sj) - h)); up.Add(rc.Off(sj, cl(sj) + h));

            var dj = new List<Vector3>(); var uj = new List<Vector3>();
            for (float s = sj; s < dJ - 4f; s += 8f) { dj.Add(rc.Off(s, cl(s) - h)); uj.Add(rc.Off(s, cl(s) + h)); }
            dj.Add(rc.Off(dJ, 0f)); uj.Add(rc.Off(dJ, 2f * h)); uj.Reverse();

            // nothing may clash with an existing track before the lines come in beside the mains
            foreach (var q in dn)
            {
                float qx = q.X, qz = q.Z;
                Vector3 near = rc.Off(sB, 0f);
                bool beforeJoin = qz > near.Z + 10f;
                if (!beforeJoin) break;
                foreach (var e in g.Edges.Values)
                {
                    if (e.Virtual || e.Id.StartsWith("mk_", System.StringComparison.Ordinal) || e.Id.Contains("_mk_")) continue;
                    foreach (var p in e.Pts) { float dx = p.X - qx, dz = p.Z - qz; if (dx * dx + dz * dz < 144f) throw new System.Exception("the extension would clash with the existing track " + e.Id); }
                }
            }

            var upRev = new List<Vector3>(up); upRev.Reverse();
            var nodes = new List<NodeSpec> { Nd("MK_D_J", dn[dn.Count - 1]), Nd("MK_U_J", up[up.Count - 1]) };
            var edges = new List<EdgeSpec>
            {
                Ed("mk_d_ext", "MK_D_X2", "MK_D_J", "D", 75f, "", dn),
                Ed("mk_d_j", "MK_D_J", "D3900", "D", 40f, "L", dj),
                Ed("mk_u_j", "U3900", "MK_U_J", "U", 40f, "R", uj),
                Ed("mk_u_ext", "MK_U_J", "MK_U_X2", "U", 75f, "", upRev)
            };

            xd.type = "plain"; xu.type = "plain";
            net.nodes.AddRange(nodes); net.edges.AddRange(edges);

            float ld = Len(dn), lu = Len(upRev);
            int k = 1;
            for (float s = 600f; s < ld - 700f; s += 900f, k++) Sig(net, "MK-D-E" + k, "mk_d_ext", s, ld, "D");
            Sig(net, "MK-D-EH", "mk_d_ext", ld - 250f, ld, "D");          // before joining the Down main
            k = 1;
            for (float s = 550f; s < lu - 400f; s += 900f, k++) Sig(net, "MK-U-E" + k, "mk_u_ext", s, lu, "U");
            GD.Print("Malkajgiri extension added: joins the mains at D3900 / U3900 (" + Mathf.RoundToInt(ld) + " m)");
        }
    }
}
