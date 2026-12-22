using Godot;
using System.Collections.Generic;
using System.Threading.Tasks;

namespace TNBCY
{
    // Light granite ballast update: medium-light neutral grey crushed granite on the track bed; dark formation ground/apron remains unchanged.
    //  - Ballast bed texture (matGravel): angular crushed granite and basalt, 3 - 6 cm, charcoal grey, dark blue-grey and medium grey stones, a few pale fractured edges,
    //    dusty grey-brown fines in the gaps, rough and matte, with a normal map. It replaces the light grey photo-style bed of MainBallastRocks.cs. The same material is
    //    used for the ballast between parallel tracks, so that is dark too. The texture is made in the background so the start does not stall.
    //  - Loose stones (the streamed stones on the slope, between the sleepers and the little chips beside the track) keep their shapes but get a dark blue-grey tint.
    //  - Formation under and beside the ballast (rtMudMat, also the 2.75 m shoulders of MainPhotoTex.cs): the light stone photo is replaced by dark dusty ballast ground
    //    (blue-grey to grey-brown, fine grain, a little darker where damp). This covers crossovers and points too, because they have formation strips like every track.
    //  - Station yards (Secunderabad Jn and every other station): a 4.6 m wide dark strip along every track near the station (platform zone, 110 m around it, crossovers and
    //    loop lines included), laid just under the formation strips, so the ground beside the ballast is dark and not grass or red soil.
    // Nothing is replaced if it is not found, and every step is wrapped in try / catch: if anything fails, the earlier look simply stays.
    // Called from NatureInit (MainNature.cs), after the game build and the photo surroundings are finished.
    // v5.181 (test): StartTimerAuto.Acc lines ("dark: shader swap", "dark: stones loop", "dark: yard apron", "dark: ballast texture") time the steps; they change nothing else.
    public partial class Main
    {
        static Task<RTTex> rtDarkBallastJob;
        bool rtDarkGroundDone, rtDarkTexDone; int rtDarkTries;
        static readonly Color RTDarkStoneTint = new Color(.76f, .77f, .76f);

        const string RTDarkFormationShader = @"
shader_type spatial;
render_mode diffuse_lambert, specular_disabled;
// balanced Indian railway formation ground v5.121
uniform sampler2D mud_tex : source_color, filter_linear_mipmap_anisotropic, repeat_enable;
uniform sampler2D macro_tex : filter_linear_mipmap, repeat_enable;
varying vec3 wp;
void vertex() { wp = (MODEL_MATRIX * vec4(VERTEX, 1.0)).xyz; }
void fragment() {
    vec2 uv = mod(wp.xz, 5000.0);
    float fd = smoothstep(60.0, 220.0, length(VERTEX));
    vec3 t1 = texture(mud_tex, uv * 0.32).rgb;
    vec3 t2 = texture(mud_tex, uv * 0.045).rgb;
    vec3 t3 = texture(mud_tex, uv * 1.7).rgb;
    vec3 m = texture(macro_tex, uv * 0.011).rgb;
    float g1 = clamp(dot(t1, vec3(0.3333)) / 0.25, 0.55, 1.5);
    float g2 = clamp(dot(t2, vec3(0.3333)) / 0.25, 0.7, 1.3);
    float g3 = clamp(dot(t3, vec3(0.3333)) / 0.25, 0.6, 1.45);
    float grain = g1 * 0.5 + g2 * 0.3 + mix(g3, 1.0, fd * 0.8) * 0.2;
    // Mid-tone compacted railway formation: neutral gravel grey with a restrained dusty brown cast.
    vec3 blueGrey = vec3(0.37, 0.38, 0.39);
    vec3 dustBrown = vec3(0.43, 0.40, 0.36);
    vec3 col = mix(blueGrey, dustBrown, smoothstep(0.30, 0.75, m.g)) * grain;
    float wet = smoothstep(0.35, 0.72, m.b);
    col *= mix(1.0, 0.90, wet);
    ALBEDO = pow(col, vec3(2.2));
    ROUGHNESS = 0.96;
}";

        // Dark crushed granite and basalt ballast: same stone layout as the old photo-style bed, new colours (red >= green is not needed here: blue-greys are meant).
        static RTTex RTMakeDarkBallast(int size)
        {
            const int cells = RTPhotoBallastCells;
            var alb = new byte[size * size * 3];
            var hgt = new float[size * size];
            for (int y = 0; y < size; y++)
                for (int x = 0; x < size; x++)
                {
                    float fu = x / (float)size * cells, fv = y / (float)size * cells;
                    float wu = fu + .9f * (RTNoise(fu * .5f, fv * .5f, cells / 2, 2901) - .5f);
                    float wv = fv + .9f * (RTNoise(fu * .5f + 3f, fv * .5f + 7f, cells / 2, 2902) - .5f);
                    int xi = Mathf.FloorToInt(wu), yi = Mathf.FloorToInt(wv);
                    float d1 = 99f, d2 = 99f, fx = 0f, fy = 0f;
                    int bx = 0, by = 0;
                    for (int j = -1; j <= 1; j++)
                        for (int i = -1; i <= 1; i++)
                        {
                            int cx = xi + i, cy = yi + j, wx = RTWrap(cx, cells), wy = RTWrap(cy, cells);
                            float px = cx + .1f + .8f * RTHash(wx, wy, 2911);
                            float py = cy + .1f + .8f * RTHash(wx, wy, 2912);
                            float sz = .60f + .95f * RTHash(wx, wy, 2913);
                            float dx = px - wu, dy = py - wv;
                            float ax = Mathf.Abs(dx), ay = Mathf.Abs(dy);
                            float d = (Mathf.Max(ax, ay) * .6f + (ax + ay) * .4f) / sz;     // angular, octagon-like stones of different sizes
                            if (d < d1) { d2 = d1; d1 = d; bx = wx; by = wy; fx = -dx / sz; fy = -dy / sz; }
                            else if (d < d2) d2 = d;
                        }

                    float r1 = RTHash(bx, by, 2921), r2 = RTHash(bx, by, 2922), r3 = RTHash(bx, by, 2923), r4 = RTHash(bx, by, 2924);
                    float v, cr, cg, cb;
                    if (r2 < .34f) { v = .23f + .07f * r1; cr = v * .98f; cg = v; cb = v * 1.04f; }                 // charcoal grey
                    else if (r2 < .62f) { v = .27f + .08f * r1; cr = v * .90f; cg = v * .99f; cb = v * 1.18f; }     // dark blue-grey
                    else if (r2 < .84f) { v = .40f + .09f * r1; cr = v; cg = v; cb = v * 1.02f; }                    // medium grey
                    else if (r2 < .94f) { v = .15f + .05f * r1; cr = v; cg = v * 1.01f; cb = v * 1.07f; }           // black basalt
                    else { v = .52f + .08f * r1; cr = v * 1.02f; cg = v; cb = v * .96f; }                           // pale granite

                    float facet = Mathf.Clamp(.72f + .70f * (.5f + (fx * (r3 - .5f) + fy * (r4 - .5f)) * 1.1f), .60f, 1.30f);
                    float edge = Mathf.Clamp((d2 - d1) * 3.2f, 0f, 1f);
                    float k = facet * (.40f + .60f * Mathf.Pow(edge, .7f)) * 1.05f;      // shadow in the gaps between the stones
                    float lite = (edge > .10f && edge < .30f && r4 > .45f) ? .08f + .06f * r3 : 0f;   // lighter fractured edges on some stones

                    float spk = RTHash(x * 5 + bx * 7, y * 5 + by * 3, 2906), spk2 = RTHash(x, y, 2909);
                    float speck = spk > .93f ? .08f + .07f * spk2 : (spk < .14f ? -.07f - .04f * spk2 : 0f);   // a few pale and dark flecks

                    float fr = (cr + speck + lite) * k, fg = (cg + speck + lite) * k, fb = (cb + speck + lite) * k;

                    float gap = (1f - edge) * .45f, dm = .75f + .5f * spk2;                // dusty grey-brown fines between the stones
                    fr = Mathf.Lerp(fr, .27f * dm, gap); fg = Mathf.Lerp(fg, .25f * dm, gap); fb = Mathf.Lerp(fb, .225f * dm, gap);

                    int o = (y * size + x) * 3;
                    alb[o] = RTByte(fr); alb[o + 1] = RTByte(fg); alb[o + 2] = RTByte(fb);
                    hgt[y * size + x] = edge * (.55f + .45f * r1) + .04f * spk2;
                }
            return new RTTex { Albedo = alb, Normal = RTNormals(hgt, size, 3.0f), Size = size };
        }


        // Blend the dark granite and light photo-granite generators to match real Indian Railways ballast:
        // predominantly medium grey, with restrained charcoal and pale fractured stones.
        static RTTex RTMakeBalancedBallast(int size)
        {
            var dark = RTMakeDarkBallast(size);
            var light = RTMakePhotoBallast(size);
            if (dark == null || light == null || dark.Albedo == null || light.Albedo == null)
                return dark ?? light;
            var alb = new byte[dark.Albedo.Length];
            const float darkWeight = 0.64f;
            const float lightWeight = 0.36f;
            for (int i = 0; i < alb.Length; i++)
                alb[i] = (byte)Mathf.Clamp(Mathf.RoundToInt(dark.Albedo[i] * darkWeight + light.Albedo[i] * lightWeight), 0, 255);
            // Keep the dark-granite height-derived normal map so individual angular stones retain their relief.
            return new RTTex { Albedo = alb, Normal = dark.Normal, Size = size };
        }

        // Called from NatureInit (during StartGame).
        void RTDarkBallastSchedule()
        {
            rtDarkGroundDone = false; rtDarkTexDone = false; rtDarkTries = 0;
            if (rtDarkBallastJob == null) rtDarkBallastJob = Task.Run(() => RTMakeBalancedBallast(512));
            Callable.From(() => RTDarkBallastRun()).CallDeferred();
        }

        void RTDarkBallastRun()
        {
            try
            {
                if (!GodotObject.IsInstanceValid(this) || !IsInsideTree()) return;
                if (!rtDarkGroundDone && sc != null && sc.Graph != null && rtMudMat != null && rtChipMat != null)
                {
                    rtDarkGroundDone = true;
                    try { RTDarkGround(); } catch (System.Exception ex) { GD.PrintErr("Formation ground v5.121: " + ex.Message); }
                }
                if (!rtDarkTexDone && matGravel != null && rtDarkBallastJob != null && rtDarkBallastJob.Status == TaskStatus.RanToCompletion)
                {
                    rtDarkTexDone = true;
                    try { RTDarkBallastTexture(rtDarkBallastJob.Result); } catch (System.Exception ex) { GD.PrintErr("Light granite ballast texture: " + ex.Message); }
                }
                if ((!rtDarkGroundDone || !rtDarkTexDone) && ++rtDarkTries < 120) GetTree().CreateTimer(.25).Timeout += RTDarkBallastRun;
            }
            catch (System.Exception ex) { GD.PrintErr("Balanced ballast v5.121: " + ex.Message); }
        }

        void RTDarkBallastTexture(RTTex pb)
        {
            if (pb == null) return;
            ulong tTx = Time.GetTicksUsec();
            matGravel.AlbedoTexture = RTTexture(pb.Albedo, pb.Size, false);
            matGravel.NormalEnabled = true;
            matGravel.NormalTexture = RTTexture(pb.Normal, pb.Size, true);
            StartTimerAuto.Acc("dark: ballast texture", tTx);      // v5.181: timer line (only while the start-up timer is running)
        }

        void RTDarkGround()
        {
            // 1) formation under and beside ballast, shoulders, crossovers and station yards: shared mid-tone grey-brown gravel shader
            ulong tDk = Time.GetTicksUsec();
            var oldMud = rtMudMat.GetShaderParameter("mud_tex"); var oldMacro = rtMudMat.GetShaderParameter("macro_tex");
            rtMudMat.Shader = new Shader { Code = RTDarkFormationShader };
            rtMudMat.SetShaderParameter("mud_tex", oldMud); rtMudMat.SetShaderParameter("macro_tex", oldMacro);
            StartTimerAuto.Acc("dark: shader swap", tDk); tDk = Time.GetTicksUsec();      // v5.181: timer line

            // 2) loose stones: restrained medium-grey tint matching the balanced granite ballast bed.
            rtChipMat.AlbedoColor = RTDarkStoneTint;
            foreach (var ch in GetChildren())
            {
                var mmi = ch as MultiMeshInstance3D;
                if (mmi == null || mmi.Multimesh == null) continue;
                var sph = mmi.Multimesh.Mesh as SphereMesh;
                if (sph == null || sph.RadialSegments != 6 || sph.Rings != 3) continue;
                var bm = mmi.MaterialOverride as BaseMaterial3D;
                if (bm == null || !bm.VertexColorUseAsAlbedo) continue;
                Color ac = bm.AlbedoColor;
                if (ac.R > .99f && ac.G > .99f && ac.B > .99f) bm.AlbedoColor = RTDarkStoneTint;
            }
            StartTimerAuto.Acc("dark: stones loop", tDk); tDk = Time.GetTicksUsec();      // v5.181: timer line

            // 3) dark apron along every track around the stations
            try { RTDarkYardApron(); } catch (System.Exception ex) { GD.PrintErr("Station formation apron v5.121: " + ex.Message); }
            StartTimerAuto.Acc("dark: yard apron", tDk);      // v5.181: timer line
        }

        static bool RTYardNear(Dictionary<long, List<Vector2>> cells, Vector3 p, float cell, float reach)
        {
            int cx = Mathf.FloorToInt(p.X / cell), cz = Mathf.FloorToInt(p.Z / cell); float r2 = reach * reach;
            for (int ix = -1; ix <= 1; ix++)
                for (int iz = -1; iz <= 1; iz++)
                {
                    List<Vector2> l; if (!cells.TryGetValue(RTKey(cx + ix, cz + iz), out l)) continue;
                    foreach (var q in l) { float dx = q.X - p.X, dz = q.Y - p.Z; if (dx * dx + dz * dz < r2) return true; }
                }
            return false;
        }

        // A strip 4.6 m either side of every track (crossovers and loop lines included) wherever the track is within 110 m of a station zone.
        // It lies at 2.5 cm: above the ground plane (-3 cm), below the shoulders (3 cm) and the formation strips (5 cm), so nothing flickers.
        void RTDarkYardApron()
        {
            const float cell = 120f, reach = 110f, hw = 4.6f, y = .025f; const int Chunk = 100;
            var cells = new Dictionary<long, List<Vector2>>();
            foreach (var stn in sc.Graph.Stations)
            {
                if (stn == null || stn.Edge == null || stn.Edge.Virtual) continue;
                float z0 = Mathf.Max(0f, stn.Offset - 640f), z1 = Mathf.Min(stn.Edge.Length, stn.Offset + 280f);
                for (float z = z0; z <= z1; z += 30f)
                {
                    Vector3 p = stn.Edge.PosAt(z);
                    long key = RTKey(Mathf.FloorToInt(p.X / cell), Mathf.FloorToInt(p.Z / cell));
                    List<Vector2> l; if (!cells.TryGetValue(key, out l)) { l = new List<Vector2>(); cells[key] = l; }
                    l.Add(new Vector2(p.X, p.Z));
                }
            }
            if (cells.Count == 0) return;
            int quads = 0;
            foreach (var e in sc.Graph.Edges.Values)
            {
                if (e == null || e.Virtual || e.Length < 1f) continue;
                int n = Mathf.Max(1, Mathf.CeilToInt(e.Length / 5f)); float ds = e.Length / n;
                SurfaceTool st = null; int inChunk = 0;
                for (int i = 0; i <= n; i++)
                {
                    bool flush = i == n;
                    if (!flush)
                    {
                        float sa = i * ds, sb = (i + 1) * ds; Vector3 pm = e.PosAt((sa + sb) * .5f);
                        if (RTYardNear(cells, pm, cell, reach))
                        {
                            if (st == null) { st = new SurfaceTool(); st.Begin(Mesh.PrimitiveType.Triangles); inChunk = 0; }
                            Vector3 p0 = e.PosAt(sa), p1 = e.PosAt(sb), r0 = Right(e.DirAt(sa)), r1 = Right(e.DirAt(sb));
                            Vector3 a0 = p0 - r0 * hw, b0 = p0 + r0 * hw, a1 = p1 - r1 * hw, b1 = p1 + r1 * hw;
                            a0.Y = y; b0.Y = y; a1.Y = y; b1.Y = y;
                            st.SetNormal(Vector3.Up); st.AddVertex(a0); st.SetNormal(Vector3.Up); st.AddVertex(b0); st.SetNormal(Vector3.Up); st.AddVertex(b1);
                            st.SetNormal(Vector3.Up); st.AddVertex(a0); st.SetNormal(Vector3.Up); st.AddVertex(b1); st.SetNormal(Vector3.Up); st.AddVertex(a1);
                            quads++;
                            if (++inChunk >= Chunk) flush = true;
                        }
                        else flush = true;
                    }
                    if (flush && st != null)
                    {
                        var mi = new MeshInstance3D { Mesh = st.Commit(), MaterialOverride = rtMudMat, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off };
                        AddChild(mi); Far(mi, 1200f);
                        st = null;
                    }
                }
            }
            GD.Print("Dark yard apron: " + quads + " strips");
        }
    }
}
