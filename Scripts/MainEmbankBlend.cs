using Godot;
using System.Collections.Generic;

namespace TNBCY
{
    // v5.149 / APK 193: the earth slope and the gravel shoulder of the embankment now take their colour from the ground itself.
    // The v5.146 overlay (MainEmbankLook.cs) used its own mud texture and a reddish tint, so it did not mix with the ground around it.
    // This overlay runs the SAME colour work as the ground shader (the baked colour patches, the grass and dirt grain), only a little more soil on the upper slope and gravel on the shoulder,
    // and its outer edges fade out (alpha), so the slope melts into the lowered field and the shoulder into the ground.
    // EmbLook2Tick marks every stretch as done for the old overlay (embXLook), so the old one is never built. Called by BushAuto before EmbExtraTick.
    public partial class Main
    {
        ShaderMaterial el2Mat, el2Src;
        readonly HashSet<EmbPart> el2Done = new HashSet<EmbPart>();
        readonly List<Node> el2Nodes = new List<Node>();
        bool el2Err;

        // vertex colour: r = how far down the slope (0 top, 1 foot), g = 1 on the gravel shoulder, a = fade at the outer edges
        const string El2Shader = @"
shader_type spatial;
render_mode diffuse_lambert, specular_disabled;
uniform sampler2D grass_tex : source_color, filter_linear_mipmap_anisotropic, repeat_enable;
uniform sampler2D dirt_tex : source_color, filter_linear_mipmap_anisotropic, repeat_enable;
uniform sampler2D base_tex : filter_linear_mipmap_anisotropic, repeat_enable;
varying vec3 wp;
varying flat float ga;
varying flat float da;
void vertex() {
    wp = (MODEL_MATRIX * vec4(VERTEX, 1.0)).xyz;
    ga = max(dot(textureLod(grass_tex, vec2(0.5), 9.0).rgb, vec3(0.3333)), 0.03);
    da = max(dot(textureLod(dirt_tex, vec2(0.5), 9.0).rgb, vec3(0.3333)), 0.03);
}
vec2 rot(vec2 p, float a) { float c = cos(a); float s = sin(a); return vec2(c * p.x - s * p.y, s * p.x + c * p.y); }
void fragment() {
    vec2 p = wp.xz;
    float fd = smoothstep(50.0, 260.0, length(VERTEX));
    vec4 base = texture(base_tex, p * 0.0006);
    vec3 col = base.rgb * 1.6;
    float cover = base.a;
    float gl1 = dot(texture(grass_tex, p * 0.13).rgb, vec3(0.3333));
    float gl2 = dot(texture(grass_tex, rot(p, 1.3) * 0.047).rgb, vec3(0.3333));
    float gl3 = dot(texture(grass_tex, rot(p, 2.4) * 0.52).rgb, vec3(0.3333));
    float dl1 = dot(texture(dirt_tex, p * 0.17).rgb, vec3(0.3333));
    float dl2 = dot(texture(dirt_tex, rot(p, 0.6) * 0.05).rgb, vec3(0.3333));
    float gg = clamp((gl1 * 0.4 + gl2 * 0.35 + gl3 * 0.25) / ga, 0.5, 1.6);
    float dg = clamp((dl1 * 0.5 + dl2 * 0.5) / da, 0.55, 1.5);
    float grain = mix(dg, gg, cover);
    col *= mix(1.0, grain, 0.62 * (1.0 - 0.7 * fd));
    float fr = COLOR.r;
    float sh = COLOR.g;
    vec3 soil = vec3(0.68, 0.56, 0.42) * dg;
    col = mix(col, soil, (1.0 - fr) * 0.3);
    col = mix(col, vec3(0.52, 0.47, 0.40) * (0.7 + 0.5 * gl3), sh * 0.75);
    ALBEDO = pow(col, vec3(2.2));
    ROUGHNESS = 0.97;
    ALPHA = COLOR.a;
}";

        internal void EmbLook2Tick()
        {
            if (!embReady || embParts.Count == 0)
            {
                if (el2Nodes.Count != 0 || el2Done.Count != 0)
                {
                    foreach (var n in el2Nodes) if (n != null && GodotObject.IsInstanceValid(n)) n.QueueFree();
                    el2Nodes.Clear(); el2Done.Clear();
                }
                return;
            }
            foreach (var e in embParts) embXLook.Add(e);          // the old overlay is not built
            if (embApplied == null || groundBase == null) return;
            try
            {
                if (el2Mat == null || !ReferenceEquals(el2Src, embApplied))
                {
                    el2Src = embApplied;
                    if (el2Mat == null) el2Mat = new ShaderMaterial { Shader = new Shader { Code = El2Shader } };
                    el2Mat.SetShaderParameter("grass_tex", embApplied.GetShaderParameter("grass_tex"));
                    el2Mat.SetShaderParameter("dirt_tex", embApplied.GetShaderParameter("dirt_tex"));
                    el2Mat.SetShaderParameter("base_tex", groundBase);
                }
                foreach (var e in embParts)
                {
                    if (!el2Done.Add(e)) continue;
                    El2Build(e);
                    return;                  // one stretch per tick
                }
            }
            catch (System.Exception ex) { if (!el2Err) { el2Err = true; GD.PrintErr("Embankment blend: " + ex.Message); } }
        }

        void El2Build(EmbPart e)
        {
            float[] us = { -2.6f, -.6f, 0f, EmbSlope * .5f, EmbSlope, EmbSlope + 1.6f, EmbSlope + 4.5f };
            float[] al = { 0f, 1f, 1f, 1f, 1f, .6f, 0f };
            int m = us.Length; float uFoot = EmbSlope + 1.6f;
            for (int first = 0; first + 1 < e.n; first += 250)
            {
                int last = Mathf.Min(e.n - 1, first + 250), cnt = last - first + 1;
                var st = new SurfaceTool(); st.Begin(Mesh.PrimitiveType.Triangles);
                bool any = false;
                for (int side = 0; side < 2; side++)
                {
                    var pts = new Vector3[cnt * m]; var nor = new Vector3[cnt * m]; var col = new Color[cnt * m]; var ok = new bool[cnt];
                    for (int k = 0; k < cnt; k++)
                    {
                        int i = first + k; float s = e.s0 + i * EmbStep, f = EmbFS(s, e.sa, e.sb);
                        ok[k] = f > .08f;
                        for (int j = 0; j < m; j++)
                        {
                            float u = us[j];
                            float lat = side == 0 ? e.hi[i] + u : e.lo[i] - u;
                            float dep = f * EmbProfile(Mathf.Max(u, 0f));
                            float ddu = u <= 0f ? 0f : f * (EmbProfile(u + .4f) - EmbProfile(Mathf.Max(u - .4f, 0f))) / .8f;
                            Vector3 p = e.pos[i] + e.rgt[i] * lat; p.Y = u <= 0f ? .012f : -.005f - dep;
                            Vector3 nn = (side == 0 ? e.rgt[i] : -e.rgt[i]) * ddu + Vector3.Up;
                            float gv = u <= -.6f ? 1f : (u >= 0f ? 0f : -u / .6f);
                            pts[k * m + j] = p; nor[k * m + j] = nn.Normalized(); col[k * m + j] = new Color(Mathf.Clamp(u / uFoot, 0f, 1f), gv, 0f, al[j]);
                        }
                    }
                    for (int k = 0; k + 1 < cnt; k++)
                    {
                        if (!ok[k] || !ok[k + 1]) continue;
                        for (int j = 0; j + 1 < m; j++)
                        {
                            int a = k * m + j, b = k * m + j + 1, c = (k + 1) * m + j + 1, d = (k + 1) * m + j;
                            EmbXTri(st, pts[a], pts[b], pts[c], nor[a], nor[b], nor[c], col[a], col[b], col[c]);
                            EmbXTri(st, pts[a], pts[c], pts[d], nor[a], nor[c], nor[d], col[a], col[c], col[d]);
                            any = true;
                        }
                    }
                }
                if (!any) continue;
                var mi = new MeshInstance3D { Mesh = st.Commit(), MaterialOverride = el2Mat, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off, VisibilityRangeEnd = 900f };
                AddChild(mi); el2Nodes.Add(mi);
            }
        }
    }
}
