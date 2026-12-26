using Godot;
using System.Collections.Generic;

namespace TNBCY
{
    // v5.149 / APK 193: nine kinds of walls and fences along the line from Secunderabad to the km 3 post, on both sides of the tracks.
    // The kinds follow the reference photos: green hexagonal wire mesh, blue welded mesh with Y posts and razor wire, black welded mesh with Y posts, razor wire,
    // a concrete kerb and a walkway, new red brick with grey cement (also as a low wall under wire mesh), old dark brick (whole and broken), a grey concrete wall with barbed wire,
    // and black mesh on an old brick plinth. A kind runs for 60 to 140 m, then another follows, with now and then an open stretch.
    // SCENERY RULE (SCENERY_RULES.txt): only beside the tracks. The fence follows the outermost track on each side (4.6 m from its centre, inside the level shoulder of the embankment),
    // never the empty ground. It keeps away from level crossings, platforms, the footbridge and the walls that are already there (the platform side up to 820 m past the platform end is left to the cream and brick walls).
    // The wire panels are flat quads that the shader draws as wire (hexagons, welded squares, razor coils), so a 10 m piece is only a few hundred triangles.
    // Started by BushAuto (SecFenceTick, twice a second) after the old brick walls. Every step is inside try / catch.
    // The fences are built in small steps: after about 6 ms of work the build waits for the next frame, so it causes no long freeze while driving.
    //
    // v5.163 / APK 207:
    //  - STEADY WIRE: the old shader threw pixels away with no smoothing, so far wire (thinner than a pixel) crawled while the train moved. The wire is now never thinner than about one pixel
    //    (derivative width), and once a mesh cell is smaller than a pixel the panel turns into a fixed screen dither of the average wire cover, which does not move with the camera.
    //  - The fences run on past the km 3 post as far as the road tunnel (Data/tunnel_crossing.json, 24 m short of its centre). Without a tunnel they still stop at km 3.
    //  - They keep clear of the old brick walls and the service road (soWallPts, soRoadPts of MainSecOldWalls.cs), so two kinds of wall never stand inside each other.
    public partial class Main
    {
        const int SfStyles = 9;
        bool sfDone, sfBuilding; object sfGraph; int sfWait;
        ArrayMesh[] sfMesh; ShaderMaterial sfMat;
        readonly List<Node> sfNodes = new List<Node>();

        // vertex colour alpha tells the kind of surface: 1 solid, .75 hexagonal wire, .5 welded wire, .25 razor wire coils. UV is in metres.
        // px = the size of one screen pixel on the panel in metres. The wire is never thinner than about one pixel, and when one mesh cell is smaller than a pixel the pattern is replaced
        // by a dither of the average cover (the noise is fixed to the screen, so nothing crawls).
        const string SfShader = @"
shader_type spatial;
render_mode cull_disabled, diffuse_lambert, specular_disabled;
float hexd(vec2 p) { p = abs(p); return max(dot(p, vec2(0.5, 0.8660254)), p.x); }
void fragment() {
    float a = COLOR.a;
    if (a < 0.9) {
        vec2 q = UV;
        float px = max(fwidth(q.x) + fwidth(q.y), 0.0005);
        float keep = 0.0;
        float avg = 0.3;
        float cs = 0.075;
        if (a > 0.6) {
            float hw = max(0.0075, px * 0.7);
            vec2 g = q / 0.075;
            vec2 s = vec2(1.0, 1.7320508);
            vec4 hc = floor(vec4(g, g - vec2(1.0, 0.5)) / s.xyxy) + 0.5;
            vec4 h = vec4(g - hc.xy * s, g - (hc.zw + 0.5) * s);
            vec2 hh = dot(h.xy, h.xy) < dot(h.zw, h.zw) ? h.xy : h.zw;
            keep = step(abs(hexd(hh) - 0.5), hw / 0.075);
            avg = 0.40; cs = 0.075;
        } else if (a > 0.4) {
            float hw = max(0.0055, px * 0.7);
            float vx = abs(fract(q.x / 0.075 + 0.5) - 0.5) * 0.075;
            float hy = abs(fract(q.y / 0.2 + 0.5) - 0.5) * 0.2;
            keep = max(step(vx, hw), step(hy, hw * 1.3));
            avg = 0.26; cs = 0.075;
        } else {
            float hw = max(0.007, px * 0.9);
            vec2 c1 = vec2((fract(q.x / 0.42 + 0.5) - 0.5) * 0.42, q.y);
            vec2 c2 = vec2((fract(q.x / 0.42) - 0.5) * 0.42, q.y);
            keep = max(step(abs(length(c1) - 0.19), hw * 1.2), step(abs(length(c2) - 0.19), hw * 1.2));
            avg = 0.30; cs = 0.42;
        }
        float fade = smoothstep(cs * 0.3, cs * 0.8, px);
        float n = fract(52.9829189 * fract(dot(FRAGCOORD.xy, vec2(0.06711056, 0.00583715))));
        keep = mix(keep, step(n, avg), fade);
        if (keep < 0.5) { discard; }
    }
    ALBEDO = COLOR.rgb;
    ROUGHNESS = 0.8;
}";

        static readonly Color SfGreen = new Color(.10f, .34f, .16f, 1f), SfBlue = new Color(.12f, .30f, .62f, 1f), SfBlack = new Color(.07f, .07f, .08f, 1f);
        static readonly Color SfConc = new Color(.56f, .55f, .52f, 1f), SfSteel = new Color(.55f, .56f, .58f, 1f);
        static readonly Color[] SfPalNew = { new Color(.80f, .34f, .20f, 1f), new Color(.72f, .28f, .17f, 1f), new Color(.86f, .42f, .26f, 1f), new Color(.66f, .27f, .17f, 1f), new Color(.78f, .38f, .24f, 1f) };
        static readonly Color[] SfPalOld = { new Color(.38f, .18f, .13f, 1f), new Color(.30f, .17f, .13f, 1f), new Color(.46f, .24f, .17f, 1f), new Color(.26f, .20f, .18f, 1f), new Color(.52f, .28f, .19f, 1f), new Color(.22f, .16f, .14f, 1f) };
        static readonly float[] SfBrokenH = { 2.30f, 2.30f, 1.95f, 1.20f, .66f, .90f, 1.50f, 2.10f, 2.30f, 2.30f };

        // ------------------------------------------------------------------ mesh helpers (every vertex gets colour, normal and UV)
        static void SfV(SurfaceTool sf, Vector3 p, Vector3 n, Color c, Vector2 uv) { sf.SetColor(c); sf.SetNormal(n); sf.SetUV(uv); sf.AddVertex(p); }

        static void SfQuad(SurfaceTool sf, Vector3 a, Vector3 b, Vector3 c, Vector3 d, Vector3 n, Color col, Vector2 ua, Vector2 ub, Vector2 uc, Vector2 ud)
        {
            SfV(sf, a, n, col, ua); SfV(sf, b, n, col, ub); SfV(sf, c, n, col, uc);
            SfV(sf, a, n, col, ua); SfV(sf, c, n, col, uc); SfV(sf, d, n, col, ud);
        }

        static void SfBox(SurfaceTool sf, float x0, float x1, float y0, float y1, float z0, float z1, Color c)
        {
            Vector2 z = Vector2.Zero;
            Vector3 A = new Vector3(x0, y0, z0), B = new Vector3(x1, y0, z0), C = new Vector3(x1, y1, z0), D = new Vector3(x0, y1, z0);
            Vector3 E = new Vector3(x0, y0, z1), F = new Vector3(x1, y0, z1), G = new Vector3(x1, y1, z1), H = new Vector3(x0, y1, z1);
            SfQuad(sf, A, B, C, D, new Vector3(0, 0, -1), c, z, z, z, z);
            SfQuad(sf, E, F, G, H, new Vector3(0, 0, 1), c, z, z, z, z);
            SfQuad(sf, A, E, H, D, new Vector3(-1, 0, 0), c, z, z, z, z);
            SfQuad(sf, B, F, G, C, new Vector3(1, 0, 0), c, z, z, z, z);
            SfQuad(sf, A, B, F, E, new Vector3(0, -1, 0), c, z, z, z, z);
            SfQuad(sf, D, C, G, H, new Vector3(0, 1, 0), c, z, z, z, z);
        }

        // a slanted bar with a square cross-section (the arms of the Y posts)
        static void SfBar(SurfaceTool sf, Vector3 a, Vector3 b, float w, Color col)
        {
            Vector3 d = b - a; float L = d.Length(); if (L < 1e-4f) return; d /= L;
            Vector3 s = Mathf.Abs(d.Y) > .95f ? Vector3.Right : d.Cross(Vector3.Up).Normalized();
            Vector3 u = s.Cross(d).Normalized();
            Vector3 sw = s * w, uw = u * w; Vector2 z = Vector2.Zero;
            Vector3 a0 = a - sw - uw, a1 = a + sw - uw, a2 = a + sw + uw, a3 = a - sw + uw;
            Vector3 b0 = b - sw - uw, b1 = b + sw - uw, b2 = b + sw + uw, b3 = b - sw + uw;
            SfQuad(sf, a0, a1, b1, b0, -u, col, z, z, z, z);
            SfQuad(sf, a1, a2, b2, b1, s, col, z, z, z, z);
            SfQuad(sf, a2, a3, b3, b2, u, col, z, z, z, z);
            SfQuad(sf, a3, a0, b0, b3, -s, col, z, z, z, z);
        }

        // a flat wire panel in the plane x; the shader draws the wire. vc = height that counts as v = 0 (the coils are centred on it)
        static void SfPanel(SurfaceTool sf, float x, float y0, float y1, float z0, float z1, Color col, float code, float vc)
        {
            Color c = new Color(col.R, col.G, col.B, code);
            SfQuad(sf, new Vector3(x, y0, z0), new Vector3(x, y0, z1), new Vector3(x, y1, z1), new Vector3(x, y1, z0), new Vector3(1, 0, 0), c,
                   new Vector2(z0, y0 - vc), new Vector2(z1, y0 - vc), new Vector2(z1, y1 - vc), new Vector2(z0, y1 - vc));
        }

        static void SfPosts(SurfaceTool sf, Color col, float h, float w, bool yArms)
        {
            for (int i = 0; i < 5; i++)
            {
                float z = -5f + i * 2.5f;
                SfBox(sf, -.12f, .12f, 0f, .06f, z - .12f, z + .12f, SfConc);
                SfBox(sf, -w, w, 0f, h, z - w, z + w, col);
                if (yArms)
                {
                    SfBar(sf, new Vector3(0f, h, z), new Vector3(.5f, h + .42f, z), .03f, col);
                    SfBar(sf, new Vector3(0f, h, z), new Vector3(-.5f, h + .42f, z), .03f, col);
                }
            }
        }

        // razor wire coils on both arms of the Y posts
        static void SfCoils(SurfaceTool sf, float h, Color col)
        {
            float yc = h + .42f;
            SfPanel(sf, .5f, yc - .22f, yc + .22f, -5f, 5f, col, .25f, yc);
            SfPanel(sf, -.5f, yc - .22f, yc + .22f, -5f, 5f, col, .25f, yc);
        }

        // courses of bricks with joints, a damp base, soot, patches of plaster and a coping. hs = heights of the 1 m parts for a broken wall
        static void SfBrick(SurfaceTool sf, RandomNumberGenerator rng, float h, float ch, Color[] pal, Color mortar, float gap, float damp, float soot, float plaster, bool coping, float[] hs)
        {
            for (int j = 0; j < 10; j++)
            {
                float z0 = -5f + j, z1 = z0 + 1f, hj = hs != null ? hs[j] : h;
                SfBox(sf, .012f, .36f, 0f, hj, z0 - .01f, z1 + .01f, mortar);
                for (int c = 0; ; c++)
                {
                    float y0 = c * ch; if (y0 >= hj) break;
                    float y1 = Mathf.Min(hj, y0 + ch - gap);
                    Color bc = pal[rng.RandiRange(0, pal.Length - 1)];
                    float dm = Mathf.Clamp(1f - y0 / .9f, 0f, 1f) * rng.RandfRange(0f, damp);
                    bc = bc.Lerp(new Color(.18f, .24f, .12f, 1f), dm * .5f);
                    float sk = Mathf.Clamp((y0 - h * .65f) / (h * .5f), 0f, 1f) * rng.RandfRange(0f, soot);
                    bc = bc.Lerp(new Color(.20f, .17f, .16f, 1f), sk);
                    if (rng.Randf() < plaster) bc = bc.Lerp(new Color(.74f, .66f, .54f, 1f), .75f);
                    float k = rng.RandfRange(.85f, 1.1f);
                    bc = new Color(Mathf.Min(1f, bc.R * k), Mathf.Min(1f, bc.G * k), Mathf.Min(1f, bc.B * k), 1f);
                    SfBox(sf, 0f, .30f, y0 + gap * .5f, y1, z0 + gap * .5f, z1 - gap * .5f, bc);
                }
                if (coping && (hs == null || hj > h - .01f))
                {
                    float k = rng.RandfRange(.8f, 1.15f);
                    SfBox(sf, -.05f, .41f, h, h + .12f, z0, z1, new Color(.46f * k, .44f * k, .40f * k, 1f));
                }
            }
            float[] pz0 = { -5.02f, -.24f, 4.78f }, pz1 = { -4.78f, .24f, 5.02f };
            Color pier = pal[0].Lerp(new Color(.2f, .15f, .13f, 1f), .35f);
            for (int p = 0; p < 3; p++)
            {
                float hp = (hs != null && p == 1) ? 1.3f : h + .2f;
                SfBox(sf, -.10f, .46f, 0f, hp, pz0[p], pz1[p], pier);
            }
        }

        static ArrayMesh SfMake(int style)
        {
            var sf = new SurfaceTool(); sf.Begin(Mesh.PrimitiveType.Triangles);
            var rng = new RandomNumberGenerator { Seed = 9100UL + (ulong)style };
            Color mNew = new Color(.58f, .58f, .57f, 1f), mOld = new Color(.34f, .30f, .27f, 1f);
            switch (style)
            {
                case 0:       // green posts, hexagonal wire mesh
                    SfPosts(sf, SfGreen, 1.8f, .04f, false);
                    SfPanel(sf, 0f, .08f, 1.76f, -5f, 5f, new Color(.16f, .46f, .22f, 1f), .75f, 0f);
                    SfBox(sf, -.012f, .012f, 1.76f, 1.79f, -5f, 5f, SfGreen);
                    break;
                case 1:       // blue Y posts, welded mesh, razor coils
                    SfPosts(sf, SfBlue, 2.0f, .045f, true);
                    SfPanel(sf, 0f, .15f, 2.0f, -5f, 5f, new Color(.80f, .83f, .86f, 1f), .5f, 0f);
                    SfCoils(sf, 2.0f, SfSteel);
                    break;
                case 2:       // black Y posts, welded mesh, razor coils, concrete kerb and a walkway along the track
                    SfPosts(sf, SfBlack, 2.1f, .045f, true);
                    SfPanel(sf, 0f, .2f, 2.1f, -5f, 5f, new Color(.06f, .06f, .07f, 1f), .5f, 0f);
                    SfCoils(sf, 2.1f, new Color(.28f, .28f, .30f, 1f));
                    SfBox(sf, -.15f, .15f, 0f, .2f, -5f, 5f, SfConc);
                    SfBox(sf, -1.7f, -.15f, 0f, .05f, -5f, 5f, new Color(.60f, .58f, .55f, 1f));
                    break;
                case 3:       // new red brick low wall with green hexagonal mesh above
                    SfBrick(sf, rng, .95f, .115f, SfPalNew, mNew, .018f, .3f, .1f, .04f, true, null);
                    SfPanel(sf, 0f, 1.1f, 2.1f, -5f, 5f, new Color(.16f, .46f, .22f, 1f), .75f, 0f);
                    SfBox(sf, -.012f, .012f, 2.1f, 2.13f, -5f, 5f, SfGreen);
                    for (int i = 0; i < 3; i++) { float z = -5f + i * 5f; SfBox(sf, -.04f, .04f, 1.07f, 2.13f, z - .04f, z + .04f, SfGreen); }
                    break;
                case 4:       // new red brick wall with grey cement
                    SfBrick(sf, rng, 2.3f, .115f, SfPalNew, mNew, .018f, .3f, .15f, .03f, true, null);
                    break;
                case 5:       // old dark brick wall
                    SfBrick(sf, rng, 2.3f, .153f, SfPalOld, mOld, .012f, .7f, .6f, .07f, true, null);
                    break;
                case 6:       // old dark brick wall, broken
                    SfBrick(sf, rng, 2.3f, .153f, SfPalOld, mOld, .012f, .7f, .6f, .07f, true, SfBrokenH);
                    break;
                case 7:       // grey concrete wall with barbed wire on slanted arms
                    for (int i = 0; i < 4; i++)
                    {
                        float z0 = -5f + i * 2.5f, k = rng.RandfRange(.9f, 1.1f);
                        SfBox(sf, 0f, .12f, .12f, 2.0f, z0 + .06f, z0 + 2.44f, new Color(.58f * k, .57f * k, .54f * k, 1f));
                    }
                    for (int i = 0; i < 5; i++)
                    {
                        float z = -5f + i * 2.5f;
                        SfBox(sf, -.08f, .20f, 0f, 2.05f, z - .1f, z + .1f, SfConc);
                        SfBar(sf, new Vector3(.06f, 2.0f, z), new Vector3(.62f, 2.4f, z), .025f, SfConc);
                    }
                    for (int i = 0; i < 3; i++) SfBox(sf, .28f + i * .17f, .30f + i * .17f, 2.1f + i * .1f, 2.115f + i * .1f, -5f, 5f, new Color(.25f, .25f, .27f, 1f));
                    break;
                default:      // black Y posts and mesh on an old brick plinth
                    SfBrick(sf, rng, .6f, .153f, SfPalOld, mOld, .012f, .7f, .3f, .05f, true, null);
                    SfPosts(sf, SfBlack, 2.1f, .045f, true);
                    SfPanel(sf, 0f, .75f, 2.1f, -5f, 5f, new Color(.06f, .06f, .07f, 1f), .5f, 0f);
                    SfCoils(sf, 2.1f, new Color(.28f, .28f, .30f, 1f));
                    break;
            }
            return sf.Commit();
        }

        // ------------------------------------------------------------------ placing
        internal void SecFenceTick()
        {
            if (sc == null || sc.Graph == null || sfBuilding) return;
            if (sfDone && sfGraph != null && !ReferenceEquals(sfGraph, sc.Graph)) { SfClear(); sfDone = false; sfWait = 0; }
            if (sfDone) return;
            if (!secDone || sbmEdgeId != "d0" || !bwlBuilt || !bwlPlanted || !soDone) return;
            if (++sfWait < 6) return;
            SfRun();
        }

        // sfDone is set only when the build has ended, so the steps that wait for the fences (the road) still start after them
        async void SfRun()
        {
            sfBuilding = true; sfGraph = sc.Graph;
            var graph = sc.Graph;
            try { await SfBuild(); } catch (System.Exception ex) { GD.PrintErr("Fences: " + ex.Message); }
            if (!GodotObject.IsInstanceValid(this)) return;
            sfBuilding = false;
            if (sc != null && ReferenceEquals(graph, sc.Graph)) sfDone = true;
            else { SfClear(); sfWait = 0; }
        }

        void SfClear()
        {
            foreach (var n in sfNodes) if (n != null && GodotObject.IsInstanceValid(n)) n.QueueFree();
            sfNodes.Clear();
        }

        // the distance along the Down main of the point on it that is nearest to p
        float SfRouteS(RouteCentre rc, Vector3 p)
        {
            float best = 1e30f, bs = 0f;
            for (float s = 0f; s < rc.Total; s += 5f)
            {
                rc.At(s, out Vector3 q, out Vector3 d);
                float dx = q.X - p.X, dz = q.Z - p.Z, d2 = dx * dx + dz * dz;
                if (d2 < best) { best = d2; bs = s; }
            }
            return bs;
        }

        // v5.163: where the road tunnel crosses the line (Data/tunnel_crossing.json, the same file MainTunnelCrossing.cs reads): the distance along the Down main, or -1 when there is no tunnel
        float SfTunnelS(RouteCentre rc)
        {
            try
            {
                float km = 3.9f;
                if (Godot.FileAccess.FileExists("res://Data/tunnel_crossing.json"))
                {
                    var c = LoadJson<TcxCfg>("res://Data/tunnel_crossing.json");
                    if (c != null) { if (!c.enabled) return -1f; km = c.km; }
                }
                float s = km * 1000f + EmbDatum;
                if (s < 50f || s > rc.Total - 50f) return -1f;
                return s;
            }
            catch (System.Exception ex) { GD.PrintErr("Fences tunnel: " + ex.Message); return -1f; }
        }

        bool SfFree(Vector3 p, List<Vector3> xings)
        {
            p.Y = 0f;
            if (BushNear(bwlWallPts, p, 9f) || BushNear(xings, p, 28f)) return false;
            if (BushNear(soWallPts, p, 7f) || BushNear(soRoadPts, p, 9f)) return false;      // v5.163: not inside the old brick walls or the service road
            if (PfFobZone(p)) return false;
            foreach (var f in fxPlat) { float ex = f.X - p.X, ez = f.Z - p.Z; if (ex * ex + ez * ez < 64f) return false; }
            if (EmbDepthAt(p) > .003f) return false;
            return true;
        }

        async System.Threading.Tasks.Task SfBuild()
        {
            var graph = sc.Graph;
            TStation stn = null;
            foreach (var st in graph.Stations)
                if (st != null && st.Edge != null && !st.Edge.Virtual && RTIsSec(st) && st.Edge.Id == "d0") { stn = st; break; }
            if (stn == null) return;

            ulong t0 = Time.GetTicksUsec();
            // waits for the next frame when this one has had enough work; false = the drive was left, so stop
            async System.Threading.Tasks.Task<bool> Pause()
            {
                if (Time.GetTicksUsec() - t0 < 6000) return true;
                await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
                if (!GodotObject.IsInstanceValid(this) || !IsInsideTree() || sc == null || !ReferenceEquals(graph, sc.Graph)) return false;
                t0 = Time.GetTicksUsec();
                return true;
            }

            float lo, b0, b1; SbmPlan(stn, out lo, out b0, out b1);
            TEdge e = stn.Edge; float sm0 = stn.Side == "L" ? -1f : 1f;
            var rc = new RouteCentre(graph);
            if (!await Pause()) return;
            float sB1 = SfRouteS(rc, e.PosAt(Mathf.Min(b1, e.Length)));
            float tunS = SfTunnelS(rc);
            float endS = tunS > 0f ? tunS - 24f : EmbDatum + 3000f;      // up to the road tunnel (24 m short of its centre), else up to the km 3 post
            float len = endS - sB1 - 20f;
            if (len < 100f) return;
            if (!await Pause()) return;
            var path = BwlWalk(e, Mathf.Min(b1 + 20f, e.Length), len, true);
            if (path.Count == 0) return;

            // a grid of points along every track, so the fence can follow the outermost track on each side
            var grid = new Dictionary<long, List<Vector3>>();
            foreach (var ed in new List<TEdge>(graph.Edges.Values))
            {
                if (ed == null || ed.Virtual || ed.Pts == null || ed.Pts.Count < 2) continue;
                if (!await Pause()) return;
                for (float t = 0f; t <= ed.Length; t += 4f)
                {
                    Vector3 q = ed.PosAt(t); q.Y = 0f;
                    long ck = ScKey(q.X, q.Z, 24f);
                    List<Vector3> gl; if (!grid.TryGetValue(ck, out gl)) { gl = new List<Vector3>(); grid[ck] = gl; }
                    gl.Add(q);
                }
            }

            if (sfMesh == null)
            {
                var made = new ArrayMesh[SfStyles];
                for (int i = 0; i < SfStyles; i++) { if (!await Pause()) return; made[i] = SfMake(i); }
                sfMat = new ShaderMaterial { Shader = new Shader { Code = SfShader } };
                sfMesh = made;
            }
            var rng = new RandomNumberGenerator { Seed = 6149 };
            var xings = BushCrossings();
            var cells = new Dictionary<long, List<Transform3D>[]>();
            int[] cur = { 0, 0 }, left = { 0, 0 }, last = { -1, -1 };
            int placed = 0;
            for (int k = 0; k < path.Count; k++)
            {
                if (!await Pause()) return;
                var q = path[k]; Vector3 d = q.D, r0 = Right(d);
                float lmin = 0f, lmax = 0f;
                for (int gx = -2; gx <= 2; gx++)
                    for (int gz = -2; gz <= 2; gz++)
                    {
                        List<Vector3> gl;
                        if (!grid.TryGetValue(ScKey(q.P.X + gx * 24f, q.P.Z + gz * 24f, 24f), out gl)) continue;
                        foreach (var t in gl)
                        {
                            float vx = t.X - q.P.X, vz = t.Z - q.P.Z;
                            float al = vx * d.X + vz * d.Z; if (al < -7f || al > 7f) continue;
                            float lat = vx * r0.X + vz * r0.Z; if (lat < -40f || lat > 40f) continue;
                            if (lat < lmin) lmin = lat;
                            if (lat > lmax) lmax = lat;
                        }
                    }
                for (int side = 0; side < 2; side++)
                {
                    if (left[side] <= 0)
                    {
                        if (rng.Randf() < .07f) { cur[side] = -1; left[side] = rng.RandiRange(2, 4); }
                        else
                        {
                            int s; do { s = rng.RandiRange(0, SfStyles - 1); } while (s == last[side]);
                            last[side] = s; cur[side] = s; left[side] = rng.RandiRange(6, 14);
                        }
                    }
                    left[side]--;
                    if (cur[side] < 0 || k < 30) continue;
                    bool plat = side == 0 ? sm0 > 0f : sm0 < 0f;
                    if (plat && k < 82) continue;                      // the cream and brick walls are there
                    float lat2 = side == 0 ? lmax + 4.6f : lmin - 4.6f;
                    Vector3 pos = q.P + r0 * lat2; pos.Y = 0f;
                    if (!SfFree(pos, xings)) continue;
                    Vector3 ax = side == 0 ? r0 : -r0;
                    var bs = new Basis(ax, Vector3.Up, ax.Cross(Vector3.Up).Normalized());
                    long key = ScKey(pos.X, pos.Z, 450f);
                    List<Transform3D>[] arr;
                    if (!cells.TryGetValue(key, out arr)) { arr = new List<Transform3D>[SfStyles]; for (int i = 0; i < SfStyles; i++) arr[i] = new List<Transform3D>(); cells[key] = arr; }
                    arr[cur[side]].Add(new Transform3D(bs, pos)); placed++;
                }
            }
            foreach (var kv in cells)
                for (int s = 0; s < SfStyles; s++)
                {
                    var l = kv.Value[s]; if (l.Count == 0) continue;
                    if (!await Pause()) return;
                    int before = GetChildCount();
                    var mm = MM(sfMesh[s], sfMat, l.Count, 600f);
                    for (int i = 0; i < l.Count; i++) mm.SetInstanceTransform(i, l[i]);
                    for (int i = before; i < GetChildCount(); i++) sfNodes.Add(GetChild(i));      // noted at once, before other code adds its own parts
                }
            if (!await Pause()) return;
            try { RefreshVisibilityAnchors(); } catch (System.Exception ex) { GD.PrintErr("Fence anchors: " + ex.Message); }
            GD.Print("Fences: " + placed + " wall and fence pieces from the platform end to " + (tunS > 0f ? "the road tunnel" : "the km 3 post"));
        }
    }
}
