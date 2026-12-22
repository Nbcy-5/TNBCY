using Godot;
using System.Collections.Generic;

namespace TNBCY
{
    // DRAFT: Moula Ali (Scripts/Core/MoulaliStation.cs) has side platforms on the OUTSIDE of its two platform lines (d7 and u10), 670 m long and 10 m wide.
    // v5.24: Secunderabad and Charlapalli get the new blue platform sheds (MainShed.cs); Platform 1 at Secunderabad has the station building and wall behind it (MainSecBuilding.cs).
    // v5.23: the Secunderabad main station building (MainSecBuilding.cs) stands behind Platform 1; the platform railing leaves a gap in front of it.
    // v62: a platform is built only on the side of the track its station stop is on.
    //  - Secunderabad layout: Platform 1 | d0 + u17 | Platform 2 | A + B | Platform 3 | C + D | Platform 4,
    //    so exactly two tracks lie between every pair of platforms (no platform between A/B or C/D).
    // v61: platforms are built to fit the tracks.
    //  - A platform that has a track on both sides is an island: it fills the exact space between the two tracks,
    //    1.70 m from each track centre (Indian BG standard), with a finished edge (coping, red line, tactile band) on BOTH faces and no fence on the track side.
    //  - A platform with no track on its far side is a normal side platform, 7 m wide, with a safety railing at the back.
    //  - Width is measured from the real track geometry, so there are no gaps and no overlaps whatever the track spacing is.
    // v5.185 (test): StartTimerAuto.Acc lines ("pf: ...") time the parts of the station build; they change nothing else.
    public partial class Main
    {
        const float PfMaxGap = 16f;     // look for a neighbouring track up to this far from the track centre

        static Vector3 PfClosest(Vector3 q, List<Vector3> pts)
        {
            float best = float.MaxValue; Vector3 bp = new Vector3(pts[0].X, 0f, pts[0].Z);
            Vector3 qq = new Vector3(q.X, 0f, q.Z);
            for (int k = 0; k + 1 < pts.Count; k++)
            {
                Vector3 a = new Vector3(pts[k].X, 0f, pts[k].Z), b = new Vector3(pts[k + 1].X, 0f, pts[k + 1].Z), ab = b - a, aq = qq - a;
                float l2 = ab.LengthSquared(), u = l2 > 1e-6f ? Mathf.Clamp(aq.Dot(ab) / l2, 0f, 1f) : 0f;
                Vector3 c = a + ab * u; float d2 = (qq - c).LengthSquared();
                if (d2 < best) { best = d2; bp = c; }
            }
            return bp;
        }

        // Sideways distance from the track centre at (e, s) to the nearest other track running alongside on side sm; -1 when there is none.
        float PfNeighbour(TEdge e, float s, float sm, out TEdge nb)
        {
            nb = null; float best = -1f;
            Vector3 p = e.PosAt(s), d = e.DirAt(s), rr = Right(d) * sm; p.Y = 0f;
            foreach (var o in sc.Graph.Edges.Values)
            {
                if (o == e || o.Pts.Count < 2) continue;
                Vector3 v = PfClosest(p, o.Pts) - p; v.Y = 0f;
                float lat = v.Dot(rr), along = v.Dot(d);
                if (lat < 2.5f || lat > PfMaxGap || Mathf.Abs(along) > 4f) continue;
                if (best < 0f || lat < best) { best = lat; nb = o; }
            }
            return best;
        }

        // One number per track face, left to right: d0=P1, u17=P2, A=P3, B=P4, C=P5, D=P6, E=P7, F=P8, G=P9, H=P10.
        // Accept split edge ids and hidden reverse twins as well as the original route-file names.
        static int PfNo(string id)
        {
            if (string.IsNullOrEmpty(id)) return 0;
            if (id.StartsWith("r~", System.StringComparison.Ordinal)) id = id.Substring(2);
            if (id == "d0" || id.StartsWith("d0~", System.StringComparison.Ordinal)) return 1;
            if (id == "u17" || id.StartsWith("u17~", System.StringComparison.Ordinal)) return 2;
            if (id.StartsWith("sc_yard_a", System.StringComparison.Ordinal)) return 3;
            if (id.StartsWith("sc_yard_b", System.StringComparison.Ordinal)) return 4;
            if (id.StartsWith("sc_yard_c", System.StringComparison.Ordinal)) return 5;
            if (id.StartsWith("sc_yard_d", System.StringComparison.Ordinal)) return 6;
            if (id.StartsWith("sc_yard_e", System.StringComparison.Ordinal)) return 7;      // v5.75: tracks E-H (YardExtension.cs) are Platforms 7-10
            if (id.StartsWith("sc_yard_f", System.StringComparison.Ordinal)) return 8;
            if (id.StartsWith("sc_yard_g", System.StringComparison.Ordinal)) return 9;
            if (id.StartsWith("sc_yard_h", System.StringComparison.Ordinal)) return 10;
            return 0;
        }

        // Every Secunderabad platform is full length so all ten end on the same line (the throat in SecunderabadSketchStation.cs is clear of them).
        // v5.75 used shorter Platforms 6, 7 and 10 to stay clear of the old yard junctions; the sketch throat does not need that, and the odd lengths made the platforms look misaligned.
        // DRAFT: the Moula Ali platform lines (d7 and u10) get the length of the 670 m platform model (only when the Moula Ali rebuild is in this route).
        static float PfPlatLen(string id, float full)
        {
            if (MoulaliStation.Applied && (id == "d7" || id == "u10")) return MoulaliStation.PlatLen;
            return full;
        }

        // v5.76: Charlapalli platform numbers, west to east: 1 and 2 are the new tracks, 3 the Down loop, 4 the Down main, 5 the Up main, 6 the Up loop.
        static int PfChzNo(string id)
        {
            switch (id)
            {
                case "dl_chz_p1": return 1;
                case "ul_chz_p2": return 2;
                case "dl_two": return 3;
                case "d12": return 4;
                case "u5": return 5;
                case "ul_two": return 6;
            }
            return 0;
        }

        static string PfLabel(TEdge edge)
        {
            int n = edge == null ? 0 : PfNo(edge.Id);
            if (n == 0 && edge != null) n = PfChzNo(edge.Id);
            return n == 0 ? null : "PLATFORM " + n;
        }

        // The foot-over-bridge stairs come down here: no roof, lights or benches.
        bool PfFobZone(Vector3 p)
        {
            if (!secFobOk) return false;
            Vector3 v = p - secFobC; v.Y = 0f;
            float along = v.Dot(secFobD), lat = Mathf.Abs(v.Dot(Right(secFobD)));
            return along > -4.5f && along < 18f && lat < 11.5f;
        }

        // One 40 m piece of a platform. w = width, far = a track runs along the far edge too.
        void PfPiece(TEdge e, float s0, float e1, float sm, float w, bool far, bool endPiece, string label, string reverseLabel, TStation secSt)
        {
            if (secSt != null) RTSecInitFob(secSt);
            float len = e1 - s0, mid = (s0 + e1) * .5f; secIdx++;
            Vector3 pp = e.PosAt(mid), dd = e.DirAt(mid), up = Vector3.Up; Basis qq = Basis.LookingAt(dd, up); Vector3 rr = Right(dd) * sm;
            float L = len + .2f, xe = SecEdge, xc = xe + w * .5f, xf = xe + w;
            float topA = xe + .4f, topB = far ? xf - .4f : xf;
            secBody.Add(Xf(qq, pp + rr * xc + up * .70f, new Vector3(w, 1.40f, L)));
            secTopL.Add(Xf(qq, pp + rr * ((topA + topB) * .5f) + up * 1.44f, new Vector3(topB - topA, .04f, L)));
            secCop.Add(Xf(qq, pp + rr * (xe + .2f) + up * 1.455f, new Vector3(.40f, .07f, L)));
            secRed.Add(Xf(qq, pp + rr * (xe + .06f) + up * 1.495f, new Vector3(.10f, .012f, L)));
            secTac.Add(Xf(qq, pp + rr * (xe + .75f) + up * 1.468f, new Vector3(.50f, .016f, L)));
            if (far)
            {
                secCop.Add(Xf(qq, pp + rr * (xf - .2f) + up * 1.455f, new Vector3(.40f, .07f, L)));
                secRed.Add(Xf(qq, pp + rr * (xf - .06f) + up * 1.495f, new Vector3(.10f, .012f, L)));
                secTac.Add(Xf(qq, pp + rr * (xf - .75f) + up * 1.468f, new Vector3(.50f, .016f, L)));
            }
            else
            {
                SbmRailRun(e, s0, e1, sm, xf - .15f);      // v5.23: no railing along the station building and wall (the doors open onto the platform)
                for (float u = s0 + 1.5f; u < e1; u += 3f)
                {
                    if (SbmInZone(e, u)) continue;
                    Vector3 pu = e.PosAt(u), du = e.DirAt(u); Basis qu = Basis.LookingAt(du, up); Vector3 ru = Right(du) * sm;
                    secPost.Add(Xf(qu, pu + ru * (xf - .15f) + up * (SecTop + .5f), new Vector3(.06f, 1.0f, .06f)));
                }
            }
            for (float u = s0 + 5f; u < e1; u += 10f)
            {
                Vector3 pu = e.PosAt(u), ru = Right(e.DirAt(u)) * sm;
                fxPlat.Add(pu + ru * xc); fxPlat.Add(pu + ru * (xe + w * .25f)); fxPlat.Add(pu + ru * (xe + w * .75f));      // keeps signs off the platform
            }
            if (endPiece) return;

            float rA, rB;
            if (far) { float rw = Mathf.Clamp(w - 3.0f, 1.6f, 5.4f); rA = xc - rw * .5f; rB = xc + rw * .5f; }
            else { rA = xe + 2.45f; rB = xf - .4f; }
            float rW = rB - rA, rC = (rA + rB) * .5f;

            if (shdOn) { ulong tShd = Time.GetTicksUsec(); ShdRoof(e, s0, e1, sm, w, far); StartTimerAuto.Acc("pf: shed roofs", tShd); }      // v5.24: the new blue shed (roof, columns and lights of every 10 m bay)
            else
            {
                for (float u = s0 + 3f; u < e1; u += 6f)
                {
                    Vector3 pu = e.PosAt(u), du = e.DirAt(u); Basis qu = Basis.LookingAt(du, up); Vector3 ru = Right(du) * sm;
                    if (PfFobZone(pu + ru * xc)) continue;
                    secLight.Add(Xf(qu, pu + ru * rC + up * 5.02f, new Vector3(.14f, .07f, 1.3f)));
                }
            }
            if (PfFobZone(pp + rr * xc)) return;

            if (!shdOn)
            {
                secRoof.Add(Xf(qq, pp + rr * rC + up * 5.2f, new Vector3(rW, .12f, L)));
                for (float u = s0 + 5f; u < e1; u += 10f)
                {
                    Vector3 pu = e.PosAt(u), du = e.DirAt(u); Basis qu = Basis.LookingAt(du, up); Vector3 ru = Right(du) * sm;
                    secBeam.Add(Xf(qu, pu + ru * rC + up * 5.0f, new Vector3(rW, .20f, .18f)));
                    secCol.Add(Xf(qu, pu + ru * (rB - .2f) + up * ((SecTop + 5.14f) * .5f), new Vector3(.28f, 5.14f - SecTop, .28f)));
                    if (far) secCol.Add(Xf(qu, pu + ru * (rA + .2f) + up * ((SecTop + 5.14f) * .5f), new Vector3(.28f, 5.14f - SecTop, .28f)));
                }
            }
            if (len >= 25f)
            {
                float bs = s0 + len * .5f + 6f;
                Vector3 pb = e.PosAt(bs), db = e.DirAt(bs); Basis qb = Basis.LookingAt(db, up); Vector3 rb = Right(db) * sm;
                if (!PfFobZone(pb + rb * xc))
                {
                    float xs = far ? xc : xe + 2.9f;
                    for (int k = 0; k < 2; k++)
                    {
                        Vector3 bc = pb + qb.Z * (k == 0 ? -4.4f : 4.4f) + rb * xs;
                        secSeat.Add(Xf(qb, bc + up * (SecTop + .46f), new Vector3(.50f, .06f, 2.2f)));
                        secBack.Add(Xf(qb, bc + rb * .27f + up * (SecTop + .80f), new Vector3(.06f, .50f, 2.2f)));
                        secLeg.Add(Xf(qb, bc + qb.Z * .9f + up * (SecTop + .23f), new Vector3(.40f, .46f, .08f)));
                        secLeg.Add(Xf(qb, bc - qb.Z * .9f + up * (SecTop + .23f), new Vector3(.40f, .46f, .08f)));
                    }
                }
            }
            if (label != null && secIdx % 2 == 0)
            {
                ulong tTx = Time.GetTicksUsec();
                Vector3 bp = pp + rr * xc + up * 4.2f;
                secSign.Add(Xf(qq, bp, new Vector3(Mathf.Min(2.6f, w - 1.0f), 1.0f, .08f)));
                FxInit();
                var r1 = FxRoot(Basis.LookingAt(dd, up), bp - dd * .05f); var r2 = FxRoot(Basis.LookingAt(-dd, up), bp + dd * .05f);
                string otherFace = string.IsNullOrEmpty(reverseLabel) ? label : reverseLabel;
                float em1 = label.Length > 12 ? .34f : .5f, em2 = otherFace.Length > 12 ? .34f : .5f;
                Far(FxText(r1, label, Vector3.Zero, em1, Colors.White), 160f);
                Far(FxText(r2, otherFace, Vector3.Zero, em2, Colors.White), 160f);
                StartTimerAuto.Acc("pf: text boards", tTx);      // v5.185: timer line
            }
        }

        // v5.152: a smooth slope at a platform end, the same on every station (it was three blocky steps). It is one thick tilted slab, so there is no gap under it,
        // with the platform's top, coping, red edge line and tactile strip laid on it.
        void PfRamp(TEdge e, float s, float dirSign, float sm, float w)
        {
            const float Run = 12f, Top = 1.40f, Thick = 1.50f;
            Vector3 p = e.PosAt(s), dd = e.DirAt(s), d = dd * dirSign, rr = Right(dd) * sm;
            float ang = Mathf.Atan2(Top - .03f, Run), ca = Mathf.Cos(ang), sa = Mathf.Sin(ang), Lr = Run / ca + .3f;
            Vector3 t = d * ca - Vector3.Up * sa, n = Vector3.Up * ca + d * sa;
            Basis b = new Basis(Right(d).Normalized(), n, -t);
            Vector3 topMid = p + d * (Run * .5f) + Vector3.Up * ((Top + .03f) * .5f) + rr * (SecEdge + w * .5f);
            secBody.Add(Xf(b, topMid - n * (Thick * .5f), new Vector3(w, Thick, Lr)));
            secTopL.Add(Xf(b, topMid + n * .02f + rr * ((.4f + (w - .4f) * .5f) - w * .5f), new Vector3(w - .4f, .04f, Lr)));
            secCop.Add(Xf(b, topMid + n * .05f + rr * (.2f - w * .5f), new Vector3(.40f, .07f, Lr)));
            secRed.Add(Xf(b, topMid + n * .06f + rr * (.06f - w * .5f), new Vector3(.10f, .012f, Lr)));
            secTac.Add(Xf(b, topMid + n * .03f + rr * (.75f - w * .5f), new Vector3(.50f, .016f, Lr)));
        }

        // Replaces BuildStations (MainWorld.cs). Platforms are 620 m long and follow the track, even across edge joins.
        void PfBuildStations()
        {
            const float PlatLen = 620f, Piece = 40f;
            int strmFirst = GetChildCount();      // v5.91: first child added by the station build (station streaming, scenery upgrade)
            fxPlat.Clear();
            var built = new HashSet<string>();
            ulong tPf = Time.GetTicksUsec();      // v5.185: timer line (whole station build)
            foreach (var st in sc.Graph.Stations)
            {
                try
                {
                    bool sec = RTIsSec(st); float w0 = SecW;
                    shdSec = sec; shdOn = sec || st.Name.StartsWith("Char");                    // v5.24: new sheds at Secunderabad and Charlapalli
                    if (shdOn) { ulong tMk = Time.GetTicksUsec(); ShdCollectMasts(); StartTimerAuto.Acc("pf: shed masts", tMk); }
                    float bLo = 0f, bS0 = 0f, bS1 = 0f;
                    if (sec && st.Edge.Id == "d0") { SbmPlan(st, out bLo, out bS0, out bS1); sbmEdgeId = "d0"; sbmS0 = bLo; sbmS1 = bS1; }     // v5.24: the building and wall cover the whole of Platform 1
                    for (int pass = 0; pass < 1; pass++)       // v62: only the station's own side (a platform between two tracks is built once, from either track)
                    {
                        float sm = (st.Side == "L" ? -1f : 1f) * (pass == 0 ? 1f : -1f);
                        float platLen = PfPlatLen(st.Edge.Id, PlatLen);
                        float midS = Mathf.Clamp(st.Offset - platLen * .5f, 1f, Mathf.Max(1f, st.Edge.Length - 1f));
                        ulong tNb = Time.GetTicksUsec(); TEdge nb; float lat = PfNeighbour(st.Edge, midS, sm, out nb); StartTimerAuto.Acc("pf: neighbour scan", tNb);
                        float w = SecW; bool far = false;
                        if (lat > 0f && nb != null && lat - 2f * SecEdge <= 12f)
                        {
                            w = lat - 2f * SecEdge;
                            if (w < 2.5f) continue;                   // tracks too close together for a platform (the two main lines)
                            string key = string.CompareOrdinal(st.Edge.Id, nb.Id) < 0 ? st.Edge.Id + "|" + nb.Id : nb.Id + "|" + st.Edge.Id;
                            if (!built.Add(key)) continue;            // already built from the track on the other side of it
                            far = true;
                        }
                        else if (pass == 1) continue;
                        if (!far && MoulaliStation.Applied && (st.Edge.Id == "d7" || st.Edge.Id == "u10")) w = MoulaliStation.PlatW;      // DRAFT: Moula Ali side platforms are 10 m wide
                        if (pass == 0) w0 = w;
                        bool named = sec || st.Name.StartsWith("Char");      // v5.76: Charlapalli platforms carry number boards too
                        string label = named ? PfLabel(st.Edge) : null;
                        string reverseLabel = named ? (far ? PfLabel(nb) : label) : null;

                        var e = st.Edge; float hi = Mathf.Min(e.Length, st.Offset + 10f), remain = platLen;
                        for (int guard = 0; remain > 1f && e != null && guard < 6; guard++)
                        {
                            float lo = Mathf.Max(0f, hi - remain);
                            ulong tPc = Time.GetTicksUsec();
                            for (float s0 = lo; s0 < hi - 1f; s0 += Piece)
                            {
                                float e1 = Mathf.Min(s0 + Piece, hi);
                                PfPiece(e, s0, e1, sm, w, far, e1 >= hi - .5f || s0 <= lo + .5f, label, reverseLabel, sec ? st : null);
                            }
                            StartTimerAuto.Acc("pf: pieces (all, incl. roofs and boards)", tPc);
                            if (guard == 0) PfRamp(e, hi, 1f, sm, w);
                            if (lo > 0f || remain - (hi - lo) <= 1f || PredOf(e) == null) PfRamp(e, lo, -1f, sm, w);
                            remain -= hi - lo;
                            if (lo > 0f) break;
                            e = PredOf(e); if (e != null) hi = e.Length;
                        }
                    }
                    if (sec && st.Edge.Id == "d0")
                    {
                        // The main station building stands directly behind Platform 1, with a wall along the rest of it (MainSecBuilding.cs).
                        ulong tBd = Time.GetTicksUsec();
                        float cs = (bS0 + bS1) * .5f, sm0 = st.Side == "L" ? -1f : 1f;
                        SbmBuild(st.Edge, cs, sm0, SecEdge + w0, bLo, bS0);
                        Tag(st.Name, st.Edge.PosAt(cs) + Right(st.Edge.DirAt(cs)) * sm0 * 3.5f + Vector3.Up * 8f, Colors.Yellow);
                        StartTimerAuto.Acc("pf: station building", tBd);
                    }
                }
                catch (System.Exception ex) { GD.PrintErr("Platform build failed at " + st.Name + ": " + ex.Message); }
            }
            StartTimerAuto.Acc("pf: all stations loop", tPf);
            ulong tFin = Time.GetTicksUsec();
            ShdFinish();
            StartTimerAuto.Acc("pf: shed finish", tFin); tFin = Time.GetTicksUsec();
            RTSecFinish();
            StartTimerAuto.Acc("pf: Secunderabad finish", tFin); tFin = Time.GetTicksUsec();
            StrmScenery(strmFirst);               // v5.91: station streaming and the scenery upgrade (MainStreaming.cs, MainScenery2.cs)
            StartTimerAuto.Acc("pf: station streaming", tFin);
        }
    }
}
