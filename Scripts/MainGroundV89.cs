using Godot;

namespace TNBCY
{
    // v5.44 / APK 89: a new, more natural ground for the whole route (Secunderabad to Ghatkesar), replacing the grey photo tile look of v84 to v88.
    //  - Colours of the Hyderabad area: red-brown laterite soil, dusty tan, dry straw grass, and patches of green grass.
    //  - Built from soft noise at three sizes (hundreds of metres, tens of metres, a few metres), each rotated, so no tile pattern repeats and there are no hard-edged blobs.
    //  - Fine grain comes from the existing grass and dirt textures, with less contrast far away so the distance does not shimmer.
    //  - It covers the whole ground evenly, so there is no zone edge any more. The stone formation under the ballast is not touched.
    // Nothing else is replaced: if the ground is not found, or anything fails, the earlier ground simply stays.
    // v5.109: more of the ground is covered by grass, the greens are richer, and a third, finer grain layer gives the lawn a blade-like texture close up.
    // v5.119: the shader can cut a hole in the ground plane (emb_mask / emb_box / emb_on / emb_thr, switched off until MainEmbank.cs sets them) for the lowered ground beside
    //         the embankment at km 3.0 to 3.5. The lowered ground is a separate mesh with the same material; its vertices have UV (-1,-1), so it is never cut.
    public partial class Main
    {
        int groundV89Tries;

        const string GroundShaderV89 = @"
shader_type spatial;
render_mode diffuse_lambert, specular_disabled;
// v89 ground
uniform sampler2D grass_tex : source_color, filter_linear_mipmap_anisotropic, repeat_enable;
uniform sampler2D dirt_tex : source_color, filter_linear_mipmap_anisotropic, repeat_enable;
uniform sampler2D macro_tex : filter_linear_mipmap, repeat_enable;
uniform sampler2D emb_mask : filter_linear, repeat_disable;
uniform vec4 emb_box = vec4(0.0, 0.0, 1.0, 1.0);
uniform float emb_on = 0.0;
uniform float emb_thr = 0.04;
varying vec3 wp;
void vertex() { wp = (MODEL_MATRIX * vec4(VERTEX, 1.0)).xyz; }
vec2 rot(vec2 p, float a) { float c = cos(a); float s = sin(a); return vec2(c * p.x - s * p.y, s * p.x + c * p.y); }
float band(float v, float k, float b) { return smoothstep(0.0, 1.0, clamp((v - 0.5) * k + b, 0.0, 1.0)); }
void fragment() {
    if (emb_on > 0.5 && UV.x > -0.5) {
        vec2 eq = (wp.xz - emb_box.xy) / emb_box.zw;
        if (eq.x > 0.0 && eq.y > 0.0 && eq.x < 1.0 && eq.y < 1.0) {
            if (textureLod(emb_mask, eq, 0.0).r > emb_thr) { discard; }
        }
    }
    vec2 p = wp.xz;
    float fd = smoothstep(50.0, 260.0, length(VERTEX));
    vec3 mA = texture(macro_tex, p * 0.0006).rgb;
    vec3 mB = texture(macro_tex, rot(p, 0.9) * 0.0032).rgb;
    vec3 mC = texture(macro_tex, rot(p, 2.1) * 0.013).rgb;
    float cover = band(mA.r * 0.5 + mB.r * 0.3 + mC.g * 0.2, 3.2, 0.68);
    float greenness = band(mA.g * 0.5 + mB.g * 0.3 + mC.b * 0.2, 2.8, 0.72);
    float lush = band(mA.b * 0.4 + mB.b * 0.35 + mC.r * 0.25, 2.8, 0.5);
    float redness = band(mB.r * 0.4 + mA.g * 0.3 + mC.b * 0.3, 2.8, 0.5);
    float tone = 1.0 + 0.9 * ((mA.g * 0.5 + mB.g * 0.3 + mC.r * 0.2) - 0.5);
    vec3 soilRed = vec3(0.60, 0.39, 0.27);
    vec3 soilTan = vec3(0.70, 0.59, 0.44);
    vec3 straw = vec3(0.66, 0.60, 0.36);
    vec3 greenDry = vec3(0.34, 0.47, 0.18);
    vec3 greenLush = vec3(0.20, 0.38, 0.10);
    vec3 soil = mix(soilTan, soilRed, redness);
    vec3 veg = mix(straw, mix(greenDry, greenLush, lush), greenness);
    vec3 col = mix(soil, veg, cover * 0.92);
    float gl1 = dot(texture(grass_tex, p * 0.13).rgb, vec3(0.3333));
    float gl2 = dot(texture(grass_tex, rot(p, 1.3) * 0.047).rgb, vec3(0.3333));
    float gl3 = dot(texture(grass_tex, rot(p, 2.4) * 0.52).rgb, vec3(0.3333));
    float ga = max(dot(textureLod(grass_tex, vec2(0.5), 9.0).rgb, vec3(0.3333)), 0.03);
    float dl1 = dot(texture(dirt_tex, p * 0.17).rgb, vec3(0.3333));
    float dl2 = dot(texture(dirt_tex, rot(p, 0.6) * 0.05).rgb, vec3(0.3333));
    float da = max(dot(textureLod(dirt_tex, vec2(0.5), 9.0).rgb, vec3(0.3333)), 0.03);
    float gg = clamp((gl1 * 0.4 + gl2 * 0.35 + gl3 * 0.25) / ga, 0.5, 1.6);
    float dg = clamp((dl1 * 0.5 + dl2 * 0.5) / da, 0.55, 1.5);
    float grain = mix(dg, gg, cover);
    col *= tone * mix(1.0, grain, 0.62 * (1.0 - 0.7 * fd));
    ALBEDO = pow(col, vec3(2.2));
    ROUGHNESS = 0.97;
}";

        // Called from NatureInit (during StartGame). Runs after the game build has finished, when BuildPhotoSurroundings has already set the v88 ground.
        void RTGroundV89Schedule()
        {
            groundV89Tries = 0;
            Callable.From(() => RTGroundV89Run()).CallDeferred();
        }

        void RTGroundV89Run()
        {
            try
            {
                MeshInstance3D target = null; ShaderMaterial old = null; bool done = false;
                foreach (var ch in GetChildren())
                {
                    if (ch is MeshInstance3D mi && mi.Mesh is PlaneMesh && mi.MaterialOverride is ShaderMaterial sm && sm.Shader != null)
                    {
                        string code = sm.Shader.Code;
                        if (code.Contains("// v89 ground")) { done = true; continue; }
                        if (code.Contains("grass_tex") && code.Contains("dirt_tex") && code.Contains("macro_tex")) { target = mi; old = sm; break; }
                    }
                }
                if (target == null)
                {
                    if (!done && ++groundV89Tries < 12 && IsInsideTree()) GetTree().CreateTimer(.25).Timeout += RTGroundV89Run;   // ground not there yet: try again shortly
                    return;
                }
                var gm = new ShaderMaterial { Shader = new Shader { Code = GroundShaderV89 } };
                gm.SetShaderParameter("grass_tex", old.GetShaderParameter("grass_tex"));
                gm.SetShaderParameter("dirt_tex", old.GetShaderParameter("dirt_tex"));
                gm.SetShaderParameter("macro_tex", old.GetShaderParameter("macro_tex"));
                target.MaterialOverride = gm;
            }
            catch (System.Exception ex) { GD.PrintErr("Ground v89: " + ex.Message); }
        }
    }
}
