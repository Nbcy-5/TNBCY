using System.Collections.Generic;
using Godot;

namespace TNBCY
{
    // DRAFT: complete rebuild of the Secunderabad Jn tracks from the user's hand-drawn sketch (photo 1000272032.jpg, turned 90 degrees).
    //
    // What the sketch says (left = platform end, the vertical line = platform starting points / signals, right = main lines):
    //  - P1..P10 are ten straight parallel tracks (top to bottom in the photo, x = -2.25 ... 61.85 m in the game, as before).
    //  - The Main line Down and the Main line Up are the P3 and P4 tracks, running on to the right (to Moula Ali / Charlapalli / Ghatkesar).
    //  - Everything else joins them by crossovers (13 slanting strokes). P1 -> P2 -> P3 step down; P5, P6, P7 step up to P4; P9 and P10 have
    //    two long diagonals up to the mains; some strokes cross each other and the other tracks (the intersections).
    //  - There are no ladders / fans of turnouts: every connection is a crossover between two straight tracks.
    //
    // How it is built (all coordinates come from the sketch: z = -1300 - 0.85 * (pixel - 470), the vertical line is z = -1300):
    //  - The old Secunderabad yard (tracks A-H, the ladder, the limit SC with its X1-X4 crossovers) is removed from the route data at start-up.
    //  - d0 (P1) and u17 (P2) stay as the platform tracks (same ids, so the train start, Platform 1, the station building and FOB keep working) but
    //    they now end in the throat. P3..P10 are straight chains of pieces; the piece with the platform keeps its old id (sc_yard_*_seg*) so the
    //    platform labels, timetable start edges and platform objects (MainPlatforms.cs) are untouched.
    //  - P3 / P4 end in two S-curves (sk_down_link, sk_up_link) that join the route at D900 / U900, so Moula Ali and Charlapalli are still connected.
    //  - Every track has a hidden reverse twin (r~id) so trains run both ways, as in LimitBuilder. Each crossover has its twin and guard signals.
    //  - Platform stop marks stay where they were (Up mark z = -675, Down mark so that the platform is the same box), starter signals stand at the vertical line.
    //
    // FIX (Platforms 6, 7, 8): a crossover only leads FORWARD (towards the platforms) for a train of its own direction. In the sketch strokes P5 -> P6 and P6 -> P7 leave
    // their track BEFORE the point where the P4 -> P5 stroke lands, and nothing at all led into P8 for an Up train, so a train coming from Moula Ali on the Up main (P4)
    // could never reach Platforms 6, 7 and 8 and the platform popup did not offer them. Two crossovers were added (xo_SK_p4_p6 and xo_SK_p4_p8) so that P4 reaches P6 directly
    // (and P7 through P6 -> P7) and P8 directly. FIX (alignment): all ten platforms are now 620 m long and end on the same line; the Down stop mark is on the same box as the Up one.
    //
    // FIX (Platform 10 to the Down line): the P10 stroke met P4 at pixel 1290, beyond the last turn from P4 to P3 (pixel 1250), so a train leaving P10 could only stay on the
    // Up main. It now meets P4 at pixel 1200, before that turn. P8 and P9 already meet P4 before it.
    //
    // Safe: if anything in the structure fails the route data is put back exactly as it was and the old station runs. Enabled = false switches it off.
    // NOT built or run yet (no Godot in the chat). Look at the throat in the game before merging.
    public static class SecunderabadSketchStation
    {
        public static bool Enabled = true;
        public static bool Applied;

        const float LineZ = -1300f, LinePx = 470f, MPerPx = 0.85f;                 // sketch pixel -> metres along the track
        const float BufferZ = -60f, MainFarZ = -2060f, StartSigZ = -1310f, UpMarkZ = -675f;
        const float TrackKmh = 40f, XoKmh = 30f;

        static float Z(float px) { return Mathf.Round(LineZ - (px - LinePx) * MPerPx); }
        static string NodeId(int n, float z) { return "SK_P" + n + "_" + (int)(-z); }

        // twin node id: D<->U on the first letter, "~r~" in the middle; the twin of a twin is the original
        static string Tw(string id)
        {
            if (id.Length > 4 && id.Substring(1, 3) == "~r~") return id.Substring(4);
            char c = id.Length > 0 ? id[0] : 'N';
            char f = c == 'D' ? 'U' : (c == 'U' ? 'D' : c);
            return f + "~r~" + id;
        }

        sealed class Trk { public int No; public float X, EndZ, PlatLen; public float[] Px; public string Plat, Side; }
        // Px = where crossovers attach to the track (sketch pixels); EndZ = where the track stops on the throat side (the mains run on to MainFarZ)
        static Trk[] MakeTracks()
        {
            return new Trk[]
            {
                new Trk { No = 1,  X = -2.25f, Px = new[] { 612f },                          EndZ = Z(1215f), Plat = "d0",  Side = "L", PlatLen = 620f },
                new Trk { No = 2,  X = 2.25f,  Px = new[] { 720f, 820f },                    EndZ = Z(1120f), Plat = "u17", Side = "L", PlatLen = 620f },
                new Trk { No = 3,  X = 12.65f, Px = new[] { 765f, 1000f, 1075f, 1340f },     EndZ = MainFarZ, Plat = "sc_yard_a_exit_seg1", Side = "R", PlatLen = 620f },
                // 982 and 1058 are the new departure points of xo_SK_p4_p6 and xo_SK_p4_p8 (z -1735 and -1800); 1200 is where the P10 stroke meets P4
                new Trk { No = 4,  X = 17.15f, Px = new[] { 620f, 875f, 930f, 982f, 1058f, 1140f, 1200f, 1250f }, EndZ = MainFarZ, Plat = "sc_yard_b_seg4", Side = "L", PlatLen = 620f },
                new Trk { No = 5,  X = 27.55f, Px = new[] { 710f, 945f },                    EndZ = Z(1310f), Plat = "sc_yard_c_exit_seg2", Side = "R", PlatLen = 620f },
                new Trk { No = 6,  X = 32.05f, Px = new[] { 735f, 810f },                    EndZ = Z(1305f), Plat = "sc_yard_d_seg2", Side = "L", PlatLen = 620f },
                new Trk { No = 7,  X = 42.45f, Px = new[] { 605f },                          EndZ = Z(1300f), Plat = "sc_yard_e_seg2", Side = "R", PlatLen = 620f },
                // 564 is the new landing point of xo_SK_p4_p8 (z -1380)
                new Trk { No = 8,  X = 46.95f, Px = new[] { 564f, 1320f },                   EndZ = MainFarZ, Plat = "sc_yard_f_seg2", Side = "L", PlatLen = 620f },
                new Trk { No = 9,  X = 57.35f, Px = new[] { 580f, 1085f, 1140f },            EndZ = MainFarZ, Plat = "sc_yard_g_seg2", Side = "R", PlatLen = 620f },
                new Trk { No = 10, X = 61.85f, Px = new[] { 735f, 825f },                    EndZ = MainFarZ, Plat = "sc_yard_h_seg2", Side = "L", PlatLen = 620f },
            };
        }

        // The 13 slanting strokes of the sketch (+ 2 added). From = the end nearer the main lines (right in the photo), To = the end nearer the platforms (left).
        sealed class Xo { public string Id; public int FromT; public float FromPx; public int ToT; public float ToPx; }
        static Xo[] MakeCrossovers()
        {
            return new Xo[]
            {
                new Xo { Id = "xo_SK_p2_p1",   FromT = 2,  FromPx = 720f,  ToT = 1,  ToPx = 612f },    // P1 -> P2 (steps down)
                new Xo { Id = "xo_SK_p3_p2",   FromT = 3,  FromPx = 1000f, ToT = 2,  ToPx = 820f },    // P2 -> P3 (steps down)
                new Xo { Id = "xo_SK_p3_p4",   FromT = 3,  FromPx = 765f,  ToT = 4,  ToPx = 620f },    // P4 -> P3
                new Xo { Id = "xo_SK_p3_p4b",  FromT = 3,  FromPx = 1075f, ToT = 4,  ToPx = 930f },    // P4 -> P3
                new Xo { Id = "xo_SK_p4_p3",   FromT = 4,  FromPx = 1250f, ToT = 3,  ToPx = 1075f },   // P3 -> P4
                new Xo { Id = "xo_SK_p3_p4c",  FromT = 3,  FromPx = 1340f, ToT = 4,  ToPx = 1250f },   // P4 -> P3
                new Xo { Id = "xo_SK_p4_p5",   FromT = 4,  FromPx = 875f,  ToT = 5,  ToPx = 710f },    // P5 -> P4
                new Xo { Id = "xo_SK_p5_p6",   FromT = 5,  FromPx = 945f,  ToT = 6,  ToPx = 810f },    // P6 -> P5
                new Xo { Id = "xo_SK_p6_p7",   FromT = 6,  FromPx = 735f,  ToT = 7,  ToPx = 605f },    // P7 -> P6
                new Xo { Id = "xo_SK_p4_p9",   FromT = 4,  FromPx = 1140f, ToT = 9,  ToPx = 580f },    // P9 -> P4 (long diagonal)
                new Xo { Id = "xo_SK_p4_p10",  FromT = 4,  FromPx = 1200f, ToT = 10, ToPx = 735f },    // P10 -> P4 (long diagonal)
                new Xo { Id = "xo_SK_p9_p10",  FromT = 9,  FromPx = 1085f, ToT = 10, ToPx = 825f },    // P10 -> P9
                new Xo { Id = "xo_SK_p8_p9",   FromT = 8,  FromPx = 1320f, ToT = 9,  ToPx = 1140f },   // P9 -> P8
                // ADDED: an Up train on P4 (coming from Moula Ali) must be able to reach Platforms 6, 7 and 8 (see the FIX note at the top)
                new Xo { Id = "xo_SK_p4_p6",   FromT = 4,  FromPx = 982f,  ToT = 6,  ToPx = 735f },    // P4 -> P6 (P7 follows through xo_SK_p6_p7)
                new Xo { Id = "xo_SK_p4_p8",   FromT = 4,  FromPx = 1058f, ToT = 8,  ToPx = 564f },    // P4 -> P8
            };
        }

        // The node a crossover end attaches to, in the Up-direction track graph (P1 is a Down track, so its Up-direction node is the hidden twin node).
        static string UpNode(int track, float z) { return track == 1 ? Tw(NodeId(1, z)) : NodeId(track, z); }

        // ---------------------------------------------------------------- entry point (called first thing in LimitBuilder.Expand)
        public static bool Apply(NetworkSpec net)
        {
            if (!Enabled || net == null || net.nodes == null || net.edges == null || net.signals == null || net.stations == null) return false;
            if (net.edges.Exists(e => e.id == "sk_up_link")) return true;
            var d0 = net.edges.Find(e => e.id == "d0"); var u17 = net.edges.Find(e => e.id == "u17");
            if (d0 == null || u17 == null || !net.nodes.Exists(n => n.id == "D900") || !net.nodes.Exists(n => n.id == "U900")
                || !net.nodes.Exists(n => n.id == "D0") || !net.nodes.Exists(n => n.id == "U0"))
            { GD.PrintErr("Secunderabad sketch station not built: d0 / u17 / D900 / U900 not found"); return false; }

            var nodes0 = new List<NodeSpec>(net.nodes); var edges0 = new List<EdgeSpec>(net.edges); var signals0 = new List<NetSignalSpec>(net.signals);
            var stations0 = new List<NetStationSpec>(net.stations); var limits0 = net.limits != null ? new List<LimitSpec>(net.limits) : null;
            string d0To = d0.toNode, u17From = u17.fromNode; var d0Via = d0.via; var u17Via = u17.via; string d0Dir = d0.dir, u17Dir = u17.dir;
            var u17Station = net.stations.Find(s => s.edge == "u17"); float u17Off = u17Station != null ? u17Station.offsetM : 0f;
            try
            {
                Build(net, d0, u17);
                Applied = true;
                return true;
            }
            catch (System.Exception ex)
            {
                GD.PrintErr("Secunderabad sketch station stopped safely (old station kept): " + ex.Message);
                net.nodes.Clear(); net.nodes.AddRange(nodes0); net.edges.Clear(); net.edges.AddRange(edges0); net.signals.Clear(); net.signals.AddRange(signals0);
                net.stations.Clear(); net.stations.AddRange(stations0);
                if (limits0 != null && net.limits != null) { net.limits.Clear(); net.limits.AddRange(limits0); }
                d0.toNode = d0To; u17.fromNode = u17From; d0.via = d0Via; u17.via = u17Via; d0.dir = d0Dir; u17.dir = u17Dir;
                if (u17Station != null) u17Station.offsetM = u17Off;
                Applied = false;
                return false;
            }
        }

        // ---------------------------------------------------------------- building
        static void Build(NetworkSpec net, EdgeSpec d0, EdgeSpec u17)
        {
            var tr = MakeTracks();
            string baseName = "Secunderabad Jn (SC)";
            var s0 = net.stations.Find(s => s.edge == "d0");
            if (s0 != null) { int i0 = s0.name.IndexOf(" Platform"); if (i0 > 0) baseName = s0.name.Substring(0, i0); }

            float p1Z = Z(tr[0].Px[0]), p2A = Z(tr[1].Px[0]), p2B = Z(tr[1].Px[1]);
            if (p2A > p2B) { float tmp = p2A; p2A = p2B; p2B = tmp; }       // p2A = farther from the platforms (smaller z)
            float d0Len = -p1Z;

            // 1. the old yard goes: tracks A-H, their twins and signals, the Secunderabad limit with its X1-X4 crossovers
            net.edges.RemoveAll(e => e.id.StartsWith("sc_yard") || e.id.StartsWith("r~sc_yard"));
            net.nodes.RemoveAll(n => n.id.StartsWith("SCY_") || n.id.StartsWith("SC_YARD_"));
            net.signals.RemoveAll(s => s.edge.StartsWith("sc_yard") || s.edge.StartsWith("r~sc_yard") || s.edge == "u17" || (s.edge == "d0" && s.offsetM > d0Len - 5f));
            net.stations.RemoveAll(s => s.edge.StartsWith("sc_yard") || s.edge.StartsWith("r~sc_yard"));
            if (net.limits != null) net.limits.RemoveAll(l => l.id == "SC");

            // 2. P1 = d0 (Down), ends in the throat
            d0.dir = "D"; d0.via = new List<List<float>>();
            string a1 = NodeId(1, p1Z), e1 = NodeId(1, tr[0].EndZ);
            AddNode(net, a1, tr[0].X, p1Z, "plain"); AddNode(net, e1, tr[0].X, tr[0].EndZ, "end");
            d0.toNode = a1;
            var p1t = AddEdge(net, "sk_p1_t", a1, e1, "D", TrackKmh);
            AddTwin(net, d0); AddTwin(net, p1t);
            net.signals.Add(new NetSignalSpec { id = "SC-P1-START-D", edge = "d0", offsetM = -StartSigZ, held = false, holdSeconds = 20f, dir = "D", guard = false });

            // 3. P2 = u17 (Up), starts in the throat
            u17.dir = "U"; u17.via = new List<List<float>>();
            string e2 = NodeId(2, tr[1].EndZ), n2a = NodeId(2, p2A), n2b = NodeId(2, p2B);
            AddNode(net, e2, tr[1].X, tr[1].EndZ, "plain"); AddNode(net, n2a, tr[1].X, p2A, "plain"); AddNode(net, n2b, tr[1].X, p2B, "plain");
            u17.fromNode = n2b;
            var p2e0 = AddEdge(net, "sk_p2_0", e2, n2a, "U", TrackKmh);
            var p2e1 = AddEdge(net, "sk_p2_1", n2a, n2b, "U", TrackKmh);
            AddTwin(net, p2e0); AddTwin(net, p2e1); AddTwin(net, u17);
            net.signals.Add(new NetSignalSpec { id = "SC-P2-START-U", edge = "u17", offsetM = StartSigZ - p2B, held = false, holdSeconds = 20f, dir = "U", guard = false });
            var st2 = net.stations.Find(s => s.edge == "u17");
            if (st2 != null) st2.offsetM = UpMarkZ - p2B;
            else net.stations.Add(new NetStationSpec { name = baseName + " Platform 2", edge = "u17", offsetM = UpMarkZ - p2B, stop = true, side = "L", dwellS = 30f });

            // 4. P3..P10: straight chains of pieces, cut where the sketch's crossovers attach
            for (int k = 2; k < 10; k++)
            {
                var t = tr[k];
                var att = new List<float>(); foreach (var px in t.Px) att.Add(Z(px)); att.Sort();
                var zs = new List<float> { t.EndZ };
                foreach (var z in att) if (z > zs[zs.Count - 1] + 5f) zs.Add(z);
                zs.Add(BufferZ);
                for (int i = 0; i < zs.Count; i++) AddNode(net, NodeId(t.No, zs[i]), t.X, zs[i], i == zs.Count - 1 ? "end" : "plain");
                for (int i = 0; i + 1 < zs.Count; i++)
                {
                    bool last = i + 2 == zs.Count;
                    var e = AddEdge(net, last ? t.Plat : "sk_p" + t.No + "_" + i, NodeId(t.No, zs[i]), NodeId(t.No, zs[i + 1]), "U", TrackKmh);
                    AddTwin(net, e);
                }
                float zA = zs[zs.Count - 2];                                        // the platform piece starts here, well before the platform
                float zd = UpMarkZ - t.PlatLen + 20f;                               // Down stop mark: the platform built from it is exactly the same box as the Up one (was +10: shifted 10 m)
                float dw = t.No <= 6 ? 30f : 20f;
                net.stations.Add(new NetStationSpec { name = baseName + " Platform " + t.No, edge = t.Plat, offsetM = UpMarkZ - zA, stop = true, side = t.Side, dwellS = dw });
                net.stations.Add(new NetStationSpec { name = baseName + " Platform " + t.No, edge = "r~" + t.Plat, offsetM = BufferZ - zd, stop = true, side = t.Side, dwellS = dw });
                net.signals.Add(new NetSignalSpec { id = "SC-P" + t.No + "-START-U", edge = t.Plat, offsetM = StartSigZ - zA, held = false, holdSeconds = 20f, dir = "U", guard = false });
                net.signals.Add(new NetSignalSpec { id = "SC-P" + t.No + "-START-D", edge = "r~" + t.Plat, offsetM = BufferZ - StartSigZ, held = false, holdSeconds = 20f, dir = "D", guard = false });
            }

            // 5. the main lines: P4 (Up main) and P3 (Down main) run on and join the route at U900 / D900 by S-curves
            string p4far = NodeId(4, MainFarZ), p3far = NodeId(3, MainFarZ);
            var upLink = AddLink(net, "sk_up_link", "U900", p4far, 2.25f, -2250f, tr[3].X, MainFarZ, "U");
            AddTwin(net, upLink);
            EnsureTwinNode(net, p3far);
            var downLink = AddLink(net, "sk_down_link", Tw(p3far), "D900", tr[2].X, MainFarZ, -2.25f, -2250f, "D");
            AddTwin(net, downLink);

            // 6. the crossovers of the sketch
            int ok = 0, bad = 0;
            foreach (var x in MakeCrossovers())
            {
                if (Crossover(net, UpNode(x.FromT, Z(x.FromPx)), UpNode(x.ToT, Z(x.ToPx)), x.Id)) ok++; else bad++;
            }
            GD.Print("Secunderabad sketch station built: " + ok + " of " + (ok + bad) + " crossovers in place");
        }

        // ---------------------------------------------------------------- helpers
        static void AddNode(NetworkSpec net, string id, float x, float z, string type)
        {
            if (net.nodes.Exists(n => n.id == id)) return;
            net.nodes.Add(new NodeSpec { id = id, x = x, z = z, type = type });
        }

        static void EnsureTwinNode(NetworkSpec net, string nodeId)
        {
            string tw = Tw(nodeId);
            if (net.nodes.Exists(n => n.id == tw)) return;
            var o = net.nodes.Find(n => n.id == nodeId);
            if (o == null) throw new System.Exception("node " + nodeId + " not found");
            net.nodes.Add(new NodeSpec { id = tw, x = o.x, z = o.z, type = "plain" });
        }

        static EdgeSpec AddEdge(NetworkSpec net, string id, string from, string to, string dir, float kmh)
        {
            var e = new EdgeSpec { id = id, fromNode = from, toNode = to, turnout = "", via = new List<List<float>>(), gradientPermil = 0f, curveRadiusM = 0f, speedLimitKmh = kmh, dir = dir, baseId = id, baseStart = 0f };
            net.edges.Add(e);
            return e;
        }

        // the hidden reverse twin of a track piece (same rails, opposite direction), like LimitBuilder.Twin
        static void AddTwin(NetworkSpec net, EdgeSpec o)
        {
            EnsureTwinNode(net, o.fromNode); EnsureTwinNode(net, o.toNode);
            var via = new List<List<float>>();
            for (int i = o.via.Count - 1; i >= 0; i--) via.Add(new List<float>(o.via[i]));
            net.edges.Add(new EdgeSpec
            {
                id = "r~" + o.id, fromNode = Tw(o.toNode), toNode = Tw(o.fromNode), turnout = "", via = via, gradientPermil = -o.gradientPermil, curveRadiusM = o.curveRadiusM,
                speedLimitKmh = o.speedLimitKmh, virt = true, twinOf = o.id, dir = o.dir == "U" ? "D" : "U", baseId = "r~" + o.id, baseStart = 0f
            });
        }

        // a plain (not crossover) S-curve from (x0,z0) to (x1,z1)
        static EdgeSpec AddLink(NetworkSpec net, string id, string from, string to, float x0, float z0, float x1, float z1, string dir)
        {
            var e = AddEdge(net, id, from, to, dir, 60f);
            float dz = Mathf.Abs(z1 - z0), dx = Mathf.Max(1f, Mathf.Abs(x1 - x0));
            int n = Mathf.Max(6, Mathf.CeilToInt(dz / 14f));
            for (int i = 1; i < n; i++)
            {
                float u = i / (float)n, w = u * u * (3f - 2f * u);
                e.via.Add(new List<float> { x0 + (x1 - x0) * w, z0 + (z1 - z0) * u });
            }
            e.curveRadiusM = Mathf.Clamp(dz * dz / (4f * dx), 400f, 5000f);
            return e;
        }

        static List<List<float>> Spline(Vector3 from, Vector3 to, Vector3 fromDir, Vector3 toDir)
        {
            int steps = 20; float chord = from.DistanceTo(to);
            Vector3 m0 = fromDir.Normalized() * chord, m1 = toDir.Normalized() * chord;
            var points = new List<List<float>>();
            for (int i = 1; i < steps; i++)
            {
                float u = i / (float)steps, u2 = u * u, u3 = u2 * u;
                Vector3 p = from * (2f * u3 - 3f * u2 + 1f) + m0 * (u3 - 2f * u2 + u) + to * (-2f * u3 + 3f * u2) + m1 * (u3 - u2);
                points.Add(new List<float> { p.X, p.Z });
            }
            return points;
        }

        static void ApproachSignal(NetworkSpec net, TrackGraph graph, TNode node, char dir, string id)
        {
            TEdge approach = null;
            foreach (var e in graph.AllEdges)
            {
                if (e == null || e.To != node || e.Dir != dir || e.Turnout || e.Crossover || e.Length < 18f) continue;
                if (approach == null || e.Length > approach.Length) approach = e;
            }
            if (approach == null) return;
            float setback = Mathf.Min(45f, Mathf.Max(8f, approach.Length * .15f));
            for (int attempt = 0; attempt < 7; attempt++)
            {
                float off = approach.Length - setback - attempt * 24f;
                if (off < 1f) break;
                bool crowded = false;
                foreach (var old in net.signals) if (old.edge == approach.Id && Mathf.Abs(old.offsetM - off) < 28f) { crowded = true; break; }
                if (crowded) continue;
                net.signals.Add(new NetSignalSpec { id = id, edge = approach.Id, offsetM = off, held = false, holdSeconds = 20f, dir = dir.ToString(), guard = true });
                return;
            }
        }

        // One crossover (and its hidden reverse twin) from node fromId to node toId in the Up-direction graph. Same rules as Scenario / YardExtension.
        static bool Crossover(NetworkSpec net, string fromId, string toId, string id)
        {
            try
            {
                string twinId = "r~" + id;
                if (net.edges.Exists(e => e.id == id) || net.edges.Exists(e => e.id == twinId)) return true;
                var graph = TrackGraph.Build(net);
                TNode from, to;
                if (!graph.Nodes.TryGetValue(fromId, out from) || !graph.Nodes.TryGetValue(toId, out to)) throw new System.Exception("required throat node is missing (" + fromId + " -> " + toId + ")");
                if (from.Outs.Count < 1 || to.Outs.Count < 1 || from.Outs[0].Turnout || from.Outs[0].Crossover || to.Outs[0].Turnout || to.Outs[0].Crossover) throw new System.Exception("junction has no MAIN through track (" + fromId + " -> " + toId + ")");
                TEdge fromMain = from.Outs[0], toMain = to.Outs[0];
                if (fromMain.Twin == null || toMain.Twin == null) throw new System.Exception("two-way track twin is missing");
                if (to.Pos.Z <= from.Pos.Z + 20f) throw new System.Exception("crossover does not progress toward the station");
                Vector3 fromDir = fromMain.DirAt(0f), toDir = toMain.DirAt(0f);
                if (fromDir.Dot(toDir) < 0.35f) throw new System.Exception("throat tracks do not share a compatible running direction");
                TNode fromMirror = fromMain.Twin.To, toMirror = toMain.Twin.To;
                if (fromMirror == null || toMirror == null) throw new System.Exception("reverse junction node is missing");
                var via = Spline(from.Pos, to.Pos, fromDir, toDir);
                var edge = new EdgeSpec { id = id, fromNode = fromId, toNode = toId, turnout = "R", via = via, gradientPermil = 0f, curveRadiusM = 800f, speedLimitKmh = XoKmh, crossover = true, dir = "U", baseId = id, baseStart = 0f };
                var reverseVia = new List<List<float>>();
                for (int i = via.Count - 1; i >= 0; i--) reverseVia.Add(new List<float>(via[i]));
                bool reverseNeedsStartFrog = true;
                foreach (var incoming in graph.AllEdges) if (incoming.To == to && !incoming.Turnout && incoming != toMain) { reverseNeedsStartFrog = false; break; }
                var reverse = new EdgeSpec { id = twinId, fromNode = toMirror.Id, toNode = fromMirror.Id, turnout = reverseNeedsStartFrog ? "R" : "", via = reverseVia, gradientPermil = 0f, curveRadiusM = 800f, speedLimitKmh = XoKmh, virt = true, crossover = true, twinOf = id, dir = "D", baseId = twinId, baseStart = 0f };
                net.edges.Add(edge); net.edges.Add(reverse);
                ApproachSignal(net, graph, from, fromMain.Dir, id + "-U");
                ApproachSignal(net, graph, toMirror, toMain.Twin.Dir, id + "-D");
                return true;
            }
            catch (System.Exception ex) { GD.PrintErr("Secunderabad sketch crossover " + id + " not added: " + ex.Message); return false; }
        }
    }
}
