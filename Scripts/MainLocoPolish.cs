using Godot;
using System.Collections.Generic;

namespace TNBCY
{
    // v5.94 locomotive polish.
    //  1. Flicker: the shimmer seen on the loco (roof equipment, vent grilles, body edges) came from thin details casting their own tiny shadows,
    //     a hard single-texel shadow edge that jumps when the camera moves a hair, glossy highlights on sub-pixel panels, and mesh LOD popping.
    //     Fixes: small detail meshes no longer cast shadows, the sun shadow gets a soft edge and bigger biases, paint highlights are calmer,
    //     textures use mipmaps + anisotropic filtering and the loco keeps its detailed mesh longer.
    //  2. Realism: real paint (a thin clear coat), dark glossy glass, dull steel, black rubber, softly glowing lamps.
    //  3. Weathering: a grime layer (brake dust and oil low on the body, rain streaks down the sides, soot on the roof) drawn over the loco
    //     only while it is within 150 m, so far locos stay cheap.
    public partial class Main
    {
        readonly HashSet<Material> locoPolished = new HashSet<Material>();
        ShaderMaterial locoGrimeMat;
        bool sunTuned;

        const string LocoGrimeShader = @"
shader_type spatial;
render_mode blend_mix, depth_draw_never, cull_back, specular_disabled;
varying vec3 wp;
varying vec3 wn;
varying vec3 lp;
void vertex() {
    wp = (MODEL_MATRIX * vec4(VERTEX, 1.0)).xyz;
    wn = normalize((MODEL_MATRIX * vec4(NORMAL, 0.0)).xyz);
    lp = VERTEX;
}
float h21(vec2 p) {
    p = fract(p * vec2(123.34, 456.21));
    p += dot(p, p + 45.32);
    return fract(p.x * p.y);
}
float vnoise(vec2 p) {
    vec2 i = floor(p);
    vec2 f = fract(p);
    f = f * f * (3.0 - 2.0 * f);
    return mix(mix(h21(i), h21(i + vec2(1.0, 0.0)), f.x), mix(h21(i + vec2(0.0, 1.0)), h21(i + vec2(1.0, 1.0)), f.x), f.y);
}
void fragment() {
    float h = wp.y - 0.612;                                   // height above the rail head
    float up = clamp(wn.y, 0.0, 1.0);
    float side = 1.0 - abs(wn.y);
    float u = lp.x * 1.7 + lp.z * 1.7;
    float blotch = vnoise(vec2(u * 0.9 + lp.y * 0.4, lp.y * 0.8 + lp.z * 0.3));
    // brake dust and oil low on the body, heavier under the floor
    float low = smoothstep(2.3, 0.6, h) * (0.45 + 0.55 * blotch) * 0.65;
    // rain streaks running down the sides
    float st = vnoise(vec2(u * 6.0, h * 0.35));
    float streak = smoothstep(0.55, 0.9, st) * side * smoothstep(0.8, 3.9, h) * 0.32;
    // soot on the roof and the tops of the equipment
    float roof = smoothstep(0.5, 1.0, up) * smoothstep(3.0, 3.9, h) * (0.45 + 0.55 * vnoise(lp.xz * 3.1)) * 0.6;
    float a = clamp(low + streak + roof, 0.0, 0.78);
    vec3 dust = vec3(0.30, 0.24, 0.17);
    vec3 soot = vec3(0.04, 0.038, 0.036);
    ALBEDO = mix(dust, soot, clamp(roof * 2.0 + low * 0.6, 0.0, 1.0));
    ROUGHNESS = 1.0;
    ALPHA = a;
}";

        // Soft, stable sun shadow edge (no change to the shadow range or the number of shadow passes, so no extra cost).
        void TuneSunForLoco()
        {
            if (sunTuned || sun == null) return;
            sunTuned = true;
            sun.ShadowBias = .04f;
            sun.ShadowNormalBias = 1.4f;
            sun.ShadowBlur = 1.6f;
        }

        // Walks every mesh of the loco model: small details stop casting shadows, the mesh keeps its detail longer, the materials get a real finish.
        void PolishLocoMaterials(Node n)
        {
            if (n is MeshInstance3D mi && mi.Mesh != null)
            {
                mi.LodBias = 2.5f;
                if (mi.Mesh.GetAabb().GetLongestAxisSize() < .6f) mi.CastShadow = GeometryInstance3D.ShadowCastingSetting.Off;
                int cnt = mi.Mesh.GetSurfaceCount();
                for (int s = 0; s < cnt; s++)
                {
                    var mat = mi.Mesh.SurfaceGetMaterial(s) as BaseMaterial3D;
                    if (mat == null || locoPolished.Contains(mat)) continue;
                    locoPolished.Add(mat);
                    string nm = (mat.ResourceName ?? "").ToLowerInvariant();
                    if (nm.Contains("wheel")) continue;
                    mat.TextureFilter = BaseMaterial3D.TextureFilterEnum.LinearWithMipmapsAnisotropic;
                    bool glass = nm.Contains("glass") || nm.Contains("window") || nm.Contains("windshield") || nm.Contains("visor");
                    bool rubber = nm.Contains("rubber") || nm.Contains("tyre") || nm.Contains("tire") || nm.Contains("hose") || nm.Contains("gasket");
                    bool lamp = nm.Contains("lamp") || nm.Contains("headlight") || nm.Contains("beam");
                    bool metal = nm.Contains("metal") || nm.Contains("steel") || nm.Contains("iron") || nm.Contains("chrome") || nm.Contains("panto") || nm.Contains("bogie") || nm.Contains("under");
                    if (glass)
                    {
                        if (mat.RoughnessTexture == null) mat.Roughness = .06f;
                        if (mat.MetallicTexture == null) mat.Metallic = 0f;
                        mat.MetallicSpecular = .9f;
                        mat.AlbedoColor = mat.AlbedoColor.Darkened(.35f);
                    }
                    else if (rubber)
                    {
                        if (mat.RoughnessTexture == null) mat.Roughness = .92f;
                        if (mat.MetallicTexture == null) mat.Metallic = 0f;
                        mat.MetallicSpecular = .2f;
                    }
                    else if (lamp)
                    {
                        mat.EmissionEnabled = true;
                        mat.Emission = new Color(1f, .95f, .8f);
                        mat.EmissionEnergyMultiplier = .7f;
                    }
                    else if (metal)
                    {
                        if (mat.RoughnessTexture == null) mat.Roughness = .52f;
                        if (mat.MetallicTexture == null) mat.Metallic = .5f;
                        mat.MetallicSpecular = .5f;
                    }
                    else    // body paint: a thin clear coat over a calm, slightly satin base (glossy sub-pixel panels are what sparkle)
                    {
                        if (mat.RoughnessTexture == null) mat.Roughness = Mathf.Max(mat.Roughness, .48f);
                        if (mat.MetallicTexture == null) mat.Metallic = Mathf.Min(mat.Metallic, .15f);
                        mat.MetallicSpecular = .42f;
                        mat.ClearcoatEnabled = true;
                        mat.Clearcoat = .22f;
                        mat.ClearcoatRoughness = .42f;
                    }
                }
            }
            foreach (Node ch in n.GetChildren()) PolishLocoMaterials(ch);
        }

        // Meshes that can take the grime layer: everything except meshes that carry a hidden wheel surface (an overlay covers every surface of a mesh).
        void CollectGrimeTargets(Node n, List<MeshInstance3D> list)
        {
            if (n is MeshInstance3D mi && mi.Mesh != null)
            {
                bool hasWheel = false;
                int cnt = mi.Mesh.GetSurfaceCount();
                for (int s = 0; s < cnt && !hasWheel; s++)
                {
                    var mat = mi.Mesh.SurfaceGetMaterial(s);
                    string nm = mat != null ? (mat.ResourceName ?? "").ToLowerInvariant() : "";
                    if (nm.Contains("wheel")) hasWheel = true;
                }
                if (!hasWheel) list.Add(mi);
            }
            foreach (Node ch in n.GetChildren()) CollectGrimeTargets(ch, list);
        }

        ShaderMaterial LocoGrime()
        {
            if (locoGrimeMat == null) locoGrimeMat = new ShaderMaterial { Shader = new Shader { Code = LocoGrimeShader } };
            return locoGrimeMat;
        }

        void AttachLocoWeathering(Node3D model, Node3D holder)
        {
            if (quality <= 0) return;      // Fast graphics level: no extra layer
            var targets = new List<MeshInstance3D>();
            CollectGrimeTargets(model, targets);
            if (targets.Count == 0) return;
            holder.AddChild(new LocoGrimeLod { Targets = targets, Mat = LocoGrime(), Range = 150f });
        }
    }

    // Puts the grime layer on the loco only while the camera is within Range metres (checked four times a second).
    public partial class LocoGrimeLod : Node3D
    {
        public List<MeshInstance3D> Targets;
        public Material Mat;
        public float Range = 150f;
        int state = -1;
        double acc = 1.0;

        public override void _Process(double delta)
        {
            acc += delta;
            if (acc < .25) return;
            acc = 0;
            if (Targets == null || !IsInsideTree()) return;
            var vp = GetViewport();
            var cam = vp != null ? vp.GetCamera3D() : null;
            if (cam == null) return;
            int want = cam.GlobalPosition.DistanceSquaredTo(GlobalPosition) < Range * Range ? 1 : 0;
            if (want == state) return;
            state = want;
            foreach (var mi in Targets)
                if (GodotObject.IsInstanceValid(mi)) mi.MaterialOverlay = want == 1 ? Mat : null;
        }
    }
}
