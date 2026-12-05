using Godot;
using System.Collections.Generic;
using System.Threading.Tasks;

namespace TNBCY
{
    // v5.96 HD locomotive finish (all locos, present and future).
    //  * Every loco material from Assets/Locos is drawn with one PBR shader (LocoHDShader): fine metal-grain normal detail, roughness variation,
    //    seam/crevice ambient occlusion, dirt in the crevices and low on the body, clear coat on paint. Detail is triplanar in the model's own space,
    //    so it needs no UV layout and works on any .glb. It fades out beyond about 35-120 m (no extra cost for far locos).
    //  * Models that carry real textures (WAP-7) keep their textures and get the fine detail on top.
    //  * Models with NO textures (WAP-4 LGD: every material is plain white in the file) get a painted livery (body colour, stripe, roof, black skirt)
    //    plus sheet-metal panel seams and rivets. Colours come from Data/loco_paint.json (one entry per loco id), so a new loco or a new colour
    //    variant needs no code change.
    //  * All textures are made in code (no image files). Everything runs inside try/catch: a fault leaves the loco with its old materials.
    public class LocoPaint
    {
        public string id { get; set; } = "";
        public string body { get; set; } = "2f7d3a";
        public string stripe { get; set; } = "e2b617";
        public string roof { get; set; } = "e6e6e1";
        public float stripeY0 { get; set; } = 1.5f;
        public float stripeY1 { get; set; } = 1.72f;
        public float roofY { get; set; } = 3.75f;
    }

    public class LocoPaintList
    {
        public List<LocoPaint> paints { get; set; } = new List<LocoPaint>();
    }

    // Seamlessly tiling detail maps made in code (generated on worker threads, turned into textures on the main thread).
    public static class LocoTex
    {
        const int SM = 256, SP = 512;      // micro detail map (0.25 m per tile) and panel map (2 m per tile)
        static readonly object lk = new object();
        static Task<byte[]> micN, micD, panN, panD;
        static ImageTexture tMicN, tMicD, tPanN, tPanD;

        static float Hh(int x, int y, int seed)
        {
            unchecked
            {
                uint h = (uint)(x * 374761393 + y * 668265263 + seed * 1442695041);
                h = (h ^ (h >> 13)) * 1274126177u; h ^= h >> 16;
                return (h & 0xFFFFFF) / 16777215f;
            }
        }
        static int Wr(int v, int p) { v %= p; return v < 0 ? v + p : v; }

        static float Vn2(float x, float y, int px, int py, int seed)
        {
            int xi = Mathf.FloorToInt(x), yi = Mathf.FloorToInt(y);
            float fx = x - xi, fy = y - yi; fx = fx * fx * (3f - 2f * fx); fy = fy * fy * (3f - 2f * fy);
            int x0 = Wr(xi, px), x1 = Wr(xi + 1, px), y0 = Wr(yi, py), y1 = Wr(yi + 1, py);
            float a = Hh(x0, y0, seed), b = Hh(x1, y0, seed), c = Hh(x0, y1, seed), d = Hh(x1, y1, seed);
            return Mathf.Lerp(Mathf.Lerp(a, b, fx), Mathf.Lerp(c, d, fx), fy);
        }

        static float Fb(float u, float v, int bp, int oct, int seed)
        {
            float sum = 0f, amp = .5f, norm = 0f; int p = bp;
            for (int o = 0; o < oct; o++) { sum += amp * Vn2(u * p, v * p, p, p, seed + o * 17); norm += amp; amp *= .5f; p *= 2; }
            return sum / norm;
        }

        // ---- micro detail: fine metal grain, orange peel, faint wear (no seams)
        static float MicroH(int x, int y)
        {
            float u = x / (float)SM, v = y / (float)SM;
            return .55f * Fb(u, v, 8, 4, 5) + .30f * Fb(u, v, 32, 3, 9) + .15f * Hh(x, y, 3);
        }

        static Color MicroD(int x, int y)
        {
            float u = x / (float)SM, v = y / (float)SM;
            float rough = Mathf.Clamp(.5f + (Fb(u, v, 16, 3, 51) - .5f) * .9f, 0f, 1f);
            float ao = 1f - .25f * Fb(u, v, 32, 3, 53);
            float dirt = Fb(u, v, 4, 4, 57);
            return new Color(rough, ao, dirt);
        }

        // ---- panel detail: sheet-metal seams every 0.5 m (across) and 1 m (down), rivet rows beside every seam
        static float Groove(float d, float w) { return 1f - Mathf.SmoothStep(w * .3f, w, Mathf.Abs(d)); }

        static void PanelParts(float u, float v, out float g, out float rivet)
        {
            float du = (u * 4f - Mathf.Round(u * 4f)) / 4f;
            float dv = (v * 2f - Mathf.Round(v * 2f)) / 2f;
            g = Mathf.Max(Groove(du, .010f), Groove(dv, .010f));
            float rx = Mathf.Abs(Mathf.Abs(du) - .016f), ry = (v * 36f - Mathf.Round(v * 36f)) / 36f;
            float rv = 1f - Mathf.SmoothStep(.002f, .0055f, Mathf.Sqrt(rx * rx + ry * ry));
            float hy = Mathf.Abs(Mathf.Abs(dv) - .016f), hx = (u * 36f - Mathf.Round(u * 36f)) / 36f;
            float rh = 1f - Mathf.SmoothStep(.002f, .0055f, Mathf.Sqrt(hy * hy + hx * hx));
            rivet = Mathf.Max(rv, rh);
        }

        static float PanelH(int x, int y)
        {
            float u = x / (float)SP, v = y / (float)SP, g, r;
            PanelParts(u, v, out g, out r);
            return .6f - g * .6f + r * .35f + .05f * Fb(u, v, 32, 2, 11);
        }

        static Color PanelD(int x, int y)
        {
            float u = x / (float)SP, v = y / (float)SP, g, r;
            PanelParts(u, v, out g, out r);
            float rough = Mathf.Clamp(.5f + (Fb(u, v, 6, 4, 31) - .5f) * .9f + g * .25f, 0f, 1f);
            float ao = Mathf.Clamp(1f - g * .85f - r * .12f, 0f, 1f);
            float streak = Vn2(u * 40f, v * 2f, 40, 2, 43);
            float dirt = Mathf.Clamp(.45f * Fb(u, v, 3, 5, 41) + .30f * streak + .7f * g, 0f, 1f);
            return new Color(rough, ao, dirt);
        }

        // ---- encoding
        static byte B(float f) { return (byte)Mathf.Clamp(Mathf.RoundToInt(f * 255f), 0, 255); }

        static byte[] DataBytes(int size, System.Func<int, int, Color> f)
        {
            var d = new byte[size * size * 3];
            for (int y = 0; y < size; y++)
                for (int x = 0; x < size; x++)
                {
                    Color c = f(x, y); int i = (y * size + x) * 3;
                    d[i] = B(c.R); d[i + 1] = B(c.G); d[i + 2] = B(c.B);
                }
            return d;
        }

        // Tangent-space normal map (green up) from a tiling height field.
        static byte[] NormalBytes(int size, System.Func<int, int, float> hf, float strength)
        {
            var h = new float[size * size];
            for (int y = 0; y < size; y++) for (int x = 0; x < size; x++) h[y * size + x] = hf(x, y);
            var d = new byte[size * size * 3];
            for (int y = 0; y < size; y++)
                for (int x = 0; x < size; x++)
                {
                    float hl = h[y * size + Wr(x - 1, size)], hr = h[y * size + Wr(x + 1, size)];
                    float hu = h[Wr(y - 1, size) * size + x], hd = h[Wr(y + 1, size) * size + x];
                    float dx = (hr - hl) * .5f * strength, dy = (hd - hu) * .5f * strength;
                    float il = 1f / Mathf.Sqrt(dx * dx + dy * dy + 1f);
                    int i = (y * size + x) * 3;
                    d[i] = B((-dx * il) * .5f + .5f); d[i + 1] = B((dy * il) * .5f + .5f); d[i + 2] = B(il * .5f + .5f);
                }
            return d;
        }

        public static void Prefetch()
        {
            lock (lk)
            {
                if (micN != null) return;
                micN = Task.Run(() => NormalBytes(SM, MicroH, 2f));
                micD = Task.Run(() => DataBytes(SM, MicroD));
                panN = Task.Run(() => NormalBytes(SP, PanelH, 1.4f));
                panD = Task.Run(() => DataBytes(SP, PanelD));
            }
        }

        static ImageTexture Make(Task<byte[]> t, int size)
        {
            var img = Image.CreateFromData(size, size, false, Image.Format.Rgb8, t.Result);
            img.GenerateMipmaps();
            return ImageTexture.CreateFromImage(img);
        }

        public static ImageTexture MicroN() { Prefetch(); if (tMicN == null) tMicN = Make(micN, SM); return tMicN; }
        public static ImageTexture MicroDat() { Prefetch(); if (tMicD == null) tMicD = Make(micD, SM); return tMicD; }
        public static ImageTexture PanelN() { Prefetch(); if (tPanN == null) tPanN = Make(panN, SP); return tPanN; }
        public static ImageTexture PanelDat() { Prefetch(); if (tPanD == null) tPanD = Make(panD, SP); return tPanD; }
    }

    public partial class Main
    {
        const string LocoHDShader = @"
shader_type spatial;
render_mode cull_disabled;

uniform sampler2D tex_albedo : source_color, filter_linear_mipmap_anisotropic, repeat_enable;
uniform sampler2D tex_n : filter_linear_mipmap, repeat_enable;
uniform sampler2D tex_d : filter_linear_mipmap, repeat_enable;
uniform bool use_tex = false;
uniform vec4 base_col : source_color = vec4(1.0, 1.0, 1.0, 1.0);
uniform vec4 col_body : source_color = vec4(0.18, 0.49, 0.23, 1.0);
uniform vec4 col_stripe : source_color = vec4(0.89, 0.71, 0.09, 1.0);
uniform vec4 col_roof : source_color = vec4(0.90, 0.90, 0.88, 1.0);
uniform float livery = 0.0;
uniform float stripe_y0 = 1.5;
uniform float stripe_y1 = 1.72;
uniform float roof_y = 3.75;
uniform float tile_m = 0.25;
uniform float n_str = 0.6;
uniform float rough_base = 0.5;
uniform float metal_base = 0.0;
uniform float spec_v = 0.5;
uniform float coat = 0.0;
uniform float seam_ao = 0.1;
uniform float dirt_amt = 0.3;

varying vec3 lp;
varying vec3 ln;
varying vec3 ax;
varying vec3 ay;
varying vec3 az;

void vertex() {
    lp = VERTEX;
    ln = NORMAL;
    ax = normalize((MODELVIEW_MATRIX * vec4(1.0, 0.0, 0.0, 0.0)).xyz);
    ay = normalize((MODELVIEW_MATRIX * vec4(0.0, 1.0, 0.0, 0.0)).xyz);
    az = normalize((MODELVIEW_MATRIX * vec4(0.0, 0.0, 1.0, 0.0)).xyz);
}

vec3 tri_n(vec3 p, vec3 N, vec3 bl) {
    vec3 tx = texture(tex_n, p.zy).xyz * 2.0 - 1.0;
    vec3 ty = texture(tex_n, p.xz).xyz * 2.0 - 1.0;
    vec3 tz = texture(tex_n, p.xy).xyz * 2.0 - 1.0;
    tx = vec3(tx.xy + N.zy, abs(tx.z) * N.x);
    ty = vec3(ty.xy + N.xz, abs(ty.z) * N.y);
    tz = vec3(tz.xy + N.xy, abs(tz.z) * N.z);
    return normalize(tx.zyx * bl.x + ty.xzy * bl.y + tz.xyz * bl.z);
}

vec3 tri_d(vec3 p, vec3 bl) {
    return texture(tex_d, p.zy).rgb * bl.x + texture(tex_d, p.xz).rgb * bl.y + texture(tex_d, p.xy).rgb * bl.z;
}

void fragment() {
    vec3 N = normalize(ln);
    vec3 bl = pow(abs(N), vec3(6.0));
    bl = bl / (bl.x + bl.y + bl.z + 0.0001);
    vec3 p = lp / tile_m;
    float fade = 1.0 - smoothstep(35.0, 120.0, -VERTEX.z);
    vec4 a = base_col;
    if (use_tex) {
        a = a * texture(tex_albedo, UV);
    }
    float h = lp.y;
    vec3 Nn = N;
    vec3 d = vec3(0.5, 1.0, 0.0);
    if (fade > 0.002) {
        Nn = normalize(mix(N, tri_n(p, N, bl), clamp(n_str * fade, 0.0, 1.0)));
        d = tri_d(p, bl);
    }
    if (livery > 0.5) {
        vec3 c = col_body.rgb;
        float s = smoothstep(stripe_y0 - 0.015, stripe_y0 + 0.015, h) * (1.0 - smoothstep(stripe_y1 - 0.015, stripe_y1 + 0.015, h));
        c = mix(c, col_stripe.rgb, s * (1.0 - abs(N.y)));
        float r = smoothstep(roof_y - 0.05, roof_y + 0.05, h) * smoothstep(0.3, 0.8, N.y);
        c = mix(c, col_roof.rgb, r);
        float sk = 1.0 - smoothstep(1.0, 1.25, h);
        c = mix(c, vec3(0.04, 0.04, 0.045), sk);
        a.rgb = c;
    }
    float seam = d.g;
    float low = 1.0 - smoothstep(0.7, 2.6, h);
    float dm = clamp(dirt_amt * (0.35 * d.b + 0.65 * low * d.b + (1.0 - seam) * 0.8), 0.0, 0.85) * fade;
    vec3 dcol = vec3(0.16, 0.13, 0.10);
    vec3 alb = mix(a.rgb * (1.0 - fade * 0.08 + fade * 0.16 * d.r), dcol, dm);
    float rough = clamp(rough_base + (d.r - 0.5) * 0.35 * fade + dm * 0.4, 0.04, 1.0);
    float ao = mix(1.0, seam, clamp(seam_ao * fade, 0.0, 1.0));
    if (!FRONT_FACING) {
        Nn = -Nn;
    }
    ALBEDO = alb;
    METALLIC = metal_base * (1.0 - dm * 0.6);
    ROUGHNESS = rough;
    SPECULAR = spec_v;
    AO = ao;
    AO_LIGHT_AFFECT = 0.55;
    CLEARCOAT = coat * (1.0 - dm);
    CLEARCOAT_ROUGHNESS = 0.3;
    NORMAL = normalize(ax * Nn.x + ay * Nn.y + az * Nn.z);
}";

        Shader locoHdShader;
        readonly Dictionary<string, ShaderMaterial> locoHd = new Dictionary<string, ShaderMaterial>();
        readonly Dictionary<string, LocoPaint> locoPaints = new Dictionary<string, LocoPaint>();
        bool locoPaintLoaded;

        void LoadLocoPaints()
        {
            if (locoPaintLoaded) return;
            locoPaintLoaded = true;
            try
            {
                var lst = LoadJson<LocoPaintList>("res://Data/loco_paint.json");
                if (lst != null && lst.paints != null)
                    foreach (var p in lst.paints)
                        if (p != null && !string.IsNullOrEmpty(p.id) && !locoPaints.ContainsKey(p.id)) locoPaints[p.id] = p;
            }
            catch (System.Exception ex) { GD.PrintErr("loco_paint.json: " + ex.Message); }
        }

        static Color HexCol(string s, Color def)
        {
            try
            {
                if (string.IsNullOrEmpty(s)) return def;
                s = s.TrimStart('#');
                if (s.Length != 6) return def;
                int v = System.Convert.ToInt32(s, 16);
                return new Color(((v >> 16) & 255) / 255f, ((v >> 8) & 255) / 255f, (v & 255) / 255f);
            }
            catch { return def; }
        }

        // Called for every loco model after the old polish. Fast graphics level keeps the plain materials.
        void ApplyLocoHD(Node root, LocoSpec ls)
        {
            if (quality <= 0 || root == null || ls == null) return;
            LoadLocoPaints();
            LocoPaint paint;
            if (!locoPaints.TryGetValue(ls.id, out paint)) paint = new LocoPaint();
            LocoTex.Prefetch();
            HdWalk(root, paint, ls.id);
        }

        void HdWalk(Node n, LocoPaint paint, string locoId)
        {
            if (n is MeshInstance3D mi && mi.Mesh != null)
            {
                int cnt = mi.Mesh.GetSurfaceCount();
                for (int s = 0; s < cnt; s++)
                {
                    try
                    {
                        if (mi.GetSurfaceOverrideMaterial(s) != null) continue;       // hidden wheel surface
                        var src = mi.Mesh.SurfaceGetMaterial(s) as BaseMaterial3D;
                        if (src == null) continue;
                        string key = src.GetInstanceId() + "|" + locoId + "|" + s;
                        ShaderMaterial sm;
                        if (!locoHd.TryGetValue(key, out sm))
                        {
                            sm = BuildHdMaterial(src, mi.Mesh, s, paint);
                            locoHd[key] = sm;      // null = this surface keeps its own material
                        }
                        if (sm != null) mi.SetSurfaceOverrideMaterial(s, sm);
                    }
                    catch (System.Exception ex) { GD.PrintErr("loco hd: " + ex.Message); }
                }
            }
            foreach (Node ch in n.GetChildren()) HdWalk(ch, paint, locoId);
        }

        // Size of one surface (model space) and its triangle count; false when it cannot be read.
        static bool HdSurfaceBounds(Mesh mesh, int s, out Aabb box, out int tris)
        {
            box = new Aabb(); tris = 0;
            var am = mesh as ArrayMesh;
            if (am == null) return false;
            var a = mesh.SurfaceGetArrays(s);
            var vv = a[(int)Mesh.ArrayType.Vertex];
            if (vv.VariantType == Variant.Type.Nil) return false;
            var v = vv.AsVector3Array();
            if (v.Length == 0) return false;
            Vector3 mn = v[0], mx = v[0];
            for (int i = 1; i < v.Length; i++) { mn = mn.Min(v[i]); mx = mx.Max(v[i]); }
            box = new Aabb(mn, mx - mn);
            var iv = a[(int)Mesh.ArrayType.Index];
            tris = iv.VariantType != Variant.Type.Nil ? iv.AsInt32Array().Length / 3 : v.Length / 3;
            return true;
        }

        // One shader material for one loco surface; null when the surface should keep its own material (glass, lamps, interior, wheels, see-through parts).
        ShaderMaterial BuildHdMaterial(BaseMaterial3D src, Mesh mesh, int s, LocoPaint paint)
        {
            string nm = (src.ResourceName ?? "").ToLowerInvariant();
            if (nm.Contains("wheel") || nm.Contains("interior") || nm.Contains("glass") || nm.Contains("window") || nm.Contains("windshield") || nm.Contains("visor")
                || nm.Contains("lamp") || nm.Contains("light") || nm.Contains("beam") || nm.Contains("louver") || nm.Contains("louvre") || nm.Contains("grill")) return null;
            if (src.Transparency != BaseMaterial3D.TransparencyEnum.Disabled || src.EmissionEnabled || src.NormalEnabled || src.Uv1Triplanar) return null;
            if (locoHdShader == null) locoHdShader = new Shader { Code = LocoHDShader };
            var sm = new ShaderMaterial { Shader = locoHdShader };

            if (src.AlbedoTexture != null)
            {
                // textured model (WAP-7): keep the real textures, add fine detail on top
                sm.SetShaderParameter("use_tex", true);
                sm.SetShaderParameter("tex_albedo", src.AlbedoTexture);
                sm.SetShaderParameter("base_col", src.AlbedoColor);
                sm.SetShaderParameter("tex_n", LocoTex.MicroN());
                sm.SetShaderParameter("tex_d", LocoTex.MicroDat());
                sm.SetShaderParameter("tile_m", .25f);
                sm.SetShaderParameter("n_str", .6f);
                sm.SetShaderParameter("rough_base", src.Roughness);
                sm.SetShaderParameter("metal_base", src.Metallic);
                sm.SetShaderParameter("spec_v", src.MetallicSpecular);
                sm.SetShaderParameter("coat", src.ClearcoatEnabled ? src.Clearcoat : 0f);
                sm.SetShaderParameter("seam_ao", .1f);
                sm.SetShaderParameter("dirt_amt", .3f);
                return sm;
            }

            // untextured model (WAP-4 LGD): paint it by the part it is
            Aabb box; int tris;
            if (!HdSurfaceBounds(mesh, s, out box, out tris)) return null;
            float h = box.Size.Y, len = box.Size.Z, wid = box.Size.X, y0 = box.Position.Y, y1 = y0 + h;
            sm.SetShaderParameter("tex_n", LocoTex.PanelN());
            sm.SetShaderParameter("tex_d", LocoTex.PanelDat());
            sm.SetShaderParameter("tile_m", 2f);
            sm.SetShaderParameter("stripe_y0", paint.stripeY0);
            sm.SetShaderParameter("stripe_y1", paint.stripeY1);
            sm.SetShaderParameter("roof_y", paint.roofY);
            sm.SetShaderParameter("col_body", HexCol(paint.body, new Color(.18f, .49f, .23f)));
            sm.SetShaderParameter("col_stripe", HexCol(paint.stripe, new Color(.89f, .71f, .09f)));
            sm.SetShaderParameter("col_roof", HexCol(paint.roof, new Color(.9f, .9f, .88f)));
            if (tris <= 70 && wid > 1.4f && h > .3f)            // thin full-width pieces: windows
            {
                sm.SetShaderParameter("base_col", new Color(.015f, .03f, .04f));
                sm.SetShaderParameter("n_str", 0f);
                sm.SetShaderParameter("rough_base", .03f);
                sm.SetShaderParameter("metal_base", 0f);
                sm.SetShaderParameter("spec_v", 1f);
                sm.SetShaderParameter("seam_ao", 0f);
                sm.SetShaderParameter("dirt_amt", .1f);
            }
            else if (y1 <= 1.35f)                              // bogies, frames, equipment under the floor: black iron
            {
                sm.SetShaderParameter("base_col", new Color(.05f, .05f, .055f));
                sm.SetShaderParameter("n_str", .6f);
                sm.SetShaderParameter("rough_base", .75f);
                sm.SetShaderParameter("metal_base", .35f);
                sm.SetShaderParameter("spec_v", .4f);
                sm.SetShaderParameter("seam_ao", .6f);
                sm.SetShaderParameter("dirt_amt", .8f);
            }
            else if (len > 12f && h > 2f)                      // the body shell: painted livery
            {
                sm.SetShaderParameter("livery", 1f);
                sm.SetShaderParameter("n_str", 1f);
                sm.SetShaderParameter("rough_base", .38f);
                sm.SetShaderParameter("metal_base", 0f);
                sm.SetShaderParameter("spec_v", .5f);
                sm.SetShaderParameter("coat", .45f);
                sm.SetShaderParameter("seam_ao", .7f);
                sm.SetShaderParameter("dirt_amt", .6f);
            }
            else if (y0 >= 2.5f)                               // roof equipment
            {
                sm.SetShaderParameter("base_col", HexCol(paint.roof, new Color(.9f, .9f, .88f)));
                sm.SetShaderParameter("n_str", .8f);
                sm.SetShaderParameter("rough_base", .6f);
                sm.SetShaderParameter("metal_base", .1f);
                sm.SetShaderParameter("spec_v", .45f);
                sm.SetShaderParameter("seam_ao", .5f);
                sm.SetShaderParameter("dirt_amt", .6f);
            }
            else                                               // everything else: dull grey steel
            {
                sm.SetShaderParameter("base_col", new Color(.2f, .2f, .21f));
                sm.SetShaderParameter("n_str", .6f);
                sm.SetShaderParameter("rough_base", .5f);
                sm.SetShaderParameter("metal_base", .6f);
                sm.SetShaderParameter("spec_v", .5f);
                sm.SetShaderParameter("seam_ao", .5f);
                sm.SetShaderParameter("dirt_amt", .5f);
            }
            return sm;
        }
    }
}
