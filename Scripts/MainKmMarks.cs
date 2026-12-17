using Godot;
using System.Collections.Generic;
using System.Globalization;

namespace TNBCY
{
    // v5.156 / APK 200: review markers, so the owner can say exactly between which two points something needs work.
    //  1. Posts with a floating number along the line, on both sides, outside the outermost track (never between tracks): a small cyan post every 250 m, an amber post with a number every 500 m,
    //     and a tall red beacon with KM n every 1000 m. The numbers count from the same datum as the km posts of the scenery (EmbDatum = km 0, so km 2.5 and km 3 match MainScnRules.cs / MainSecFences.cs).
    //     Tall green beacons carry the station names with their km.
    //  2. A readout at the top of the screen that follows the front of the train: "km 2.43   between 2.25 and 2.50".
    // Switch: Show km markers in the pause menu (Settings.ShowKmMarks, on by default for this build). The posts are only built once, when the switch is on, and are hidden when it is off.
    // Started by BushAuto (KmMarkTick, twice a second). Every step is inside try / catch, so it can never stop the game.
    public partial class Main
    {
        bool kmkBuilt; object kmkGraph; int kmkWait;
        Node3D kmkRoot; CanvasLayer kmkLayer; Label kmkLabel; RouteCentre kmkRc; float kmkLastS = -1f;
        BoxMesh kmkBox; StandardMaterial3D kmkRed, kmkAmber, kmkCyan, kmkGreen;
        readonly HashSet<string> kmkErrs = new HashSet<string>();

        void KmkErr(string what, System.Exception ex) { if (kmkErrs.Add(what)) GD.PrintErr("KmMarks " + what + ": " + ex.Message); }
        static string KmkFmt(float km) { return km.ToString("0.00", CultureInfo.InvariantCulture); }
        static StandardMaterial3D KmkMat(Color c) { return new StandardMaterial3D { AlbedoColor = c, ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded }; }

        // a post and a number on both sides of the line at the distance s along the Down main; lateral = metres outside the outermost track
        void KmkPost(float s, string text, float h, float w, float px, float range, float lateral, Material mat, Color col)
        {
            kmkRc.At(s, out Vector3 q, out Vector3 d);
            Vector3 r0 = Right(d); float lmin, lmax; ScnExtent(q, d, r0, out lmin, out lmax);
            for (int side = 0; side < 2; side++)
            {
                Vector3 p = q + r0 * (side == 0 ? lmax + lateral : lmin - lateral);
                p.Y = -EmbDepthAt(new Vector3(p.X, 0f, p.Z));
                var pole = new MeshInstance3D { Mesh = kmkBox, MaterialOverride = mat, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off, VisibilityRangeEnd = range };
                kmkRoot.AddChild(pole); pole.Scale = new Vector3(w, h, w); pole.Position = p + Vector3.Up * (h * .5f);
                var l = new Label3D { Text = text, FontSize = 64, PixelSize = px, OutlineSize = 14, Modulate = col, Billboard = BaseMaterial3D.BillboardModeEnum.Enabled, NoDepthTest = true, VisibilityRangeEnd = range };
                kmkRoot.AddChild(l); l.Position = p + Vector3.Up * (h + px * 40f);
            }
        }

        void KmkBuild()
        {
            kmkRc = new RouteCentre(sc.Graph);
            kmkRoot = new Node3D { Name = "KmMarks" }; AddChild(kmkRoot);
            kmkBox = new BoxMesh { Size = Vector3.One };
            kmkRed = KmkMat(new Color(.95f, .20f, .20f)); kmkAmber = KmkMat(new Color(1f, .70f, .10f));
            kmkCyan = KmkMat(new Color(.25f, .85f, .95f)); kmkGreen = KmkMat(new Color(.20f, .85f, .35f));
            float total = kmkRc.Total; int k0 = Mathf.CeilToInt(-EmbDatum / 250f), n = 0, posts = 0;
            for (int k = k0; n < 400; k++)
            {
                float s = EmbDatum + k * 250f; if (s > total) break; n++;
                float km = k * .25f;
                try
                {
                    if (k % 4 == 0) KmkPost(s, "KM " + Mathf.RoundToInt(km), 40f, 1.1f, .06f, 3000f, 16f, kmkRed, new Color(1f, .45f, .40f));
                    else if (k % 2 == 0) KmkPost(s, KmkFmt(km), 16f, .5f, .035f, 1400f, 14f, kmkAmber, new Color(1f, .85f, .30f));
                    else KmkPost(s, KmkFmt(km), 7f, .3f, .02f, 700f, 12f, kmkCyan, new Color(.5f, .95f, 1f));
                    posts++;
                }
                catch (System.Exception ex) { KmkErr("post", ex); }
            }
            var seen = new HashSet<string>(); int stns = 0;
            foreach (var st in sc.Graph.Stations)
            {
                if (st == null || st.Edge == null || st.Edge.Virtual || string.IsNullOrEmpty(st.Name) || !seen.Add(st.Name)) continue;
                try
                {
                    Vector3 sp = st.Edge.PosAt(Mathf.Clamp(st.Offset, 0f, st.Edge.Length));
                    float s = SfRouteS(kmkRc, sp);
                    KmkPost(s, st.Name.ToUpperInvariant() + "  km " + KmkFmt((s - EmbDatum) / 1000f), 32f, .9f, .045f, 3000f, 22f, kmkGreen, new Color(.5f, 1f, .6f));
                    stns++;
                }
                catch (System.Exception ex) { KmkErr("station", ex); }
            }
            GD.Print("KmMarks: " + posts + " km posts and " + stns + " station beacons along " + KmkFmt(total / 1000f) + " km of line");
        }

        void KmkClear()
        {
            if (kmkRoot != null && GodotObject.IsInstanceValid(kmkRoot)) kmkRoot.QueueFree();
            kmkRoot = null; kmkRc = null; kmkBuilt = false; kmkGraph = null; kmkWait = 0; kmkLastS = -1f;
        }

        // the point of the Down main nearest to p: searched near the last answer (+-300 m, every 5 m), over the whole line when that fails
        float KmkNearestS(Vector3 p, out float dist)
        {
            float best = 1e30f, bs = 0f, a = 0f, b = kmkRc.Total;
            if (kmkLastS >= 0f) { a = Mathf.Max(0f, kmkLastS - 300f); b = Mathf.Min(kmkRc.Total, kmkLastS + 300f); }
            for (int pass = 0; pass < 2; pass++)
            {
                for (float s = a; s <= b; s += 5f)
                {
                    kmkRc.At(s, out Vector3 q, out Vector3 d);
                    float dx = q.X - p.X, dz = q.Z - p.Z, d2 = dx * dx + dz * dz;
                    if (d2 < best) { best = d2; bs = s; }
                }
                if (best <= 6400f || pass == 1 || kmkLastS < 0f) break;
                a = 0f; b = kmkRc.Total; best = 1e30f;
            }
            dist = Mathf.Sqrt(best); return bs;
        }

        void KmkReadout(bool on)
        {
            bool show = on && touch != null && touch.HudVisible && !paused && kmkRc != null;
            if (kmkLabel == null)
            {
                if (!show) return;
                kmkLayer = new CanvasLayer { Layer = 6 }; AddChild(kmkLayer);
                kmkLabel = Lbl("", 26, HorizontalAlignment.Center); Place(kmkLabel, .5f, 0, .5f, 0, -320, 158, 320, 194);
                kmkLabel.AddThemeColorOverride("font_color", new Color(1f, .90f, .45f));
                kmkLayer.AddChild(kmkLabel);
            }
            kmkLabel.Visible = show; if (!show) return;
            var T = sc.Train; var e = T.FrontSeg != null ? T.FrontSeg.Edge : null; if (e == null) return;
            Vector3 pos = e.PosAt(Mathf.Clamp(T.FrontOffset, 0f, e.Length));
            float dist; float s = KmkNearestS(pos, out dist);
            if (dist > 80f) { kmkLabel.Text = "off the main line"; return; }
            kmkLastS = s;
            float km = (s - EmbDatum) / 1000f, lo = Mathf.Floor(km * 4f) / 4f;
            kmkLabel.Text = "km " + KmkFmt(km) + "   between " + KmkFmt(lo) + " and " + KmkFmt(lo + .25f);
        }

        internal void KmMarkTick()
        {
            try
            {
                if (sc == null || sc.Graph == null) return;
                if (kmkBuilt && !ReferenceEquals(kmkGraph, sc.Graph)) KmkClear();
                bool on = Settings.ShowKmMarks;
                if (kmkRoot != null && GodotObject.IsInstanceValid(kmkRoot)) kmkRoot.Visible = on;
                if (!kmkBuilt)
                {
                    if (!on) { if (kmkLabel != null) kmkLabel.Visible = false; return; }
                    if (!(embReady || embGiveUp)) return;
                    if (++kmkWait < 6) return;
                    kmkBuilt = true; kmkGraph = sc.Graph;
                    try { KmkBuild(); } catch (System.Exception ex) { KmkErr("build", ex); }
                }
                KmkReadout(on);
            }
            catch (System.Exception ex) { KmkErr("tick", ex); }
        }
    }
}
