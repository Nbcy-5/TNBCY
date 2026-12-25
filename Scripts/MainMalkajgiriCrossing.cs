using Godot;
using System.Collections.Generic;

namespace TNBCY
{
    // v5.193 / APK 237: the level crossing where the Malkajgiri lines come in towards Moula Ali.
    //  - The town road on the north side of Moula Ali used to run on under the Malkajgiri Up line. It now stops short, turns, crosses ONLY the two Malkajgiri lines
    //    (never the Moula Ali mains) and carries on along the other side, with the same road, lamps, poles, fences, houses and trees (the MtZone builder of MainMoulaliTown.cs).
    //  - Gates and flashing lights are the ones of MainCrossings.cs; they close while a train is near and vehicles wait on both sides.
    // Enabled by MksTick (MainMalkajgiriStation.cs). NOTE: written without a compiler or a test run: look for "Malkajgiri level crossing built" in the Output panel.
    public partial class MalkajgiriCrossingDriver : Node
    {
        public System.Action<float> Tick;
        public override void _Process(double delta) { Tick?.Invoke((float)System.Math.Min(delta, .1)); }
    }

    public partial class Main
    {
        const float MkxZ = -9288f, MkxRoadX = -278.8f, MkxFarX = -326.3f, MkxHalf = 3f, MkxDeckY = .60f, MkxRoadY = .07f, MkxFlat = 4.6f, MkxRamp = 13.6f;

        class MkxVehicle { public Node3D Node; public float S; public int Lane; }

        MalkajgiriCrossingDriver mkxDriver;
        object mkxGraph; bool mkxFarBuilt, mkxTownPatched, mkxTownWarned, mkxFailed;
        Node3D mkxRoot; XingVisual mkxGates; float mkxCentre;
        TEdge mkxDown, mkxUp, mkxUpJoin; float mkxDownAt, mkxUpAt;
        readonly List<MkxVehicle> mkxVehicles = new List<MkxVehicle>();
        readonly Vector3[][] mkxPath = new Vector3[2][]; readonly float[] mkxStop = new float[2], mkxLen = new float[2];

        internal void MkxEnsure()
        {
            if (mkxDriver != null) return;
            mkxDriver = new MalkajgiriCrossingDriver { Tick = MkxTick };
            AddChild(mkxDriver);
        }

        void MkxTick(float dt)
        {
            try
            {
                if (sc == null || sc.Graph == null || !MoulaliStation.Applied) return;
                if (!ReferenceEquals(mkxGraph, sc.Graph)) { MkxClear(); mkxGraph = sc.Graph; mkxFailed = false; MkxBuild(); }
                if (mkxGates == null || mkxFailed) return;
                MkxTown();
                MkxGatesTick(dt);
                MkxTraffic(dt);
            }
            catch (System.Exception ex) { mkxFailed = true; GD.PrintErr("Malkajgiri level crossing: " + ex.Message); }
        }

        void MkxClear()
        {
            if (mkxRoot != null && IsInstanceValid(mkxRoot)) mkxRoot.QueueFree();
            if (mkxGates != null && mkxGates.Root != null && IsInstanceValid(mkxGates.Root)) mkxGates.Root.QueueFree();
            mkxRoot = null; mkxGates = null; mkxVehicles.Clear();
        }

        // offset along edge e where it passes world z, or -1
        static float MkxAtZ(TEdge e, float z, out float x)
        {
            for (int i = 0; i + 1 < e.Pts.Count; i++)
            {
                float a = e.Pts[i].Z, b = e.Pts[i + 1].Z;
                if ((a - z) * (b - z) > 0f || Mathf.Abs(a - b) < .001f) continue;
                float t = (z - a) / (b - a);
                x = Mathf.Lerp(e.Pts[i].X, e.Pts[i + 1].X, t);
                return Mathf.Lerp(e.Cum[i], e.Cum[i + 1], t);
            }
            x = 0f; return -1f;
        }

        // height of the road surface at a lateral distance o from the middle of the two lines: flat deck at rail height, ramps down to the road
        static float MkxHeight(float o) { return Mathf.Lerp(MkxDeckY, MkxRoadY, Mathf.Clamp((Mathf.Abs(o) - MkxFlat) / (MkxRamp - MkxFlat), 0f, 1f)); }

        void MkxBuild()
        {
            if (!sc.Graph.Edges.TryGetValue("mk_d_ext", out mkxDown) || !sc.Graph.Edges.TryGetValue("mk_u_ext", out mkxUp)) return;
            sc.Graph.Edges.TryGetValue("mk_u_j", out mkxUpJoin);
            float xd, xu;
            mkxDownAt = MkxAtZ(mkxDown, MkxZ, out xd); mkxUpAt = MkxAtZ(mkxUp, MkxZ, out xu);
            if (mkxDownAt < 0f || mkxUpAt < 0f) { GD.PrintErr("Malkajgiri level crossing: the lines do not pass the crossing place"); return; }
            mkxCentre = (xd + xu) * .5f;
            if (mkxCentre > MkxRoadX - 14f || mkxCentre < MkxFarX + 14f) { GD.PrintErr("Malkajgiri level crossing: the lines are not between the two roads (x = " + mkxCentre + ")"); return; }

            mkxRoot = new Node3D(); AddChild(mkxRoot);
            MkxRoad();

            var spec = new LevelCrossingSpec { id = "mk_moulali", name = "Malkajgiri level crossing", edge = "mk_d_ext", offsetM = mkxDownAt, roadHalfM = 3.4f, spanLeftM = 4f, spanRightM = 8.5f };
            var state = new LevelCrossingState { Spec = spec, Edge = mkxDown, Pos = mkxDown.PosAt(mkxDownAt) + Vector3.Up * .5f, Dir = mkxDown.DirAt(mkxDownAt) };
            mkxGates = BuildCrossing(state);

            MkxMakeTraffic();
            GD.Print("Malkajgiri level crossing built at z = " + MkxZ);
        }

        // the road from the town road across the two lines to the road on the other side
        void MkxRoad()
        {
            Color asp = new Color(.19f, .19f, .2f), plank = new Color(.33f, .31f, .29f), line = new Color(.84f, .84f, .76f);
            var mat = new StandardMaterial3D { VertexColorUseAsAlbedo = true, VertexColorIsSrgb = true, Roughness = .93f, CullMode = BaseMaterial3D.CullModeEnum.Disabled };
            var st = MlyStart();
            float za = MkxZ + MkxHalf, zb = MkxZ - MkxHalf;
            float west = MkxFarX - 3f - mkxCentre, east = MkxRoadX + 3f - mkxCentre;
            float xd, xu;
            MkxAtZ(mkxDown, MkxZ, out xd); MkxAtZ(mkxUp, MkxZ, out xu);
            var cuts = new List<float> { west, -MkxRamp, -MkxFlat, MkxFlat, MkxRamp, east };
            var gaps = new List<float> { xd - mkxCentre - RailG, xd - mkxCentre + RailG, xu - mkxCentre - RailG, xu - mkxCentre + RailG };    // the rails run in slots of the deck
            foreach (float g in gaps) { cuts.Add(g - .09f); cuts.Add(g + .09f); }
            cuts.Sort();
            for (int i = 0; i + 1 < cuts.Count; i++)
            {
                float o0 = cuts[i], o1 = cuts[i + 1], om = (o0 + o1) * .5f;
                if (o1 - o0 < .01f) continue;
                bool slot = false;
                foreach (float g in gaps) if (Mathf.Abs(om - g) < .09f) slot = true;
                if (slot) continue;
                // on the deck the strips follow the slant of the track; at the two ends of the road they are square again
                float xa0, xb0, xa1, xb1;
                MkxSkew(o0, za, zb, west, east, out xa0, out xb0);
                MkxSkew(o1, za, zb, west, east, out xa1, out xb1);
                float y0 = MkxHeight(o0), y1 = MkxHeight(o1);
                SoQuad(st, new Vector3(xa0, y0, za), new Vector3(xa1, y1, za), new Vector3(xb1, y1, zb), new Vector3(xb0, y0, zb), Vector3.Up, Mathf.Abs(om) < MkxFlat ? plank : asp);
            }
            for (float o = west + 1f; o + 1.5f < east; o += 3.5f)
            {
                if (Mathf.Abs(o) < MkxFlat + 1f) continue;
                float y0 = MkxHeight(o) + .012f, y1 = MkxHeight(o + 1.5f) + .012f;
                SoQuad(st, new Vector3(mkxCentre + o, y0, MkxZ + .07f), new Vector3(mkxCentre + o + 1.5f, y1, MkxZ + .07f), new Vector3(mkxCentre + o + 1.5f, y1, MkxZ - .07f), new Vector3(mkxCentre + o, y0, MkxZ - .07f), Vector3.Up, line);
            }
            var mi = new MeshInstance3D { Mesh = st.Commit(), MaterialOverride = mat, VisibilityRangeEnd = 900f };
            mkxRoot.AddChild(mi);
        }

        void MkxSkew(float o, float za, float zb, float west, float east, out float xa, out float xb)
        {
            float k = o <= west + .001f || o >= east - .001f || Mathf.Abs(o) > MkxRamp - .001f ? 0f : 1f;
            float x, c;
            MkxAtZ(mkxDown, MkxZ, out x); c = x;
            float xA = MkxAtZ(mkxDown, za, out x) >= 0f ? x - c : 0f;
            float xB = MkxAtZ(mkxDown, zb, out x) >= 0f ? x - c : 0f;
            xa = mkxCentre + o + k * xA; xb = mkxCentre + o + k * xB;
        }

        // the Moula Ali town: its north road stops at the crossing, and the same kind of street is built on the other side of the Malkajgiri lines
        void MkxTown()
        {
            if (!mtEnabled || mtZones == null) return;
            if (!mkxTownPatched)
            {
                if (mtStage <= 4) { mtZones[2].Z1 = -9285f; mtZones[2].FrontB = float.NaN; mkxTownPatched = true; }
                else if (!mkxTownWarned) { mkxTownWarned = true; GD.PrintErr("Malkajgiri level crossing: the town road was already built to its old end"); }
            }
            if (mkxFarBuilt || mtStage < 6) return;
            mkxFarBuilt = true;
            var zn = new MtZone { Bx = -316f, D = -1f, Rn = 7.3f, Z0 = -8555f, Z1 = -9285f, FrontA = 15.5f, FrontB = 34f, Seed = 53,
                                  Fence = new[] { new[] { -8555f, -9270f } }, NoHouse = new float[0][] };
            MtZoneBuild(zn); MtZoneHouses(zn);
            try { RefreshVisibilityAnchors(); } catch (System.Exception) { }
        }

        void MkxGatesTick(float dt)
        {
            var st = mkxGates.St;
            bool close = false;
            var trains = sc.ActiveTrains;
            for (int i = 0; i < trains.Count; i++)
            {
                var tr = trains[i];
                if (tr == null) continue;
                // Down trains run up the offsets towards Moula Ali, Up trains come from the join
                if (RailTools.Occupies(tr, mkxDown, Mathf.Max(0f, mkxDownAt - 450f), mkxDownAt + 15f)
                    || RailTools.Occupies(tr, mkxUp, Mathf.Max(0f, mkxUpAt - 450f), mkxUpAt + 15f)
                    || (mkxUpJoin != null && RailTools.Occupies(tr, mkxUpJoin, 0f, mkxUpJoin.Length))) { close = true; break; }
            }
            if (close) st.Hold(null); else st.Release(null);
            st.Tick(dt);
            if (Mathf.Abs(st.Level - mkxGates.Last) > .001f) ApplyGates(mkxGates, st.Level);
            bool on = st.Lamps, a = st.FlashA;
            SetLamp(mkxGates.LampA, on && a); SetLamp(mkxGates.LampB, on && !a);
        }

        // ------------------------------------------------------------------ the waiting vehicles
        void MkxMakeTraffic()
        {
            float z0 = MkxZ + 45f;
            mkxPath[0] = new[] { new Vector3(MkxRoadX - 1.5f, 0f, z0), new Vector3(MkxRoadX - 1.5f, 0f, MkxZ + 1.5f), new Vector3(MkxFarX + 1.5f, 0f, MkxZ + 1.5f), new Vector3(MkxFarX + 1.5f, 0f, z0) };
            mkxPath[1] = new[] { new Vector3(MkxFarX - 1.5f, 0f, z0), new Vector3(MkxFarX - 1.5f, 0f, MkxZ - 1.5f), new Vector3(MkxRoadX + 1.5f, 0f, MkxZ - 1.5f), new Vector3(MkxRoadX + 1.5f, 0f, z0) };
            for (int lane = 0; lane < 2; lane++)
            {
                var p = mkxPath[lane];
                float first = p[0].DistanceTo(p[1]), stopX = mkxCentre + (lane == 0 ? 8.5f : -8.5f);
                mkxStop[lane] = first + Mathf.Abs(p[1].X - stopX);
                mkxLen[lane] = first + p[1].DistanceTo(p[2]) + p[2].DistanceTo(p[3]);
                for (int i = 0; i < 4; i++)
                {
                    var v = new MkxVehicle { Node = MkxModel((i + lane * 2) % 3, i + lane), Lane = lane, S = i * mkxLen[lane] / 4f };
                    mkxVehicles.Add(v);
                }
            }
        }

        // kind 0 = car, 1 = auto rickshaw, 2 = motor bike with rider; the model looks towards -z
        Node3D MkxModel(int kind, int colour)
        {
            var n = new Node3D(); mkxRoot.AddChild(n);
            Color[] paint = { new Color(.78f, .12f, .10f), new Color(.90f, .90f, .88f), new Color(.14f, .32f, .66f), new Color(.45f, .46f, .48f) };
            var body = Mat(paint[colour % paint.Length]); var black = Mat(new Color(.05f, .05f, .06f)); var glass = Mat(new Color(.16f, .22f, .28f)); var yellow = Mat(new Color(.95f, .75f, .08f));
            if (kind == 0)
            {
                Box(n, new Vector3(0f, .65f, 0f), Basis.Identity, new Vector3(1.6f, .6f, 3.6f), body);
                Box(n, new Vector3(0f, 1.2f, .2f), Basis.Identity, new Vector3(1.5f, .55f, 1.9f), glass);
                Box(n, new Vector3(0f, 1.52f, .2f), Basis.Identity, new Vector3(1.5f, .1f, 1.9f), body);
                foreach (float z in new[] { -1.2f, 1.2f }) Box(n, new Vector3(0f, .3f, z), Basis.Identity, new Vector3(1.72f, .6f, .6f), black);
            }
            else if (kind == 1)
            {
                Box(n, new Vector3(0f, .65f, 0f), Basis.Identity, new Vector3(1.3f, .7f, 2.4f), yellow);
                Box(n, new Vector3(0f, 1.45f, .2f), Basis.Identity, new Vector3(1.3f, .9f, 1.7f), black);
                Box(n, new Vector3(0f, 1.95f, .2f), Basis.Identity, new Vector3(1.4f, .12f, 1.9f), yellow);
                Box(n, new Vector3(0f, .24f, -.9f), Basis.Identity, new Vector3(.14f, .48f, .48f), black);
                Box(n, new Vector3(0f, .24f, .8f), Basis.Identity, new Vector3(1.4f, .48f, .48f), black);
            }
            else
            {
                Box(n, new Vector3(0f, .65f, 0f), Basis.Identity, new Vector3(.28f, .3f, 1.3f), body);
                foreach (float z in new[] { -.65f, .65f }) Box(n, new Vector3(0f, .32f, z), Basis.Identity, new Vector3(.14f, .64f, .64f), black);
                Box(n, new Vector3(0f, 1.15f, .15f), Basis.Identity, new Vector3(.45f, .7f, .35f), glass);
                Box(n, new Vector3(0f, 1.66f, .1f), Basis.Identity, new Vector3(.3f, .3f, .3f), black);
            }
            return n;
        }

        void MkxTraffic(float dt)
        {
            bool closed = mkxGates.St.Closed || mkxGates.St.Level > .05f;
            foreach (var v in mkxVehicles)
            {
                float len = mkxLen[v.Lane], stop = mkxStop[v.Lane];
                float limit = 1e9f;
                if (closed && v.S <= stop) limit = stop - v.S;
                foreach (var o in mkxVehicles)
                {
                    if (o == v || o.Lane != v.Lane) continue;
                    float gap = Mathf.PosMod(o.S - v.S, len);
                    if (gap > 0f) limit = Mathf.Min(limit, gap - 5f);
                }
                v.S = Mathf.PosMod(v.S + Mathf.Clamp(limit, 0f, 6f * dt), len);

                var p = mkxPath[v.Lane];
                float s = v.S; int k = 0;
                while (k < 2 && s > p[k].DistanceTo(p[k + 1])) { s -= p[k].DistanceTo(p[k + 1]); k++; }
                Vector3 dir = (p[k + 1] - p[k]).Normalized(), at = p[k] + dir * s;
                at.Y = k == 1 ? MkxHeight(at.X - mkxCentre) : MkxRoadY;
                v.Node.Transform = new Transform3D(Basis.LookingAt(dir, Vector3.Up), at);
            }
        }
    }
}
