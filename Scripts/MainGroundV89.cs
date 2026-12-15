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
uniform sampler2D base_tex : filter_linear_mipmap_anisotropic, repeat_enable;
// used only by the weather block (MainRealism.cs): puddle and mud shapes are read only when it is wet or muddy
#define mB (wet > 0.35 || mud > 0.0 ? texture(macro_tex, rot(p, 0.9) * 0.0032).rgb : vec3(0.0))
#define mC (wet > 0.35 || mud > 0.0 ? texture(macro_tex, rot(p, 2.1) * 0.013).rgb : vec3(0.0))
uniform sampler2D emb_mask : filter_linear, repeat_disable;
uniform vec4 emb_box = vec4(0.0, 0.0, 1.0, 1.0);
uniform float emb_on = 0.0;
uniform float emb_thr = 0.04;
uniform sampler2D emb_mask2 : filter_linear, repeat_disable;
uniform vec4 emb_box2 = vec4(0.0, 0.0, 1.0, 1.0);
uniform float emb_on2 = 0.0;
varying vec3 wp;
varying flat float ga;
varying flat float da;
void vertex() {
    wp = (MODEL_MATRIX * vec4(VERTEX, 1.0)).xyz;
    ga = max(dot(textureLod(grass_tex, vec2(0.5), 9.0).rgb, vec3(0.3333)), 0.03);
    da = max(dot(textureLod(dirt_tex, vec2(0.5), 9.0).rgb, vec3(0.3333)), 0.03);
}
vec2 rot(vec2 p, float a) { float c = cos(a); float s = sin(a); return vec2(c * p.x - s * p.y, s * p.x + c * p.y); }
float band(float v, float k, float b) { return smoothstep(0.0, 1.0, clamp((v - 0.5) * k + b, 0.0, 1.0)); }
void fragment() {
    if (emb_on > 0.5 && UV.x > -0.5) {
        vec2 eq = (wp.xz - emb_box.xy) / emb_box.zw;
        if (eq.x > 0.0 && eq.y > 0.0 && eq.x < 1.0 && eq.y < 1.0) {
            if (textureLod(emb_mask, eq, 0.0).r > emb_thr) { discard; }
        }
    }
    if (emb_on2 > 0.5 && UV.x > -0.5) {
        vec2 eq2 = (wp.xz - emb_box2.xy) / emb_box2.zw;
        if (eq2.x > 0.0 && eq2.y > 0.0 && eq2.x < 1.0 && eq2.y < 1.0) {
            if (textureLod(emb_mask2, eq2, 0.0).r > emb_thr) { discard; }
        }
    }
    vec2 p = wp.xz;
    float fd = smoothstep(50.0, 260.0, length(VERTEX));
    vec4 base = texture(base_tex, p * 0.0006);   // the large colour patches, made once while loading (GroundBase)
    vec3 col = base.rgb * 1.6;
    float cover = base.a;
    vec3 soilTan = vec3(0.70, 0.59, 0.44);
    vec3 straw = vec3(0.66, 0.60, 0.36);
    float gl1 = dot(texture(grass_tex, p * 0.13).rgb, vec3(0.3333));
    float gl2 = dot(texture(grass_tex, rot(p, 1.3) * 0.047).rgb, vec3(0.3333));
    float gl3 = dot(texture(grass_tex, rot(p, 2.4) * 0.52).rgb, vec3(0.3333));
    float dl1 = dot(texture(dirt_tex, p * 0.17).rgb, vec3(0.3333));
    float dl2 = dot(texture(dirt_tex, rot(p, 0.6) * 0.05).rgb, vec3(0.3333));
    float gg = clamp((gl1 * 0.4 + gl2 * 0.35 + gl3 * 0.25) / ga, 0.5, 1.6);
    float dg = clamp((dl1 * 0.5 + dl2 * 0.5) / da, 0.55, 1.5);
    float grain = mix(dg, gg, cover);
    col *= mix(1.0, grain, 0.62 * (1.0 - 0.7 * fd));
    ALBEDO = pow(col, vec3(2.2));
    ROUGHNESS = 0.97;
}";

        // v5.133: the colour patches that the shader used to work out for every pixel (three noise reads), baked once into one texture.
        // Same colours and patch sizes. The two smaller noise layers are turned and scaled by whole steps, so the texture tiles (every 1.67 km).
        static ImageTexture groundBase; int groundBaseTries;

        static ImageTexture GroundBase()
        {
            if (groundBase != null) return groundBase;
            const int N = 2048, M = 256;
            byte[] src = ProcTex.Macro().GetImage().GetData();          // RGB8, the full size level comes first
            var data = new byte[N * N * 4];
            System.Threading.Tasks.Parallel.For(0, N, y =>
            {
                for (int x = 0; x < N; x++)
                {
                    float u = (x + .5f) / N, v = (y + .5f) / N;
                    Vector3 a = GroundNoise(src, M, u, v), b = GroundNoise(src, M, 3f * u - 4f * v, 4f * u + 3f * v),
                            c = GroundNoise(src, M, -11f * u - 19f * v, 19f * u - 11f * v);
                    float cover = GroundBand(a.X * .5f + b.X * .3f + c.Y * .2f, 3.2f, .68f);
                    float green = GroundBand(a.Y * .5f + b.Y * .3f + c.Z * .2f, 2.8f, .72f);
                    float lush = GroundBand(a.Z * .4f + b.Z * .35f + c.X * .25f, 2.8f, .5f);
                    float red = GroundBand(b.X * .4f + a.Y * .3f + c.Z * .3f, 2.8f, .5f);
                    float tone = 1f + .9f * ((a.Y * .5f + b.Y * .3f + c.X * .2f) - .5f);
                    var soil = new Vector3(.70f, .59f, .44f).Lerp(new Vector3(.60f, .39f, .27f), red);
                    var veg = new Vector3(.66f, .60f, .36f).Lerp(new Vector3(.34f, .47f, .18f).Lerp(new Vector3(.20f, .38f, .10f), lush), green);
                    Vector3 col = soil.Lerp(veg, cover * .92f) * (tone / 1.6f);
                    int i = (y * N + x) * 4;
                    data[i] = GroundByte(col.X); data[i + 1] = GroundByte(col.Y); data[i + 2] = GroundByte(col.Z); data[i + 3] = GroundByte(cover);
                }
            });
            var img = Image.CreateFromData(N, N, false, Image.Format.Rgba8, data);
            img.GenerateMipmaps();
            return groundBase = ImageTexture.CreateFromImage(img);
        }

        static Vector3 GroundNoise(byte[] d, int m, float u, float v)
        {
            float x = u * m - .5f, y = v * m - .5f;
            int xi = Mathf.FloorToInt(x), yi = Mathf.FloorToInt(y); float fx = x - xi, fy = y - yi;
            int x0 = xi & (m - 1), x1 = (xi + 1) & (m - 1), y0 = yi & (m - 1), y1 = (yi + 1) & (m - 1);     // m is a power of two
            return GroundTexel(d, m, x0, y0).Lerp(GroundTexel(d, m, x1, y0), fx).Lerp(GroundTexel(d, m, x0, y1).Lerp(GroundTexel(d, m, x1, y1), fx), fy);
        }
        static Vector3 GroundTexel(byte[] d, int m, int x, int y) { int i = (y * m + x) * 3; return new Vector3(d[i], d[i + 1], d[i + 2]) / 255f; }
        static float GroundBand(float v, float k, float b) { float t = Mathf.Clamp((v - .5f) * k + b, 0f, 1f); return t * t * (3f - 2f * t); }
        static byte GroundByte(float v) { return (byte)Mathf.Clamp(Mathf.RoundToInt(v * 255f), 0, 255); }

        // the weather ground (MainRealism.cs) is a copy of this shader made a moment later: give it the baked texture too
        void GroundBaseForWeather()
        {
            if (!GodotObject.IsInstanceValid(this) || !IsInsideTree()) return;
            if (rzGroundMat != null) { rzGroundMat.SetShaderParameter("base_tex", groundBase); return; }
            if (++groundBaseTries < 1200) GetTree().CreateTimer(.05).Timeout += GroundBaseForWeather;
        }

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
                gm.SetShaderParameter("base_tex", GroundBase());
                target.MaterialOverride = gm;
                groundBaseTries = 0; GroundBaseForWeather();
            }
            catch (System.Exception ex) { GD.PrintErr("Ground v89: " + ex.Message); }
        }
    }
}
