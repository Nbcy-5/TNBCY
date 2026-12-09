using System.Collections.Generic;
using Godot;

namespace TNBCY
{
    // v5.76: Charlapalli gets two more platform tracks, after the station sketch (P1 Down, P2 Up, with a platform between them).
    //  - Both are loop lines in the same style as dl_two / ul_two: they leave and rejoin the mains at the same nodes (D5000 -> D6200 and U6200 -> U5000),
    //    so the dispatcher lists them as loop platforms and every switch still defaults to MAIN (the new edges are added after the existing ones).
    //  - "dl_chz_p1" is the Down track, 23.25 m west of the Down main, 15.5 m beyond the existing Down loop.
    //  - "ul_chz_p2" is the Up track, 20 m west of the Up main, in the 7.75 m gap between P1 and the existing Down loop (which becomes Platform 3).
    //    To get there it crosses the Down main and the Down loop near the points, as the diagonals of the sketch do.
    //  - Two stop-less station entries on P2 make the platform builder put a platform on each side of it: P1|P2 and P2|Down loop.
    // Everything is all-or-nothing: if anything goes wrong the route is left exactly as it was.
    public static class CharlapalliYard
    {
        const float CurveLen = 250f;        // length of the S-curve at each end
        const float Step = 12.5f;           // spacing of the points along a curve
        const float P1Shift = 23.25f;       // sideways distance from the Down main to P1 (west)
        const float P2Shift = 20f;          // sideways distance from the Up main to P2 (west)
        const float StopOffsetP2 = 2354f;   // same place along the route as the stop marks of Platforms 4 and 5

        static float W(float u) { u = Mathf.Clamp(u, 0f, 1f); return u * u * (3f - 2f * u); }

        static List<float> Pt(float x, float z) { return new List<float> { x, z }; }

        // Points of a track that leaves node 'from' sideways by 'shift', runs straight, and comes back to the main again at the other end.
        static List<List<float>> Via(float xMain, float shift, float z0, float dirZ, float total)
        {
            var pts = new List<List<float>>();
            float xOut = xMain - shift;
            int n = Mathf.RoundToInt(CurveLen / Step);
            for (int k = 1; k <= n; k++) { float s = k * Step; pts.Add(Pt(xMain - shift * W(s / CurveLen), z0 + dirZ * s)); }
            for (float s = CurveLen + 200f; s < total - CurveLen - 1f; s += 200f) pts.Add(Pt(xOut, z0 + dirZ * s));
            float s2 = total - CurveLen;
            pts.Add(Pt(xOut, z0 + dirZ * s2));
            for (int k = 1; k < n; k++) { float s = s2 + k * Step; pts.Add(Pt(xMain - shift * W((total - s) / CurveLen), z0 + dirZ * s)); }
            return pts;
        }

        public static void AddTracks(NetworkSpec net)
        {
            try
            {
                if (net == null || net.nodes == null || net.edges == null || net.stations == null) return;
                if (net.edges.Exists(e => e.id == "dl_chz_p1" || e.id == "ul_chz_p2")) return;
                foreach (string need in new[] { "d12", "dl_two", "u5", "ul_two" })
                    if (!net.edges.Exists(e => e.id == need)) return;
                NodeSpec d5 = net.nodes.Find(n => n.id == "D5000"), d6 = net.nodes.Find(n => n.id == "D6200");
                NodeSpec u5 = net.nodes.Find(n => n.id == "U5000"), u6 = net.nodes.Find(n => n.id == "U6200");
                if (d5 == null || d6 == null || u5 == null || u6 == null) return;
                float totalD = Mathf.Abs(d6.z - d5.z), totalU = Mathf.Abs(u5.z - u6.z);
                if (totalD < 4f * CurveLen || totalU < 4f * CurveLen) return;

                var p1 = new EdgeSpec
                {
                    id = "dl_chz_p1", fromNode = d5.id, toNode = d6.id, turnout = "L", via = Via(d5.x, P1Shift, d5.z, d6.z < d5.z ? -1f : 1f, totalD),
                    gradientPermil = 0f, curveRadiusM = 0f, speedLimitKmh = 30f, dir = "D"
                };
                var p2 = new EdgeSpec
                {
                    id = "ul_chz_p2", fromNode = u6.id, toNode = u5.id, turnout = "L", via = Via(u6.x, P2Shift, u6.z, u5.z > u6.z ? 1f : -1f, totalU),
                    gradientPermil = 0f, curveRadiusM = 0f, speedLimitKmh = 30f, dir = "U"
                };
                net.edges.Add(p1);
                net.edges.Add(p2);
                // platform P1|P2 (west side of P2) and platform P2|Down loop (east side of P2); no stop marks, so the dispatcher and the AI are not affected
                net.stations.Add(new NetStationSpec { name = "Charlapalli (CHZ) Platform 1", edge = p2.id, offsetM = StopOffsetP2, stop = false, side = "R", dwellS = 15f });
                net.stations.Add(new NetStationSpec { name = "Charlapalli (CHZ) Platform 2", edge = p2.id, offsetM = StopOffsetP2, stop = false, side = "L", dwellS = 15f });
                GD.Print("Charlapalli Platforms 1 and 2 added (tracks dl_chz_p1 and ul_chz_p2)");
            }
            catch (System.Exception ex) { GD.PrintErr("Charlapalli Platforms 1-2 not added: " + ex.Message); }
        }
    }
}
