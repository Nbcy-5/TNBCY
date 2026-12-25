using Godot;
using System.Collections.Generic;

namespace TNBCY
{
    // v20: lineside equipment built from the Signal_signs_etc pack, corrected and fitted to this route.
    // Colour-light signals (hooded lenses that glow, ladder, number plate), kilometre posts, yellow trilingual station name boards,
    // speed boards, T/P boards and gradient posts. Everything faces the oncoming driver, sits on the driver's left and keeps clear of
    // overhead-line masts and platforms. Letters are flat text on the boards (not floating tags), so they hide behind things like real signs.
    // v5.98: signals redrawn with a round-lens look (tubular post, deep hoods, glow around the lit lamp, "A" plate on automatic signals) and the big
    // relay huts are replaced by small real trackside location boxes (grey cabinet on a plinth, yellow round ID plate, louvres, hazard stripes on some).
    // v5.114: every signal stands on the LEFT of its own track in the direction of travel, like Indian Railways (FxSignalSide). Signals for the reverse direction
    // (the hidden twin tracks) used to stand on the driver's right; they now stand on his left too. Only when no free space exists on the left up to 24 m does the old rule apply.
    public partial class Main
    {
        const bool ShowRegionalScripts = true;     // Telugu + Hindi lines on station boards (needs a phone font with those scripts; set false if you see boxes)

        readonly List<Vector3> fxPlat = new List<Vector3>();   // points along every platform centre line (filled in BuildStations)
        StandardMaterial3D fxVert;                              // vertex-coloured, slightly shiny
        ArrayMesh fxSigMesh, fxKmMesh, fxSignMesh, fxGradMesh, fxArmMesh, fxStationMesh;
        CylinderMesh fxLensMesh;
        // v5.98
        ArrayMesh fxLocMesh, fxLocHazMesh, fxMarkPlate; CylinderMesh fxLocDisc; QuadMesh fxHaloQuad;
        StandardMaterial3D fxLocYellow; StandardMaterial3D[] fxHaloMats;

        // Cylinder with vertex colour (alongZ: axis Z, otherwise axis Y). c = centre, len = full length.
        static void FxCyl(SurfaceTool st, Vector3 c, bool alongZ, float r, float len, int seg, Color col)
        {
            st.SetColor(col);
            Vector3 ax = alongZ ? Vector3.Back : Vector3.Up;
            Vector3 u = Vector3.Right, v = alongZ ? Vector3.Up : Vector3.Back;
            Vector3 h = ax * (len * .5f);
            for (int i = 0; i < seg; i++)
            {
                float a0 = i * Mathf.Tau / seg, a1 = (i + 1) * Mathf.Tau / seg;
                Vector3 r0 = u * Mathf.Cos(a0) + v * Mathf.Sin(a0), r1 = u * Mathf.Cos(a1) + v * Mathf.Sin(a1);
                Vector3 n = (r0 + r1).Normalized();
                Quad(st, c - h + r0 * r, c + h + r0 * r, c + h + r1 * r, c - h + r1 * r, n, Vector2.Zero, Vector2.Right, Vector2.One, Vector2.Down);
                V(st, c + h, ax, Vector2.Zero); V(st, c + h + r0 * r, ax, Vector2.Zero); V(st, c + h + r1 * r, ax, Vector2.Zero);
                V(st, c - h, -ax, Vector2.Zero); V(st, c - h + r1 * r, -ax, Vector2.Zero); V(st, c - h + r0 * r, -ax, Vector2.Zero);
            }
        }

        // Small trackside location box (origin: foot of the plinth, +Z = the door, facing the track).
        static ArrayMesh FxMakeLocBox(bool haz)
        {
            Color plinth = new Color(.50f, .49f, .46f), body = new Color(.80f, .80f, .77f), door = new Color(.74f, .74f, .71f), dk = new Color(.30f, .30f, .31f);
            Color yel = new Color(.96f, .78f, .08f), blk = new Color(.04f, .04f, .045f);
            return BuildMesh(st =>
            {
                AddBoxC(st, new Vector3(0f, .15f, 0f), new Vector3(1.16f, .30f, .76f), plinth);          // concrete plinth
                AddBoxC(st, new Vector3(0f, .975f, 0f), new Vector3(1.0f, 1.35f, .62f), body);           // cabinet
                AddBoxC(st, new Vector3(0f, 1.68f, 0f), new Vector3(1.08f, .06f, .70f), dk);             // roof with a small overhang
                AddBoxC(st, new Vector3(0f, .98f, .318f), new Vector3(.86f, 1.18f, .02f), door);         // door panel
                for (int k = 0; k < 5; k++) AddBoxC(st, new Vector3(.22f, 1.52f - k * .05f, .332f), new Vector3(.30f, .022f, .024f), dk);   // louvres
                AddBoxC(st, new Vector3(.34f, .95f, .335f), new Vector3(.05f, .20f, .03f), blk);         // handle
                AddBoxC(st, new Vector3(.34f, .78f, .332f), new Vector3(.09f, .05f, .03f), dk);          // lock
                FxCyl(st, new Vector3(-.2f, 1.38f, .326f), true, .17f, .008f, 20, blk);                  // black rim of the ID plate
                if (haz)
                {
                    AddBoxC(st, new Vector3(0f, .55f, .331f), new Vector3(.86f, .24f, .012f), yel);      // yellow and black hazard stripes
                    for (int k = 0; k < 6; k++) AddBoxC(st, new Vector3(-.36f + k * .144f, .55f, .338f), new Vector3(.07f, .24f, .016f), blk);
                }
            });
        }

        void FxInit()
        {
            if (fxVert != null) return;
            fxVert = Solid(Colors.White, .15f, .55f); fxVert.VertexColorUseAsAlbedo = true;
            fxLensMesh = new CylinderMesh { TopRadius = .115f, BottomRadius = .115f, Height = .03f, RadialSegments = 20, Rings = 1 };
            Color conc = new Color(.62f, .61f, .58f), steel = new Color(.50f, .52f, .55f), dark = new Color(.09f, .09f, .10f), white = new Color(.92f, .92f, .88f);
            Color yellow = new Color(.96f, .78f, .08f), black = new Color(.04f, .04f, .045f);
            Color pole = new Color(.74f, .75f, .76f), ring = new Color(.16f, .16f, .17f);

            // ---- colour-light signal head on a tubular post (origin: foot of post, +Z faces the driver)
            fxSigMesh = BuildMesh(st =>
            {
                AddBoxC(st, new Vector3(0f, .2f, -.25f), new Vector3(.6f, .4f, .6f), conc);                  // concrete foundation
                FxCyl(st, new Vector3(0f, .46f, -.25f), false, .15f, .12f, 14, steel);                       // base flange
                FxCyl(st, new Vector3(0f, 3.0f, -.25f), false, .075f, 5.1f, 14, pole);                       // tubular post
                AddBoxC(st, new Vector3(0f, 4.25f, -.17f), new Vector3(.12f, .08f, .22f), steel);            // brackets
                AddBoxC(st, new Vector3(0f, 5.25f, -.17f), new Vector3(.12f, .08f, .22f), steel);
                AddBoxC(st, new Vector3(0f, 4.75f, 0f), new Vector3(.46f, 1.5f, .3f), dark);                 // lamp housing
                AddBoxC(st, new Vector3(0f, 5.52f, 0f), new Vector3(.54f, .05f, .38f), dark);                // housing roof
                AddBoxC(st, new Vector3(0f, 4.75f, .152f), new Vector3(.78f, 1.62f, .02f), white);           // white-edged target plate
                AddBoxC(st, new Vector3(0f, 4.75f, .165f), new Vector3(.72f, 1.56f, .02f), black);
                for (int i = 0; i < 3; i++)
                {
                    float ly = 5.2f - i * .45f;
                    FxCyl(st, new Vector3(0f, ly, .19f), true, .15f, .035f, 18, ring);                                    // round lens holder
                    AddBoxC(st, new Vector3(0f, ly + .2f, .33f), new Vector3(.36f, .03f, .32f), black);                 // hood: roof
                    AddBoxC(st, new Vector3(-.17f, ly + .065f, .34f), new Vector3(.025f, .27f, .30f), black);           // hood: sides
                    AddBoxC(st, new Vector3(.17f, ly + .065f, .34f), new Vector3(.025f, .27f, .30f), black);
                }
                AddBoxC(st, new Vector3(-.2f, 2.5f, -.42f), new Vector3(.04f, 4.2f, .04f), steel);           // maintenance ladder on the back
                AddBoxC(st, new Vector3(.2f, 2.5f, -.42f), new Vector3(.04f, 4.2f, .04f), steel);
                for (int r = 0; r < 11; r++) AddBoxC(st, new Vector3(0f, .6f + r * .36f, -.42f), new Vector3(.44f, .03f, .03f), steel);
                AddBoxC(st, new Vector3(0f, 3.45f, -.165f), new Vector3(.46f, .24f, .02f), white);           // number plate
            });

            // ---- kilometre post
            fxKmMesh = BuildMesh(st =>
            {
                AddBoxC(st, new Vector3(0f, .1f, 0f), new Vector3(.44f, .2f, .34f), conc);
                AddBoxC(st, new Vector3(0f, .7f, 0f), new Vector3(.3f, 1.2f, .2f), new Color(.88f, .87f, .82f));
                AddBoxC(st, new Vector3(0f, 1.27f, 0f), new Vector3(.3f, .16f, .205f), black);
            });

            // ---- yellow board on a post: speed board, T/P board
            fxSignMesh = BuildMesh(st =>
            {
                AddBoxC(st, new Vector3(0f, .12f, 0f), new Vector3(.34f, .24f, .34f), conc);
                AddBoxC(st, new Vector3(0f, 1.2f, 0f), new Vector3(.09f, 2.4f, .09f), steel);
                AddBoxC(st, new Vector3(0f, 2.0f, .06f), new Vector3(.9f, .7f, .04f), black);
                AddBoxC(st, new Vector3(0f, 2.0f, .085f), new Vector3(.84f, .64f, .03f), yellow);
            });

            // ---- gradient post: concrete post with a white plate for the ratio
            fxGradMesh = BuildMesh(st =>
            {
                AddBoxC(st, new Vector3(0f, .1f, 0f), new Vector3(.4f, .2f, .4f), conc);
                AddBoxC(st, new Vector3(0f, .75f, 0f), new Vector3(.16f, 1.3f, .16f), conc);
                AddBoxC(st, new Vector3(0f, .95f, .09f), new Vector3(.56f, .18f, .02f), white);
            });
            fxArmMesh = BuildMesh(st =>
            {
                AddBoxC(st, Vector3.Zero, new Vector3(.58f, .12f, .03f), black);
                AddBoxC(st, new Vector3(0f, 0f, .004f), new Vector3(.52f, .08f, .035f), white);
            });

            // ---- station name board with two posts (origin: centre of the board, +Z toward the track)
            fxStationMesh = BuildMesh(st =>
            {
                AddBoxC(st, new Vector3(0f, 0f, -.01f), new Vector3(6.5f, 1.72f, .10f), black);
                AddBoxC(st, Vector3.Zero, new Vector3(6.38f, 1.6f, .12f), yellow);
                AddBoxC(st, new Vector3(-2.6f, -1.3f, -.02f), new Vector3(.18f, 1.8f, .18f), steel);
                AddBoxC(st, new Vector3(2.6f, -1.3f, -.02f), new Vector3(.18f, 1.8f, .18f), steel);
            });

            // ---- v5.98: location boxes, marker plate and lamp glow
            try
            {
                fxLocMesh = FxMakeLocBox(false); fxLocHazMesh = FxMakeLocBox(true);
                fxLocYellow = Solid(yellow, 0f, .55f);
                fxLocDisc = new CylinderMesh { TopRadius = .15f, BottomRadius = .15f, Height = .012f, RadialSegments = 24, Rings = 1 };
                fxMarkPlate = BuildMesh(st =>
                {
                    AddBoxC(st, Vector3.Zero, new Vector3(.36f, .36f, .02f), black);
                    AddBoxC(st, new Vector3(0f, 0f, .012f), new Vector3(.31f, .31f, .02f), white);
                });
                fxHaloQuad = new QuadMesh { Size = new Vector2(.95f, .95f) };
                var gr = new Gradient(); gr.SetColor(0, new Color(1f, 1f, 1f, 1f)); gr.SetColor(1, new Color(1f, 1f, 1f, 0f));
                var gt = new GradientTexture2D { Gradient = gr, Width = 64, Height = 64, Fill = GradientTexture2D.FillEnum.Radial, FillFrom = new Vector2(.5f, .5f), FillTo = new Vector2(1f, .5f) };
                var hc = new[] { new Color(1f, .15f, .10f), new Color(1f, .80f, .15f), new Color(.20f, 1f, .30f) };
                fxHaloMats = new StandardMaterial3D[3];
                for (int i = 0; i < 3; i++)
                    fxHaloMats[i] = new StandardMaterial3D
                    {
                        AlbedoTexture = gt, AlbedoColor = new Color(hc[i].R, hc[i].G, hc[i].B, .85f), ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
                        Transparency = BaseMaterial3D.TransparencyEnum.Alpha, BlendMode = BaseMaterial3D.BlendModeEnum.Add,
                        BillboardMode = BaseMaterial3D.BillboardModeEnum.Enabled, CullMode = BaseMaterial3D.CullModeEnum.Disabled
                    };
            }
            catch (System.Exception ex) { GD.PrintErr("Signal extras: " + ex.Message); }
        }

        Label3D FxText(Node3D parent, string text, Vector3 pos, float em, Color c)
        {
            var l = new Label3D { Text = text, FontSize = 96, PixelSize = em / 96f, Modulate = c, OutlineSize = 0,
                                  Billboard = BaseMaterial3D.BillboardModeEnum.Disabled, DoubleSided = false };
            parent.AddChild(l); l.Position = pos; return l;
        }

        Node3D FxRoot(Basis b, Vector3 pos) { var n = new Node3D(); AddChild(n); n.Transform = new Transform3D(b, pos); return n; }

        // Platform points sorted into 6 m squares, so FxOnPlatform only looks at the squares around the spot (same answer as checking every point).
        readonly Dictionary<long, List<Vector3>> fxPlatGrid = new Dictionary<long, List<Vector3>>();
        int fxPlatGridCount = -1;
        static long FxCell(int x, int z) => ((long)x << 32) ^ (uint)z;

        void FxBuildPlatGrid()
        {
            fxPlatGrid.Clear();
            foreach (var q in fxPlat)
            {
                long key = FxCell(Mathf.FloorToInt(q.X / 6f), Mathf.FloorToInt(q.Z / 6f));
                List<Vector3> l; if (!fxPlatGrid.TryGetValue(key, out l)) { l = new List<Vector3>(); fxPlatGrid[key] = l; }
                l.Add(q);
            }
            fxPlatGridCount = fxPlat.Count;
        }

        bool FxOnPlatform(Vector3 pt)
        {
            if (fxPlatGridCount != fxPlat.Count) FxBuildPlatGrid();
            pt.Y = 0f;
            int cx = Mathf.FloorToInt(pt.X / 6f), cz = Mathf.FloorToInt(pt.Z / 6f);
            for (int x = cx - 1; x <= cx + 1; x++)
                for (int z = cz - 1; z <= cz + 1; z++)
                {
                    List<Vector3> l; if (!fxPlatGrid.TryGetValue(FxCell(x, z), out l)) continue;
                    foreach (var q in l) { var dq = q - pt; dq.Y = 0f; if (dq.LengthSquared() < 36f) return true; }
                }
            return false;
        }

        // Mast spots already worked out (the search below asks for the same ones again and again).
        readonly Dictionary<(TEdge, int), float> fxMastSpot = new Dictionary<(TEdge, int), float>();

        // True when an overhead-line mast stands within 'within' metres (along the track) of this offset.
        // LzMastPlace gives the same spots as MastPlace, only faster (MainTrackLazy.cs).
        bool FxMastNear(TEdge e, float off, float within)
        {
            int m0 = Mathf.RoundToInt(off / MastSpacing - .5f);
            for (int m = m0 - 1; m <= m0 + 1; m++)
            {
                if (m < 0) continue;
                float sm = (m + .5f) * MastSpacing; if (sm > e.Length) continue;
                float sp; if (!fxMastSpot.TryGetValue((e, m), out sp)) { sp = LzMastPlace(e, sm); fxMastSpot[(e, m)] = sp; }
                if (sp >= 0f && Mathf.Abs(sp - off) < within) return true;
            }
            return false;
        }

        // A physical trackside position must clear every other rail centreline, not just platforms and OHE masts.
        // A track whose bounding box is farther away than the limit is skipped without looking at its points.
        bool FxClearOfTracks(Vector3 p, TEdge owner, float minClear)
        {
            foreach (var other in sc.Graph.Edges.Values)
            {
                if (other == owner || other == owner.Twin || other.BaseId == owner.BaseId) continue;
                if (LzFarFromEdge(p, other, minClear)) continue;
                if (DistToPts(p, other.Pts) < minClear) return false;
            }
            return true;
        }

        // Signed lateral offset from the track centre. The search tries the driver's preferred side first,
        // then the opposite side, and uses inter-track space only when the signal base clears both tracks.
        float FxFindSafeSide(TEdge e, float off, float preferredSide, float minSide, float maxSide, float trackClear)
        {
            Vector3 p = e.PosAt(off), d = e.DirAt(off);
            float preferredSign = preferredSide >= 0f ? 1f : -1f;
            bool mastNear = minSide < 5f && FxMastNear(e, off, 2.2f);
            for (int pass = 0; pass < 2; pass++)
            {
                float sign = pass == 0 ? preferredSign : -preferredSign;
                for (float lat = minSide; lat <= maxSide; lat += .25f)
                {
                    Vector3 candidate = p - Right(d) * (sign * lat);
                    if (FxOnPlatform(candidate)) continue;
                    if (mastNear && lat < 4.5f) continue;
                    if (FxClearOfTracks(candidate, e, trackClear)) return sign * lat;
                }
            }
            return 0f;
        }

        // Side offset (metres from the track centre, positive = driver's left, negative = right).
        float FxSide(TEdge e, float off, float baseSide)
        {
            float side = baseSide;
            if (FxMastNear(e, off, 2.2f)) side += 1.3f;
            var p = e.PosAt(off); var d = e.DirAt(off);
            if (FxOnPlatform(p - Right(d) * side)) side = -baseSide;
            float safe = FxFindSafeSide(e, off, side, 2.25f, 24f, 2.0f);
            if (Mathf.Abs(safe) > .1f) return safe;
            // Last resort is well outside the full yard track fan, never in the 4.5 m inter-track gap.
            return (side >= 0f ? 1f : -1f) * 32f;
        }

        // v5.114: a signal always stands on the LEFT of its own track in the direction of travel (Indian Railways). Searches only the left side, from 2.6 m outwards
        // (up to 24 m), for the first spot that is not on a platform, clear of masts and clear of every other track. Only when the left side has no free spot at all
        // does the old rule (FxSide) decide, so a signal is never lost. Returns the positive lateral offset (positive = driver's left).
        float FxSignalSide(TEdge e, float off)
        {
            Vector3 p = e.PosAt(off), d = e.DirAt(off);
            bool mastNear = FxMastNear(e, off, 2.2f);
            for (float lat = 2.6f; lat <= 24f; lat += .25f)
            {
                Vector3 candidate = p - Right(d) * lat;
                if (FxOnPlatform(candidate)) continue;
                if (mastNear && lat < 4.5f) continue;
                if (FxClearOfTracks(candidate, e, 2.0f)) return lat;
            }
            return FxSide(e, off, 3.4f);
        }

        // v5.98: the big relay huts (2.4 x 2.5 x 2 m, 15 m from the track) are gone. BuildIndianRailwayObjects skips its hut when this returns 0,
        // and the small real location boxes are built next to each signal instead (FxLocationBox).
        float FxEquipmentSide(TEdge e, float off, float preferredSide)
        {
            return 0f;
        }

        // v5.98: one small location box beside a signal, door towards the track, 5 m further along, clear of every track, platform and mast.
        void FxLocationBox(TSignal s, int idx, float sigSide)
        {
            var e = s.Edge; if (e == null || e.Length < 8f || fxLocMesh == null) return;
            float off = Mathf.Clamp(s.Offset + 5f, 1f, e.Length - 1f);
            float sign = sigSide >= 0f ? 1f : -1f;
            float lat = FxFindSafeSide(e, off, sign, Mathf.Abs(sigSide) + 1f, 16f, 2.6f);
            if (Mathf.Abs(lat) < .1f) return;
            var p = e.PosAt(off); var d = e.DirAt(off);
            Vector3 outward = -Right(d) * lat;
            Vector3 toTrack = -outward.Normalized();
            bool haz = idx % 3 == 1;
            int n = (idx * 7) % 30 + 1;
            var root = FxRoot(new Basis(Vector3.Up.Cross(toTrack), Vector3.Up, toTrack), p + outward);
            var mi = new MeshInstance3D { Mesh = haz ? fxLocHazMesh : fxLocMesh, MaterialOverride = fxVert }; root.AddChild(mi); Far(mi, 450f);
            var disc = new MeshInstance3D { Mesh = fxLocDisc, MaterialOverride = fxLocYellow }; root.AddChild(disc);
            disc.Transform = new Transform3D(new Basis(Vector3.Right, Mathf.Pi / 2f), new Vector3(-.2f, 1.38f, .335f)); Far(disc, 250f);
            string txt = haz ? "AC-" + n + (s.Dir == 'U' ? "U" : "D") : "L-" + n;
            Far(FxText(root, txt, new Vector3(-.2f, 1.38f, .343f), .1f, Colors.Black), 120f);
        }

        // ------------------------------------------------------------------ colour-light signals
        void BuildRealSignals()
        {
            FxInit();
            fxMastSpot.Clear();
            var cols = new[] { Colors.Red, new Color(1f, .8f, .1f), new Color(.2f, 1f, .3f) };
            int idx = 0;
            foreach (var s in sc.Graph.Signals)
            {
                idx++;
                var p = s.Edge.PosAt(s.Offset); var d = s.Edge.DirAt(s.Offset); var q = Basis.LookingAt(d, Vector3.Up);
                ulong tSp = Time.GetTicksUsec();
                float side = FxSignalSide(s.Edge, s.Offset);    // v5.114: always on the driver's left; track-aware, never on a platform or between tracks without clear space
                StartTimerAuto.Acc("sig: finding spots", tSp);
                if (Mathf.Abs(side) < .1f) continue;
                var root = FxRoot(q, p - Right(d) * side);
                root.AddChild(new MeshInstance3D { Mesh = fxSigMesh, MaterialOverride = fxVert });
                var mats = new StandardMaterial3D[3];
                var halos = new MeshInstance3D[3];
                for (int i = 0; i < 3; i++)
                {
                    mats[i] = Mat(cols[i].Darkened(.8f)); mats[i].EmissionEnabled = false; mats[i].Roughness = .25f; mats[i].EmissionEnergyMultiplier = 2.2f;
                    var lens = new MeshInstance3D { Mesh = fxLensMesh, MaterialOverride = mats[i] };
                    root.AddChild(lens);
                    lens.Transform = new Transform3D(new Basis(Vector3.Right, Mathf.Pi / 2f), new Vector3(0f, 5.2f - i * .45f, .215f));
                    try
                    {
                        if (fxHaloQuad != null && fxHaloMats != null)
                        {
                            var h = new MeshInstance3D { Mesh = fxHaloQuad, MaterialOverride = fxHaloMats[i], Visible = false, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off, VisibilityRangeEnd = 420f };
                            root.AddChild(h); h.Position = new Vector3(0f, 5.2f - i * .45f, .36f); halos[i] = h;
                        }
                    }
                    catch (System.Exception) { }
                }
                sigMats[s] = mats;
                try { root.AddChild(new SigHalo { Lamps = mats, Halos = halos }); } catch (System.Exception) { }
                Far(FxText(root, s.Id, new Vector3(0f, 3.45f, -.14f), .15f, Colors.Black), 220f);
                try
                {
                    if (!s.Guard && !s.Held && fxMarkPlate != null)       // "A" plate: an automatic signal
                    {
                        var mk = new MeshInstance3D { Mesh = fxMarkPlate, MaterialOverride = fxVert }; root.AddChild(mk); mk.Position = new Vector3(0f, 2.7f, -.15f);
                        Far(FxText(root, "A", new Vector3(0f, 2.7f, -.114f), .26f, Colors.Black), 160f);
                    }
                }
                catch (System.Exception) { }
                ulong tLb = Time.GetTicksUsec();
                try { FxLocationBox(s, idx, side); } catch (System.Exception ex) { GD.PrintErr("Location box: " + ex.Message); }
                StartTimerAuto.Acc("sig: location boxes", tLb);
            }
        }

        // ------------------------------------------------------------------ kilometre post (called from BuildIndianRailwayObjects)
        void FxKmPost(TEdge e, float off, int km)
        {
            FxInit();
            var p = e.PosAt(off); var d = e.DirAt(off); var q = Basis.LookingAt(d, Vector3.Up);
            float side = FxSide(e, off, 2.9f);
            var root = FxRoot(q, p - Right(d) * side);
            var mi = new MeshInstance3D { Mesh = fxKmMesh, MaterialOverride = fxVert }; root.AddChild(mi); Far(mi, 700f);
            Far(FxText(root, "" + km, new Vector3(0f, .74f, .106f), .22f, Colors.Black), 350f);
        }

        // ------------------------------------------------------------------ station name board (called from BuildIndianRailwayObjects)
        void FxStationBoard(TStation st)
        {
            FxInit();
            var p = st.Edge.PosAt(st.Offset); var d = st.Edge.DirAt(st.Offset);
            var side = Right(d) * (st.Side == "L" ? -1f : 1f);
            var toTrack = -side;
            var root = FxRoot(new Basis(Vector3.Up.Cross(toTrack), Vector3.Up, toTrack), p + side * 4.8f + Vector3.Up * 3.25f);
            root.AddChild(new MeshInstance3D { Mesh = fxStationMesh, MaterialOverride = fxVert });

            string full = st.Name; int i = full.IndexOf(" (");
            string nm = i > 0 ? full.Substring(0, i) : full, code = i > 0 ? full.Substring(i + 2).TrimEnd(')') : "";
            string tel = "", hin = "";
            switch (nm)
            {
                case "Secunderabad Jn": tel = "సికింద్రాబాద్ జంక్షన్"; hin = "सिकंदराबाद जंक्शन"; break;
                case "Moula Ali": tel = "మౌలాలి"; hin = "मौलाली"; break;
                case "Charlapalli": tel = "చర్లపల్లి"; hin = "चर्लापल्ली"; break;
                case "Ghatkesar": tel = "ఘట్కేసర్"; hin = "घाटकेसर"; break;
            }
            if (ShowRegionalScripts && tel != "")
            {
                FxText(root, nm.ToUpper(), new Vector3(0f, .42f, .075f), .5f, Colors.Black);
                FxText(root, tel, new Vector3(0f, -.02f, .075f), .36f, Colors.Black);
                FxText(root, hin, new Vector3(0f, -.46f, .075f), .36f, Colors.Black);
            }
            else
            {
                FxText(root, nm.ToUpper(), new Vector3(0f, .15f, .075f), .6f, Colors.Black);
                if (code != "") FxText(root, code, new Vector3(0f, -.4f, .075f), .4f, Colors.Black);
            }
        }

        // ------------------------------------------------------------------ speed boards, T/P boards, gradient posts
        void FxSpeedBoard(TEdge e, float off, string txt, bool tp)
        {
            var p = e.PosAt(off); var d = e.DirAt(off); var q = Basis.LookingAt(d, Vector3.Up);
            float side = FxSide(e, off, 3.2f);
            var root = FxRoot(q, p - Right(d) * side);
            var mi = new MeshInstance3D { Mesh = fxSignMesh, MaterialOverride = fxVert }; root.AddChild(mi); Far(mi, 800f);
            Far(FxText(root, txt, new Vector3(0f, 2.0f, .102f), tp ? .3f : .4f, Colors.Black), 400f);
        }

        void FxGradientPost(TEdge e, float off, float gPrev, float gNew)
        {
            var p = e.PosAt(off); var d = e.DirAt(off);
            float sideDist = FxSide(e, off, 3.0f);
            var side = Right(d) * (sideDist >= 0f ? -1f : 1f);          // unit vector from the track to the post
            var toTrack = -side;
            var root = FxRoot(new Basis(Vector3.Up.Cross(toTrack), Vector3.Up, toTrack), p + side * Mathf.Abs(sideDist));
            var mi = new MeshInstance3D { Mesh = fxGradMesh, MaterialOverride = fxVert }; root.AddChild(mi); Far(mi, 500f);
            for (int k = 0; k < 2; k++)
            {
                float g = k == 0 ? gPrev : gNew;                          // left arm: the grade before, right arm: the grade ahead
                float ang = Mathf.DegToRad(Mathf.Clamp(g * 3f, -25f, 25f));
                var arm = new MeshInstance3D { Mesh = fxArmMesh, MaterialOverride = fxVert }; root.AddChild(arm); Far(arm, 500f);
                arm.Transform = new Transform3D(new Basis(Vector3.Back, ang), new Vector3(k == 0 ? -.3f : .3f, 1.35f, .1f));
            }
            string t = Mathf.Abs(gNew) < .5f ? "LEVEL" : "1 IN " + Mathf.RoundToInt(1000f / Mathf.Abs(gNew));
            Far(FxText(root, t, new Vector3(0f, .95f, .106f), .1f, Colors.Black), 250f);
        }

        void BuildLineSigns()
        {
            FxInit();
            foreach (var e in sc.Graph.Edges.Values)
            {
                if (e.Turnout) continue;
                TEdge n = null;
                foreach (var o in e.To.Outs) if (!o.Turnout) { n = o; break; }
                if (n == null || n == e) continue;
                float off = Mathf.Min(8f, n.Length * .5f);
                if (n.LimitKmh > 0f && n.LimitKmh < e.LimitKmh - .5f) FxSpeedBoard(n, off, "" + Mathf.RoundToInt(n.LimitKmh), false);
                else if (n.LimitKmh >= 100f && n.LimitKmh > e.LimitKmh + .5f) FxSpeedBoard(n, off, "T/P", true);
                if (Mathf.Abs(n.Gradient - e.Gradient) > .5f) FxGradientPost(n, Mathf.Min(24f, n.Length * .5f), e.Gradient, n.Gradient);
            }
        }
    }
}
