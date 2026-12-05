using Godot;
using System.Collections.Generic;

namespace TNBCY
{
    // v5.94: 3D body of the coaches that belong to a coach set (Data/coaches.json), modelled on the real LHB air-conditioned coach:
    // red band above a grey lower body, grey end caps with a red wedge, yellow edge stripe, framed black windows, red doors with grab rails,
    // black rubber gangway, ribbed roof with vents, equipment boxes, compressors, tanks and FIAT type bogies with coil springs.
    // One mesh per coach type and livery, shared by every coach of that kind, so many coaches cost few draw calls.
    public partial class Main
    {
        void EnsureCarMat()
        {
            if (carMat == null) carMat = new StandardMaterial3D { VertexColorUseAsAlbedo = true, Roughness = .55f, Metallic = .12f, CullMode = BaseMaterial3D.CullModeEnum.Disabled };
        }

        ArrayMesh LhbCoachMesh(VehicleSpec v, float L)
        {
            string key = "setcoach2|" + v.coachSet + "|" + v.coachLivery + "|" + v.coachType + "|" + L.ToString("0.0") + "|" + v.bogieCentreM.ToString("0.0");
            ArrayMesh m; if (carMeshes.TryGetValue(key, out m)) return m;

            CoachSetSpec set = CoachCatalog.Get(v.coachSet);
            CoachTypeSpec ty = set != null ? set.FindType(v.coachType) : null;
            LiverySpec lv = set != null ? set.FindLivery(v.coachLivery) : null;
            if (lv == null && set != null) lv = set.DefaultLivery();
            if (lv == null) lv = new LiverySpec();
            bool two = lv.TwoTone();
            Color body = lv.BodyColor(), stripe = lv.StripeColor(), roof = lv.RoofColor(), under = lv.UnderColor();
            Color lower = two ? lv.LowerColor() : body;
            string style = ty != null ? ty.style : "ac";
            int wn = ty != null ? ty.windows : 9;
            float bc = v.bogieCentreM > .5f ? v.bogieCentreM : L * .37f;

            m = BuildMesh(st =>
            {
                var glass = new Color(.05f, .05f, .055f); var frame = new Color(.03f, .03f, .035f);
                var steel = new Color(.40f, .41f, .44f); var black = new Color(.05f, .05f, .06f); var rubber = new Color(.04f, .04f, .045f);
                var bogCol = new Color(.60f, .64f, .70f); var spring = new Color(.80f, .84f, .88f); var white = new Color(.92f, .92f, .92f);
                float b0 = 1.05f, top = 4.05f, bl = L - .7f, half = bl * .5f;      // body length; the gangways fill the rest up to L
                float yLow = b0 + .58f, yRed = b0 + 2.35f, yMid = (yLow + yRed) * .5f;
                float capL = two ? 1.5f : 0f;                                      // grey end cap length (two-tone coaches)

                // shell: grey lower body, red band, grey shoulder (rolled roof edge)
                BoxC(st, new Vector3(0f, b0 + .29f, 0f), new Vector3(3.2f, .58f, bl), lower);
                BoxC(st, new Vector3(0f, yMid, 0f), new Vector3(3.2f, yRed - yLow, (half - capL) * 2f), body);
                BoxC(st, new Vector3(0f, (yRed + top) * .5f, 0f), new Vector3(3.2f, top - yRed, bl), two ? roof : body);
                if (two)
                    foreach (float sd in new[] { -1f, 1f })
                    {
                        BoxC(st, new Vector3(0f, yMid, sd * (half - capL * .5f)), new Vector3(3.2f, yRed - yLow, capL), lower);              // grey end cap
                        foreach (float sx in new[] { -1f, 1f })
                        {
                            float x = sx * 1.606f; Vector3 nrm = sx > 0f ? Vector3.Right : Vector3.Left;
                            QC(st, new Vector3(x, yLow, sd * (half - capL)), new Vector3(x, yRed, sd * (half - capL)), new Vector3(x, yRed, sd * half), new Vector3(x, yRed - .35f, sd * half), nrm, body);   // red wedge
                            BoxC(st, new Vector3(sx * 1.605f, b0 + 1.225f, sd * (half - .06f)), new Vector3(.03f, 2.45f, .12f), stripe);     // yellow edge stripe
                        }
                    }

                // roof: crown, raised ribbed ridge, end vents
                BoxC(st, new Vector3(0f, top + .06f, 0f), new Vector3(2.9f, .12f, bl - .3f), roof);
                BoxC(st, new Vector3(0f, top + .17f, 0f), new Vector3(2.1f, .10f, bl - 5.0f), roof.Darkened(.04f));
                for (int i = 0; i < 5; i++) BoxC(st, new Vector3(-.8f + i * .4f, top + .23f, 0f), new Vector3(.05f, .03f, bl - 5.2f), roof.Darkened(.22f));
                foreach (float sd in new[] { -1f, 1f })
                {
                    for (int k = 0; k < 4; k++) BoxC(st, new Vector3(-.45f + k * .3f, top + .13f, sd * (half - 1.0f)), new Vector3(.2f, .03f, .16f), frame);
                    foreach (float sx in new[] { -1f, 1f }) BoxC(st, new Vector3(sx * 1.62f, top - .28f, sd * (half - 2.2f)), new Vector3(.04f, .34f, .9f), frame);   // side vent grille
                }
                if (style != "power")
                    foreach (float rz in new[] { -bl * .26f, bl * .26f }) BoxC(st, new Vector3(0f, top + .28f, rz), new Vector3(1.5f, .12f, 1.8f), roof.Darkened(.12f));   // roof air-conditioning hatches

                // legacy single-colour liveries keep their gold line
                if (!two)
                {
                    BoxC(st, new Vector3(0f, b0 + 1.0f, 0f), new Vector3(3.23f, .16f, bl * .998f), stripe);
                    BoxC(st, new Vector3(0f, b0 + .76f, 0f), new Vector3(3.23f, .05f, bl * .998f), stripe);
                }

                // windows (rounded black rubber frame, dark glass) or louvres (power car)
                float wy = b0 + 1.29f;
                if (style == "power")
                {
                    int n = Mathf.Max(2, wn); float span = (half - 2.8f) * 2f, pitch = span / n;
                    for (int i = 0; i < n; i++)
                    {
                        float z = -span * .5f + pitch * (i + .5f);
                        foreach (float sx in new[] { -1f, 1f })
                        {
                            BoxC(st, new Vector3(sx * 1.61f, wy, z), new Vector3(.06f, 1.5f, pitch * .74f), frame);
                            for (int k = 0; k < 5; k++) BoxC(st, new Vector3(sx * 1.64f, wy - .6f + k * .3f, z), new Vector3(.03f, .06f, pitch * .64f), steel.Darkened(.3f));
                        }
                    }
                }
                else
                {
                    int n = Mathf.Max(2, wn); float span = (half - 3.4f) * 2f, pitch = span / n;
                    float wl = Mathf.Min(1.2f, pitch * .66f), wh = style == "pantry" ? .62f : .91f;
                    for (int i = 0; i < n; i++)
                    {
                        float z = -span * .5f + pitch * (i + .5f);
                        foreach (float sx in new[] { -1f, 1f })
                        {
                            BoxC(st, new Vector3(sx * 1.61f, wy, z), new Vector3(.06f, wh + .12f, wl + .06f), frame);
                            BoxC(st, new Vector3(sx * 1.61f, wy, z), new Vector3(.06f, wh, wl + .18f), frame);
                            BoxC(st, new Vector3(sx * 1.635f, wy, z), new Vector3(.03f, wh - .1f, wl - .06f), glass);
                        }
                    }
                }

                // yellow information plates and the round emblem under the windows
                if (two)
                    foreach (float sx in new[] { -1f, 1f })
                    {
                        foreach (float zc in new[] { -2.2f, -.1f, 2.0f }) BoxC(st, new Vector3(sx * 1.61f, b0 + 2.05f, zc), new Vector3(.04f, .22f, 1.7f), stripe);
                        CylC(st, new Vector3(sx * 1.62f, b0 + .36f, 0f), .1f, .012f, 0, white);
                    }

                // doors (red, dark edge, small window, two grab rails) and the small end window above the vestibule
                foreach (float sd in new[] { -1f, 1f })
                    foreach (float sx in new[] { -1f, 1f })
                    {
                        float z = sd * (half - 2.1f);
                        BoxC(st, new Vector3(sx * 1.608f, b0 + 1.2f, z), new Vector3(.04f, 2.34f, 1.18f), body.Darkened(.5f));
                        BoxC(st, new Vector3(sx * 1.622f, b0 + 1.2f, z), new Vector3(.04f, 2.26f, 1.06f), body);
                        BoxC(st, new Vector3(sx * 1.64f, b0 + 1.65f, z), new Vector3(.03f, .95f, .5f), frame);
                        BoxC(st, new Vector3(sx * 1.652f, b0 + 1.65f, z), new Vector3(.02f, .85f, .4f), glass);
                        foreach (float rz in new[] { -.62f, .62f }) BoxC(st, new Vector3(sx * 1.65f, b0 + 1.1f, z + rz), new Vector3(.05f, 1.9f, .05f), bogCol);
                        float ez = sd * (half - .8f);
                        BoxC(st, new Vector3(sx * 1.61f, b0 + 1.6f, ez), new Vector3(.06f, 1.15f, .78f), frame);
                        BoxC(st, new Vector3(sx * 1.635f, b0 + 1.6f, ez), new Vector3(.03f, 1.0f, .64f), glass);
                        BoxC(st, new Vector3(sx * 1.65f, b0 + 1.6f, ez), new Vector3(.02f, .05f, .64f), bogCol);
                    }

                // ends: end wall, rubber gangway frame, centre buffer coupler, rusty end box and the steps under the doors
                foreach (float sd in new[] { -1f, 1f })
                {
                    BoxC(st, new Vector3(0f, b0 + 1.5f, sd * (half + .02f)), new Vector3(3.1f, 2.8f, .12f), lower.Darkened(.15f));
                    foreach (float px in new[] { -1f, 1f }) BoxC(st, new Vector3(px * .95f, b0 + 1.25f, sd * (half + .175f)), new Vector3(.42f, 2.5f, .35f), rubber);
                    BoxC(st, new Vector3(0f, b0 + 2.35f, sd * (half + .175f)), new Vector3(2.3f, .35f, .35f), rubber);
                    BoxC(st, new Vector3(0f, b0 + .1f, sd * (half + .175f)), new Vector3(1.5f, .08f, .35f), steel);
                    BoxC(st, new Vector3(0f, .98f, sd * (L * .5f - .06f)), new Vector3(.5f, .42f, .6f), steel);
                    BoxC(st, new Vector3(0f, .98f, sd * (L * .5f - .55f)), new Vector3(.32f, .30f, .6f), black);
                    BoxC(st, new Vector3(0f, b0 - .4f, sd * (half - .9f)), new Vector3(2.2f, .7f, 1.5f), under);
                    foreach (float sx in new[] { -1f, 1f })
                    {
                        float zc = sd * (half - 2.1f);
                        foreach (float rz in new[] { -.4f, .4f }) BoxC(st, new Vector3(sx * 1.55f, b0 - .35f, zc + rz), new Vector3(.04f, .8f, .04f), steel.Darkened(.3f));
                        for (int k = 0; k < 3; k++) BoxC(st, new Vector3(sx * 1.55f, b0 - .6f + k * .25f, zc), new Vector3(.04f, .04f, .84f), steel.Darkened(.3f));
                    }
                }

                // underframe: skirt, equipment boxes, water tanks, compressors
                BoxC(st, new Vector3(0f, 1.0f, 0f), new Vector3(3.0f, .14f, bl * .9f), under);
                BoxC(st, new Vector3(0f, .95f, 0f), new Vector3(1.2f, .55f, 3.0f), under);
                foreach (float ez in new[] { -4.2f, 4.2f }) BoxC(st, new Vector3(0f, .92f, ez), new Vector3(1.8f, .45f, 1.5f), under);
                foreach (float sx in new[] { -1f, 1f }) CylC(st, new Vector3(sx * .9f, .85f, 0f), .26f, 1.4f, 2, steel);
                foreach (float cz in new[] { -4.6f, -3.9f, 3.9f }) CylC(st, new Vector3(0f, .86f, cz), .22f, .5f, 0, bogCol);

                // FIAT type bogies: frame, light side beams, coil springs, central pivot (the wheels are separate, they turn)
                foreach (float bz in new[] { -bc, bc })
                {
                    BogieFrame(st, bz, new[] { -1.25f, 1.25f }, RailTop + .4575f, .97f, .14f);
                    BoxC(st, new Vector3(0f, .95f, bz), new Vector3(2.0f, .16f, .34f), bogCol);
                    CylC(st, new Vector3(0f, 1.0f, bz), .22f, .13f, 1, steel);
                    foreach (float sx in new[] { -1f, 1f })
                    {
                        BoxC(st, new Vector3(sx * 1.0f, .98f, bz), new Vector3(.16f, .22f, 3.4f), bogCol);
                        foreach (float off in new[] { -1.25f, 1.25f }) CylC(st, new Vector3(sx * .98f, .98f, bz + off), .14f, .14f, 1, spring);
                    }
                }
            });
            carMeshes[key] = m; return m;
        }

        // ------------------------------------------------------------------ Trains section: real 3D preview models (used by FrontEnd)
        // Engines whose model file is not in the project yet (optional ones, e.g. WAP-5) are left out of the list.
        internal List<LocoSpec> PreviewLocos()
        {
            LoadLocoCatalog();
            var list = new List<LocoSpec>();
            foreach (var l in locoList)
            {
                if (l.optional && !ResourceLoader.Exists("res://Assets/Locos/" + l.model + ".glb")) continue;
                list.Add(l);
            }
            return list;
        }

        // Hides every part of a model whose node name contains one of the given words (e.g. "Wheelset", "Pantograph"):
        // the game draws its own turning wheels and its own pantograph.
        void HideNodesNamed(Node n, List<string> words)
        {
            if (words == null || words.Count == 0) return;
            if (n is Node3D n3)
            {
                string nm = n.Name.ToString().ToLowerInvariant();
                foreach (var w in words)
                    if (!string.IsNullOrEmpty(w) && nm.Contains(w.ToLowerInvariant())) { n3.Visible = false; return; }
            }
            foreach (Node ch in n.GetChildren()) HideNodesNamed(ch, words);
        }

        internal Node3D PreviewLocoNode(string id)
        {
            LoadLocoCatalog(); EnsureCarMat();
            LocoSpec ls; if (string.IsNullOrEmpty(id) || !locoCat.TryGetValue(id, out ls)) return null;
            Node3D car = BuildLocoNode(ls); if (car == null) return null;
            HideNodesNamed(car, ls.hideNodes);
            var vis = new TrainVis();
            AddWheels(vis, car, 0, ls.wheelR, ls.axles.ToArray());
            if (ls.electric)
            {
                float baseY = RailTop + ls.roofY;
                car.AddChild(new MeshInstance3D { Mesh = PantMesh(6.32f - baseY), MaterialOverride = carMat, Position = new Vector3(0f, baseY, ls.pantZ) });
            }
            return car;
        }

        internal Node3D PreviewCoachNode(string setId, string typeId, string liveryId)
        {
            EnsureCarMat();
            CoachSetSpec set = CoachCatalog.Get(setId); if (set == null) return null;
            VehicleSpec v = CoachCatalog.PreviewVehicle(set, typeId, liveryId);
            float L = v.lengthM, bc = v.bogieCentreM > .5f ? v.bogieCentreM : L * .37f;
            var root = new Node3D();
            var car = new MeshInstance3D { Mesh = LhbCoachMesh(v, L), MaterialOverride = carMat };
            root.AddChild(car);
            var vis = new TrainVis();
            AddWheels(vis, root, 0, .4575f, new[] { -bc - 1.25f, -bc + 1.25f, bc - 1.25f, bc + 1.25f });
            return root;
        }
    }
}
