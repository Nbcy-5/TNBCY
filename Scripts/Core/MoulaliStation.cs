using System.Collections.Generic;
using Godot;

namespace TNBCY
{
    // Moula Ali rebuilt from the hand-drawn sketch (photos 1000301953.jpg = station plan, 1000301955.jpg = approach and station start,
    // markup_1454047390155581122.jpg = the circled station start with its crossovers, markup_577686707686906892.jpg = the tracks extended with rail ends).
    //
    // Sketch, from west (platform 1) to east (platform 2):
    //   [yard: loco shed, workshop shed, two coach tracks ending at rail ends]  |  cement wall  |  PLATFORM 1  |  Down platform line  |  Down skip line  |  Up skip line  |  Up platform line  |  PLATFORM 2  |  cement wall
    // The two approach tracks arrive side by side and run straight through the middle of the station (the loop / skip-station lines) and on to the main line after the station.
    // The two platform lines BRANCH OFF them with a short diagonal at the station start (the START THROAT) and MERGE BACK with the same kind of diagonal at the far end (the END THROAT).
    // There is NO crossover between the Down and the Up lines. At the start the Up diagonal is longer and begins earlier than the Down one; at the end both are the same length.
    // Behind the start throat each platform line carries on straight towards Secunderabad as a short tail that ends at a rail end (buffer stop), on the Down side and on the Up side.
    // A yard track leaves the Down line before the station and runs up to the yard. A water tank stands at the far end.
    // The tracks reach the station by two curved tracks that bend through the last kilometre before the station start (node D2600 / U2600).
    //
    // What this class changes in the route data (once, at start-up, before the track graph is built; see ExtraSignals.Add, which calls it first):
    //  1. CURVES: the Down and Up mains bend out and back (a smooth 15 m bump, smallest radius about 1.4 km) over the last 650 m of d5 / u12, which end at D2500 / U2500.
    //  2. PLATFORM LINES: d7 (Down) and u10 (Up) leave the approach tracks at D2600 / U2600 by an S-shaped diagonal 7.75 m outwards (130 m Down, 170 m Up),
    //     run along the platforms and come back at D3800 / U3800 (140 m each). The stop marks stay on them, so the timetable trains and the controller work as before.
    //  3. SKIP LINES: dl_one / ul_one are now straight, in the middle, 4.5 m apart (they are the approach tracks carried straight through). They are still the loop lines of the controller.
    //  4. After the station d8 / u9 and the rest of the route are untouched: both lines carry on to the main line and Ghatkesar exactly as before.
    //  5. TAILS: mly_t1 (Down side, 170 m) and mly_t4 (Up side, 300 m) are the platform lines carried on behind the start throat to a rail end. They are separate dead-end tracks that
    //     touch the platform line where its diagonal ends, and no train is routed onto them (they are not connected to the route).
    //     v5.155: the Down tail was 250 m and its rail end stood inside the yard lead (the lead from D2500 crosses the tail line 22 m before the old rail end,
    //     so the tail lay on top of the yard track). The Down tail now ends 40 m past D2600, where the lead is still more than 5 m away.
    //  6. YARD: a new track leaves the Down main at D2500 (third way out of that switch, before the station), runs west and splits into two coach tracks that end at buffer stops.
    //     Every switch still defaults to MAIN (the new edges are added after the existing ones).
    //  7. The Up stop mark moves 40 m (2335.1 -> 2375.1) so both platforms stand opposite each other (z -7012 to -7682).
    // Platform size (Main.PfBuildStations, MainPlatforms.cs): 670 m long and 10 m wide, the size of the Indian Railway platform model.
    // The scenery (walls, foot over bridge, sheds, water tank, stabled coaches, buffer stops) is in Scripts/MainMoulali.cs.
    //
    // Everything is all-or-nothing: the new data is worked out first and the route is only changed when every check passes.
    // Enabled = false switches the whole thing off. NOT built or run yet (no Godot in the chat): build it and look at the station before merging.
    public static class MoulaliStation
    {
        public static bool Enabled = true;
        public static bool Applied;

        public const float XDown = -247.09f, XUp = -242.59f;            // the plain mains of the route file (4.5 m apart): in the station they are the skip lines
        public const float Shift = 7.75f;                                  // each platform line stands this far outside its main
        public const float XPlatDown = XDown - Shift, XPlatUp = XUp + Shift;      // -254.84 and -234.84
        public const float HumpStart = 850f, HumpEnd = 1500f, HumpAmp = 15f;      // metres from D1900 along d5: the curves before the station, and how far they bend out (east)
        public const float ThroatDown = 130f, ThroatUp = 170f, ThroatEnd = 140f, SStep = 13.5f;     // length of the diagonal at the start throat (Down, Up) and at the end throat (both), as drawn
        public const float TailDownBeyond = 40f, TailUpBeyond = 130f;           // how far the tails reach past the start nodes D2600 / U2600 towards Secunderabad (the Down tail stops short of the yard lead, see 5.)
        public const float PlatLen = 670f, PlatW = 10f;                   // platform size (the platform model is 670 m x 10 m)
        public const float UpStopOffset = 2375.1f;                        // new stop mark of the Up platform line (u10)
        public const float Yard1X = XPlatDown - 38f, Yard2X = XPlatDown - 44f;    // the two coach tracks of the yard, west of the Down platform line
        public const float LeadLen = 520f, Y2OutLen = 100f, YardLen = 850f;
        public const string EdgeLead = "mly_lead", EdgeY1 = "mly_y1_run", EdgeY2Out = "mly_y2_out", EdgeY2 = "mly_y2_run", EdgeT1 = "mly_t1", EdgeT4 = "mly_t4";

        static float W(float q) { q = Mathf.Clamp(q, 0f, 1f); return q * q * (3f - 2f * q); }

        static List<float> P(float x, float z) { return new List<float> { x, z }; }

        static void Need(bool ok, string why) { if (!ok) throw new System.Exception(why); }

        static NodeSpec NodeOf(NetworkSpec net, string id)
        {
            NodeSpec n = net.nodes.Find(x => x.id == id);
            if (n == null) throw new System.Exception("node " + id + " not found");
            return n;
        }

        static EdgeSpec EdgeOf(NetworkSpec net, string id)
        {
            EdgeSpec e = net.edges.Find(x => x.id == id);
            if (e == null) throw new System.Exception("edge " + id + " not found");
            return e;
        }

        // how far the main bends out to the east, t = metres from D1900 along the straight (0 outside the curved part, 0 slope at both ends)
        static float Hump(float t)
        {
            if (t <= HumpStart || t >= HumpEnd) return 0f;
            float sn = Mathf.Sin(Mathf.Pi * (t - HumpStart) / (HumpEnd - HumpStart));
            return HumpAmp * sn * sn;
        }

        // evenly spaced points between two z values (end points not included); xOf(fraction, z) gives the x of each
        static List<List<float>> Via(float z0, float z1, float step, System.Func<float, float, float> xOf)
        {
            var v = new List<List<float>>();
            int cnt = Mathf.Max(2, Mathf.RoundToInt(Mathf.Abs(z1 - z0) / step));
            for (int k = 1; k < cnt; k++)
            {
                float fr = k / (float)cnt, zz = z0 + (z1 - z0) * fr;
                v.Add(P(xOf(fr, zz), zz));
            }
            return v;
        }

        // a platform line: S-shaped diagonal out of the approach track (sA long), straight along the platforms, S-shaped diagonal back (sB long); z runs from z0 in direction zSign
        static List<List<float>> PlatVia(float z0, float zSign, float total, float xStart, float xEnd, float sA, float sB)
        {
            var l = new List<List<float>>();
            int nA = Mathf.Max(4, Mathf.RoundToInt(sA / SStep)), nB = Mathf.Max(4, Mathf.RoundToInt(sB / SStep));
            float stA = sA / nA, stB = sB / nB;
            System.Func<float, float> xAt = q => xStart + (xEnd - xStart) * Mathf.Min(W(q / sA), W((total - q) / sB));
            for (int k = 1; k <= nA; k++) { float d1 = k * stA; l.Add(P(xAt(d1), z0 + zSign * d1)); }
            for (float d2 = sA + 200f; d2 < total - sB - 1f; d2 += 200f) l.Add(P(xEnd, z0 + zSign * d2));
            float s2 = total - sB;
            l.Add(P(xEnd, z0 + zSign * s2));
            for (int k = 1; k < nB; k++) { float d3 = s2 + k * stB; l.Add(P(xAt(d3), z0 + zSign * d3)); }
            return l;
        }

        static EdgeSpec Mk(string id, string from, string to, string turnout, List<List<float>> via, float limit, string dir = "D")
        {
            var e = new EdgeSpec { id = id, fromNode = from, toNode = to, turnout = turnout, gradientPermil = 0f, curveRadiusM = 0f, speedLimitKmh = limit, dir = dir, baseId = id, baseStart = 0f };
            if (via != null) e.via = via;
            return e;
        }

        // Called first thing in ExtraSignals.Add (before the new tracks of NewTracks.cs are laid beside the Down main), on the plain route data.
        public static void Apply(NetworkSpec net)
        {
            Applied = false;
            try
            {
                if (!Enabled || net == null || net.nodes == null || net.edges == null || net.stations == null) return;
                if (net.edges.Exists(x => x.id == EdgeLead)) { Applied = true; return; }

                NodeSpec d19 = NodeOf(net, "D1900"), d25 = NodeOf(net, "D2500"), d26 = NodeOf(net, "D2600"), d38 = NodeOf(net, "D3800"), d39 = NodeOf(net, "D3900");
                NodeSpec u19 = NodeOf(net, "U1900"), u25 = NodeOf(net, "U2500"), u26 = NodeOf(net, "U2600"), u38 = NodeOf(net, "U3800"), u39 = NodeOf(net, "U3900");
                EdgeSpec ed5 = EdgeOf(net, "d5"), ed6 = EdgeOf(net, "d6"), ed7 = EdgeOf(net, "d7"), ed8 = EdgeOf(net, "d8"), edl = EdgeOf(net, "dl_one");
                EdgeSpec eu12 = EdgeOf(net, "u12"), eu11 = EdgeOf(net, "u11"), eu10 = EdgeOf(net, "u10"), eu9 = EdgeOf(net, "u9"), eul = EdgeOf(net, "ul_one");

                Need(ed5.fromNode == "D1900" && ed5.toNode == "D2500" && ed6.fromNode == "D2500" && ed6.toNode == "D2600" && ed7.fromNode == "D2600" && ed7.toNode == "D3800"
                     && ed8.fromNode == "D3800" && ed8.toNode == "D3900" && edl.fromNode == "D2600" && edl.toNode == "D3800", "the Down edges are not as expected");
                Need(eu12.fromNode == "U2500" && eu12.toNode == "U1900" && eu11.fromNode == "U2600" && eu11.toNode == "U2500" && eu10.fromNode == "U3800" && eu10.toNode == "U2600"
                     && eu9.fromNode == "U3900" && eu9.toNode == "U3800" && eul.fromNode == "U3800" && eul.toNode == "U2600", "the Up edges are not as expected");
                foreach (var dn in new[] { d19, d25, d26, d38, d39 }) Need(Mathf.Abs(dn.x - XDown) < .05f, "node " + dn.id + " is not on the Down main");
                foreach (var un in new[] { u19, u25, u26, u38, u39 }) Need(Mathf.Abs(un.x - XUp) < .05f, "node " + un.id + " is not on the Up main");
                Need(d19.z > d25.z && d25.z > d26.z && d26.z > d38.z && d38.z > d39.z, "the Down nodes are not in order");
                Need(Mathf.Abs(u19.z - d19.z) < .5f && Mathf.Abs(u25.z - d25.z) < .5f && Mathf.Abs(u26.z - d26.z) < .5f && Mathf.Abs(u38.z - d38.z) < .5f && Mathf.Abs(u39.z - d39.z) < .5f, "the Up nodes do not face the Down nodes");
                Need(d19.z - d25.z >= HumpEnd - .5f, "d5 is too short for the curves");
                float total = d26.z - d38.z;
                Need(total > ThroatUp + ThroatEnd + 400f && Mathf.Abs((u26.z - u38.z) - total) < .5f, "the station section is too short");
                foreach (var nd in net.nodes) Need(!nd.id.StartsWith("MLY_", System.StringComparison.Ordinal), "a Moula Ali node already exists");
                NetStationSpec upStop = net.stations.Find(x => x.edge == "u10" && x.name != null && x.name.StartsWith("Moula", System.StringComparison.Ordinal));
                Need(upStop != null, "the Up stop of Moula Ali is missing");

                // ---- work everything out first
                float zA = d19.z;
                var viaD5 = Via(d19.z, d25.z, 25f, (fr, zz) => XDown + Hump(zA - zz));
                var viaU12 = Via(u25.z, u19.z, 25f, (fr, zz) => XUp + Hump(zA - zz));
                // Down: start throat at D2600 (the SC end), end throat at D3800. Up runs the other way (from U3800), so its start throat (at U2600) is the END of its edge: 170 m there, 140 m at U3800.
                var platD = PlatVia(d26.z, -1f, total, XDown, XPlatDown, ThroatDown, ThroatEnd);
                var platU = PlatVia(u38.z, 1f, total, XUp, XPlatUp, ThroatEnd, ThroatUp);

                float zJ = d25.z - LeadLen, zY2 = zJ - Y2OutLen, zEnd = zJ - YardLen;
                var leadVia = new List<List<float>>();
                int nl = Mathf.RoundToInt(LeadLen / 15f);
                for (int k = 1; k < nl; k++) { float fr = k / (float)nl; leadVia.Add(P(XDown + (Yard1X - XDown) * W(fr), d25.z - LeadLen * fr)); }
                var y2Via = new List<List<float>>();
                int n2 = Mathf.RoundToInt(Y2OutLen / 12.5f);
                for (int k = 1; k < n2; k++) { float fr = k / (float)n2; y2Via.Add(P(Yard1X + (Yard2X - Yard1X) * W(fr), zJ - Y2OutLen * fr)); }

                // the tails: from the point where each platform line's diagonal ends, straight back towards Secunderabad to a rail end
                float zPD = d26.z - ThroatDown, zPU = u26.z - ThroatUp;

                var newNodes = new List<NodeSpec>
                {
                    new NodeSpec { id = "MLY_J2", x = Yard1X, z = zJ, type = "plain" },
                    new NodeSpec { id = "MLY_Y1_END", x = Yard1X, z = zEnd, type = "buffer" },
                    new NodeSpec { id = "MLY_Y2_A", x = Yard2X, z = zY2, type = "plain" },
                    new NodeSpec { id = "MLY_Y2_END", x = Yard2X, z = zEnd, type = "buffer" },
                    new NodeSpec { id = "MLY_T1P", x = XPlatDown, z = zPD, type = "plain" },
                    new NodeSpec { id = "MLY_T1E", x = XPlatDown, z = d26.z + TailDownBeyond, type = "buffer" },
                    new NodeSpec { id = "MLY_T4P", x = XPlatUp, z = zPU, type = "plain" },
                    new NodeSpec { id = "MLY_T4E", x = XPlatUp, z = u26.z + TailUpBeyond, type = "buffer" }
                };
                // MAIN first: at MLY_J2 the first coach track is the main way out, the second one branches off it
                var newEdges = new List<EdgeSpec>
                {
                    Mk(EdgeLead, "D2500", "MLY_J2", "L", leadVia, 25f),
                    Mk(EdgeY1, "MLY_J2", "MLY_Y1_END", "", null, 25f),
                    Mk(EdgeY2Out, "MLY_J2", "MLY_Y2_A", "L", y2Via, 25f),
                    Mk(EdgeY2, "MLY_Y2_A", "MLY_Y2_END", "", null, 25f),
                    Mk(EdgeT1, "MLY_T1P", "MLY_T1E", "", null, 15f, "U"),
                    Mk(EdgeT4, "MLY_T4P", "MLY_T4E", "", null, 15f, "U")
                };

                // ---- change the route (the nodes stay where they are: the approach tracks run straight into the middle of the station)
                ed5.via = viaD5; ed5.curveRadiusM = 1400f;
                eu12.via = viaU12; eu12.curveRadiusM = 1400f;
                ed7.via = platD; eu10.via = platU;                                   // the platform lines branch off at the start throat and merge back at the end throat
                edl.via = new List<List<float>>(); edl.turnout = "R"; edl.speedLimitKmh = 100f;      // the skip lines run straight
                eul.via = new List<List<float>>(); eul.turnout = "R"; eul.speedLimitKmh = 100f;
                upStop.offsetM = UpStopOffset;
                net.nodes.AddRange(newNodes);
                net.edges.AddRange(newEdges);
                Applied = true;
                GD.Print("Moula Ali rebuilt from the sketch: curves before the station, start and end throats, platform lines with tails, yard with two coach tracks");
            }
            catch (System.Exception ex) { Applied = false; GD.PrintErr("Moula Ali not rebuilt: " + ex.Message); }
        }
    }
}
