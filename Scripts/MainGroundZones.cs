using Godot;
using System.Collections.Generic;

namespace TNBCY
{
    // v54: greener ground that looks like the real Secunderabad area, extended to Ghatkesar.
    //  - Grass is pulled toward a healthier green (less pale khaki), mud patches are a little smaller.
    //  - Around the Secunderabad and Ghatkesar station yards the ground turns into compacted red-brown soil mixed with grey gravel,
    //    fading back into green grass further out. Same textures and resolution as before, so no quality or speed cost.
    //  - If anything is missing the original ground stays untouched (the whole change is inside try/catch).
    public partial class Main
    {
        bool groundZonesDone;

        const string GroundShaderV54 = @"
shader_type spatial;
render_mode diffuse_lambert, specular_disabled;
uniform sampler2D grass_tex : source_color, filter_linear_mipmap_anisotropic, repeat_enable;
uniform sampler2D dirt_tex : source_color, filter_linear_mipmap_anisotropic, repeat_enable;
uniform sampler2D macro_tex : filter_linear_mipmap, repeat_enable;
uniform vec4 zone_a = vec4(0.0, 0.0, 1.0, 0.0);
uniform vec4 zone_b = vec4(0.0, 0.0, 1.0, 0.0);
varying vec3 wp;
void vertex() { wp = (MODEL_MATRIX * vec4(VERTEX, 1.0)).xyz; }
float zone_w(vec4 z) { float d = distance(wp.xz, z.xy); return (1.0 - smoothstep(z.z * 0.35, z.z, d)) * z.w; }
void fragment() {
    vec2 uv = wp.xz;
    vec3 m1 = texture(macro_tex, uv * 0.0012).rgb;
    vec3 m2 = texture(macro_tex, uv * 0.011).rgb;
    float zn = max(zone_w(zone_a), zone_w(zone_b));
    float mud = smoothstep(0.56, 0.72, m1.r * 0.6 + m2.g * 0.4);
    vec3 g1 = texture(grass_tex, uv * 0.2).rgb;
    vec3 g2 = texture(grass_tex, uv * 0.021).rgb;
    vec3 grass = g1 * (0.55 + 0.9 * g2) * mix(vec3(0.82, 1.0, 0.70), vec3(1.05, 1.08, 0.80), m2.b);
    grass *= vec3(0.86, 1.10, 0.78);
    vec3 dirt = texture(dirt_tex, uv * 0.22).rgb * (0.6 + 0.8 * m2.r);
    vec3 base = mix(grass, dirt, mud);
    vec3 soil = dirt * vec3(1.25, 0.95, 0.78);
    vec3 gravel = vec3(0.46, 0.44, 0.40) * (0.75 + 0.5 * m2.b) * (0.85 + 0.3 * g1.g);
    vec3 yard = mix(soil, gravel, smoothstep(0.35, 0.65, m2.g));
    ALBEDO = mix(base, yard, zn * 0.8);
    ROUGHNESS = 0.96;
}";

        // Called once from NatureInit (after BuildTrack has made the ground plane). Swaps the ground shader and passes the two yard zones.
        void RTGroundZones()
        {
            if (groundZonesDone) return;
            ShaderMaterial gm = null;
            foreach (var ch in GetChildren())
                if (ch is MeshInstance3D mi && mi.Mesh is PlaneMesh && mi.MaterialOverride is ShaderMaterial sm && sm.Shader != null && sm.Shader.Code == GroundShader) { gm = sm; break; }
            if (gm == null) return;

            Vector4 za = new Vector4(0f, 0f, 1f, 0f), zb = new Vector4(0f, 0f, 1f, 0f); bool haveA = false, haveB = false;
            foreach (var st in sc.Graph.Stations)
            {
                bool sec = st.Name.StartsWith("Sec"), gat = st.Name.StartsWith("Ghat");
                if (!sec && !gat) continue;
                if ((sec && haveA) || (gat && haveB)) continue;
                var e = st.Edge; float s = Mathf.Clamp(st.Offset - 300f, 0f, e.Length); Vector3 p = e.PosAt(s);   // middle of the 620 m platform
                if (sec) { za = new Vector4(p.X, p.Z, 520f, 1f); haveA = true; } else { zb = new Vector4(p.X, p.Z, 420f, 1f); haveB = true; }
            }

            var gt = gm.GetShaderParameter("grass_tex"); var dt = gm.GetShaderParameter("dirt_tex"); var mt = gm.GetShaderParameter("macro_tex");
            gm.Shader = new Shader { Code = GroundShaderV54 };
            gm.SetShaderParameter("grass_tex", gt); gm.SetShaderParameter("dirt_tex", dt); gm.SetShaderParameter("macro_tex", mt);
            gm.SetShaderParameter("zone_a", za); gm.SetShaderParameter("zone_b", zb);
            groundZonesDone = true;
        }
    }
}
