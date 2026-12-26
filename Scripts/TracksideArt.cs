using Godot;
using System.Collections.Generic;

namespace TNBCY
{
    // v5.143: everything the trackside scenery is made of, built in code (no model or picture files).
    // All painted, concrete, glass, wood and steel parts of a mesh are joined into ONE surface (one draw call): colour, dirt, paint flag,
    // roughness and metal are stored in every vertex (COLOR, UV, UV2) instead of in a separate material per colour. The look is the same.
    // Mat(name) still gives a complete material of its own, for code that puts it on a mesh directly.
    static class TsbArt
    {
        static readonly Dictionary<string, Material> mats = new Dictionary<string, Material>();
        static readonly Dictionary<Material, Look> looks = new Dictionary<Material, Look>();
        static Texture2D grime, leafTex, frondTex;
        static Shader wallShader;
        static Material joined;

        struct Look { public Color C; public float Rough, Metal, Dirt, Paint; }

        // wall paint: mottled, faded plaster with rain streaks and a damp, dusty foot
        // per_vertex = 1: the colour and finish come from the vertices (joined surface), else from the uniforms
        const string WallCode = @"shader_type spatial;
uniform vec3 base : source_color; uniform float rough = 0.9; uniform float metal = 0.0; uniform float dirt = 0.0; uniform float paint = 0.0;
uniform float per_vertex = 0.0;
uniform sampler2D grime : repeat_enable, filter_linear_mipmap_anisotropic;
varying vec3 lp; varying vec3 ln; varying vec3 wp; varying vec4 tint; varying vec3 vc; varying vec2 dp; varying vec2 rm;
void vertex() { lp = VERTEX; ln = NORMAL; wp = (MODEL_MATRIX * vec4(VERTEX, 1.0)).xyz; tint = INSTANCE_CUSTOM; vc = COLOR.rgb; dp = UV; rm = UV2; }
void fragment() {
    vec3 col = base; float dt = dirt; float pt = paint; float ro = rough; float me = metal;
    if (per_vertex > 0.5) {
        col = mix(pow((vc + vec3(0.055)) / 1.055, vec3(2.4)), vc / 12.92, step(vc, vec3(0.04045)));
        dt = dp.x; pt = dp.y; ro = rm.x; me = rm.y;
    }
    bool flat_top = abs(ln.y) > 0.6;
    vec2 uv = flat_top ? wp.xz : vec2(wp.x + wp.z, wp.y);
    vec3 c = mix(col, tint.rgb, pt * step(0.5, tint.a));
    c *= 0.82 + 0.38 * texture(grime, uv * 0.11).r;
    c *= 0.90 + 0.20 * texture(grime, uv * 0.9).b;
    if (!flat_top) {
        float s = smoothstep(0.64, 0.95, texture(grime, vec2(uv.x * 0.3, uv.y * 0.03)).g);
        c = mix(c, c * vec3(0.72, 0.69, 0.63), s * dt);
        float foot = 1.0 - smoothstep(0.1, 0.7 + texture(grime, uv * 0.37).r, lp.y);
        c = mix(c, vec3(0.16, 0.11, 0.07), foot * dt * 0.75);
    }
    ALBEDO = c; ROUGHNESS = ro; METALLIC = me;
}";

        static Texture2D Noise(FastNoiseLite n, int size)
        {
            var img = n.GetSeamlessImage(size, size); img.Convert(Image.Format.Rgb8);
            return ImageTexture.CreateFromImage(img);
        }
        static Texture2D Grime()
        {
            if (grime != null) return grime;
            const int S = 256;
            var a = new FastNoiseLite { Seed = 3, Frequency = .018f, FractalOctaves = 4 }.GetSeamlessImage(S, S);
            var b = new FastNoiseLite { Seed = 17, Frequency = .045f, FractalOctaves = 3 }.GetSeamlessImage(S, S);
            var c = new FastNoiseLite { Seed = 29, Frequency = .22f, FractalOctaves = 3 }.GetSeamlessImage(S, S);
            var o = Image.CreateEmpty(S, S, false, Image.Format.Rgb8);
            for (int y = 0; y < S; y++)
                for (int x = 0; x < S; x++) o.SetPixel(x, y, new Color(a.GetPixel(x, y).R, b.GetPixel(x, y).R, c.GetPixel(x, y).R));
            o.GenerateMipmaps();
            return grime = ImageTexture.CreateFromImage(o);
        }

        static ShaderMaterial Wall()
        {
            var sm = new ShaderMaterial { Shader = wallShader ?? (wallShader = new Shader { Code = WallCode }) };
            sm.SetShaderParameter("grime", Grime());
            return sm;
        }

        // the one material of all joined surfaces
        static Material Joined()
        {
            if (joined != null) return joined;
            var sm = Wall(); sm.SetShaderParameter("per_vertex", 1f);
            return joined = sm;
        }

        // a material by the name used in the building models; paint = takes the colour of each building.
        // Joined meshes store its colour and finish in their vertices instead (see Merge).
        public static Material Mat(string name, bool paint = false)
        {
            string key = name + (paint ? "*" : "");
            Material m; if (mats.TryGetValue(key, out m)) return m;
            Color c; float rough = .92f, metal = 0f, dirt = .5f;
            switch (name)
            {
                case "cream": c = new Color(.84f, .77f, .62f); dirt = .9f; break;
                case "peach": c = new Color(.80f, .61f, .50f); dirt = .9f; break;
                case "yellow": c = new Color(.70f, .57f, .33f); dirt = .9f; break;
                case "blue": c = new Color(.45f, .57f, .60f); dirt = .9f; break;
                case "dirtywhite": case "painted white": c = new Color(.76f, .74f, .68f); dirt = .8f; break;
                case "red": c = new Color(.47f, .23f, .17f); break;
                case "concrete": c = new Color(.49f, .47f, .43f); dirt = .8f; break;
                case "aged concrete roof": c = new Color(.43f, .41f, .37f); break;
                case "deep window recess": c = new Color(.09f, .08f, .07f); dirt = .1f; break;
                case "smoky window glass": c = new Color(.13f, .18f, .21f); rough = .12f; metal = .35f; dirt = 0f; break;
                case "sun faded trim": c = new Color(.69f, .65f, .56f); break;
                case "rusted steel": c = new Color(.33f, .22f, .16f); rough = .65f; metal = .3f; break;
                case "aged painted wood": c = new Color(.30f, .21f, .14f); rough = .8f; break;
                case "water tank plastic": c = new Color(.07f, .07f, .08f); rough = .55f; dirt = .1f; break;
                case "terracotta awning": c = new Color(.60f, .31f, .21f); break;
                case "earth": c = new Color(.42f, .33f, .23f); dirt = 0f; break;
                case "trunk": c = new Color(.34f, .27f, .19f); dirt = 0f; break;
                case "wire": c = new Color(.06f, .06f, .06f); dirt = 0f; break;
                default: c = new Color(.6f, .57f, .5f); break;
            }
            var sm = Wall();
            sm.SetShaderParameter("base", c); sm.SetShaderParameter("rough", rough); sm.SetShaderParameter("metal", metal);
            sm.SetShaderParameter("dirt", dirt); sm.SetShaderParameter("paint", paint ? 1f : 0f);
            looks[sm] = new Look { C = c, Rough = rough, Metal = metal, Dirt = dirt, Paint = paint ? 1f : 0f };
            return mats[key] = sm;
        }

        // collects many parts into one surface
        sealed class Merge
        {
            readonly List<Vector3> v = new List<Vector3>(), n = new List<Vector3>();
            readonly List<Color> col = new List<Color>();
            readonly List<Vector2> uv = new List<Vector2>(), uv2 = new List<Vector2>();
            readonly List<int> idx = new List<int>();

            public void Add(Mesh mesh, int surface, Transform3D t, Look l)
            {
                var arr = mesh.SurfaceGetArrays(surface);
                Vector3[] sv = arr[(int)Mesh.ArrayType.Vertex].AsVector3Array();
                Vector3[] sn = arr[(int)Mesh.ArrayType.Normal].AsVector3Array();
                var iv = arr[(int)Mesh.ArrayType.Index];
                int[] si = iv.VariantType == Variant.Type.Nil ? null : iv.AsInt32Array();
                Basis nb = t.Basis.Inverse().Transposed();
                int first = v.Count;
                for (int i = 0; i < sv.Length; i++)
                {
                    v.Add(t * sv[i]);
                    n.Add(i < sn.Length ? (nb * sn[i]).Normalized() : Vector3.Up);
                    col.Add(l.C); uv.Add(new Vector2(l.Dirt, l.Paint)); uv2.Add(new Vector2(l.Rough, l.Metal));
                }
                if (si != null && si.Length > 0) foreach (int i in si) idx.Add(first + i);
                else for (int i = 0; i < sv.Length; i++) idx.Add(first + i);
            }

            public void Commit(ArrayMesh am)
            {
                if (v.Count == 0) return;
                var a = new Godot.Collections.Array(); a.Resize((int)Mesh.ArrayType.Max);
                a[(int)Mesh.ArrayType.Vertex] = v.ToArray();
                a[(int)Mesh.ArrayType.Normal] = n.ToArray();
                a[(int)Mesh.ArrayType.Color] = col.ToArray();
                a[(int)Mesh.ArrayType.TexUV] = uv.ToArray();
                a[(int)Mesh.ArrayType.TexUV2] = uv2.ToArray();
                a[(int)Mesh.ArrayType.Index] = idx.ToArray();
                am.AddSurfaceFromArrays(Mesh.PrimitiveType.Triangles, a);
                am.SurfaceSetMaterial(am.GetSurfaceCount() - 1, Joined());
            }
        }

        // join a building model into one surface; its main wall colour takes each building's paint
        public static ArrayMesh FromModel(Node root)
        {
            var parts = new List<(string name, Mesh mesh, int surface, Transform3D t)>(); var area = new Dictionary<string, float>();
            // Z-up to Y-up: (x, y, z) -> (x, z, -y), so the front of the building looks along +z
            Collect(root, new Transform3D(new Basis(Vector3.Right, -Mathf.Pi * .5f), Vector3.Zero), parts, area);
            string main = null; float best = 0f;
            foreach (var n in new[] { "cream", "peach", "yellow", "blue" }) { float a; if (area.TryGetValue(n, out a) && a > best) { best = a; main = n; } }
            var all = new Merge();
            foreach (var p in parts) all.Add(p.mesh, p.surface, p.t, looks[Mat(p.name, p.name == main)]);
            var am = new ArrayMesh();
            all.Commit(am);
            return am;
        }
        static void Collect(Node node, Transform3D parent, List<(string name, Mesh mesh, int surface, Transform3D t)> parts, Dictionary<string, float> area)
        {
            var n3 = node as Node3D;
            Transform3D xf = n3 != null ? parent * n3.Transform : parent;
            var mi = node as MeshInstance3D;
            var mesh = mi != null ? mi.Mesh as ArrayMesh : null;
            if (mesh != null)
                for (int s = 0; s < mesh.GetSurfaceCount(); s++)
                {
                    var mat = mi.GetActiveMaterial(s);
                    string name = mat != null ? mat.ResourceName : "";
                    parts.Add((name, mesh, s, xf));
                    var arr = mesh.SurfaceGetArrays(s);
                    var v = arr[(int)Mesh.ArrayType.Vertex].AsVector3Array(); var ix = arr[(int)Mesh.ArrayType.Index].AsInt32Array();
                    float sum = 0f;
                    for (int i = 0; i + 2 < ix.Length; i += 3) sum += (v[ix[i + 1]] - v[ix[i]]).Cross(v[ix[i + 2]] - v[ix[i]]).Length();
                    float old; area.TryGetValue(name, out old); area[name] = old + sum;
                }
            foreach (Node ch in node.GetChildren()) Collect(ch, xf, parts, area);
        }

        // ---------- mesh building ----------
        sealed class Kit
        {
            readonly Merge all = new Merge();
            readonly Dictionary<Material, SurfaceTool> parts = new Dictionary<Material, SurfaceTool>();     // materials that cannot be joined (leaves)
            public void Add(Mesh mesh, Transform3D t, Material m)
            {
                Look l; if (looks.TryGetValue(m, out l)) { all.Add(mesh, 0, t, l); return; }
                SurfaceTool st; if (!parts.TryGetValue(m, out st)) parts[m] = st = new SurfaceTool();
                st.AppendFrom(mesh, 0, t);
            }
            public void Box(Material m, float x, float y, float z, float sx, float sy, float sz)     // y = bottom
            {
                Add(new BoxMesh { Size = new Vector3(sx, sy, sz) }, new Transform3D(Basis.Identity, new Vector3(x, y + sy * .5f, z)), m);
            }
            public void Pipe(Material m, float x, float y, float z, float r0, float r1, float h, int sides = 7)
            {
                Add(new CylinderMesh { BottomRadius = r0, TopRadius = r1, Height = h, RadialSegments = sides, Rings = 0 }, new Transform3D(Basis.Identity, new Vector3(x, y + h * .5f, z)), m);
            }
            public ArrayMesh Done()
            {
                var am = new ArrayMesh();
                all.Commit(am);
                foreach (var kv in parts) { kv.Value.SetMaterial(kv.Key); kv.Value.Commit(am); }
                return am;
            }
        }

        static readonly string[] Signs = { "blue", "red", "yellow", "painted white" };

        // three or four storeys, front on +z. style 0 = flats with balconies, 1 = shops with homes above, 2 = old apartments
        public static ArrayMesh Block(int style, int floors, float w, float d)
        {
            var k = new Kit();
            Material wall = Mat("cream", true), trim = Mat("sun faded trim"), dark = Mat("deep window recess"), glass = Mat("smoky window glass"),
                steel = Mat("rusted steel"), wood = Mat("aged painted wood"), roof = Mat("aged concrete roof"), white = Mat("dirtywhite"), tank = Mat("water tank plastic");
            const float H = 3.1f; float top = floors * H, f = d * .5f;
            k.Box(Mat("earth"), 0, 0, .9f, w + 2f, .06f, d + 3f);
            k.Box(Mat("concrete"), 0, 0, 0, w + .15f, .55f, d + .15f);
            k.Box(wall, 0, .55f, 0, w, top - .55f, d);
            for (int n = 1; n <= floors; n++) k.Box(trim, 0, n * H - .08f, 0, w + .2f, .16f, d + .2f);
            int bays = Mathf.Max(3, (int)(w / 3.1f)); float bw = w / bays;
            for (int n = 0; n < floors; n++)
                for (int i = 0; i < bays; i++)
                {
                    float x = -w * .5f + bw * (i + .5f), y = n * H;
                    if (n == 0 && style == 1)                      // shop: shutter, board and awning
                    {
                        k.Box(dark, x, .1f, f, bw - .35f, 2.35f, .1f);
                        for (int s = 0; s < 6; s++) k.Box(steel, x, 1.25f + s * .2f, f + .06f, bw - .5f, .15f, .04f);
                        k.Box(Mat(Signs[i % Signs.Length]), x, 2.55f, f + .08f, bw - .2f, .5f, .1f);
                        k.Box(Mat(i % 2 == 0 ? "terracotta awning" : "concrete"), x, 2.42f, f + .55f, bw - .1f, .08f, 1.1f);
                        continue;
                    }
                    if (n == 0 && i == bays / 2)                   // entrance
                    {
                        k.Box(trim, x, .55f, f, 1.5f, 2.35f, .08f); k.Box(wood, x, .55f, f + .05f, 1.2f, 2.15f, .06f);
                        k.Box(Mat("concrete"), x, 0, f + .45f, 1.7f, .35f, .8f);
                        continue;
                    }
                    bool balcony = n > 0 && (style == 0 ? i % 2 == 0 : style == 1 && i == bays / 2);
                    float wy = balcony ? y + .12f : y + .95f, wh = balcony ? 2.25f : 1.35f;
                    k.Box(trim, x, wy, f, 1.45f, wh + .14f, .09f);
                    k.Box(i % 3 == n % 3 ? wood : glass, x, wy + .07f, f + .05f, 1.25f, wh, .04f);
                    k.Box(dark, x, wy + .07f, f + .08f, .06f, wh, .02f);
                    if (!balcony)
                    {
                        k.Box(dark, x, wy + .7f, f + .08f, 1.25f, .05f, .02f);
                        k.Box(style == 2 ? white : trim, x, wy + wh + .2f, f + .3f, 1.8f, .09f, .6f);     // sunshade
                    }
                    else
                    {
                        k.Box(trim, x, y - .06f, f + .55f, bw - .25f, .14f, 1.1f);
                        k.Box(steel, x, y + 1.0f, f + 1.07f, bw - .25f, .07f, .06f);
                        for (int b = 0; b <= 6; b++) k.Box(steel, x - (bw - .3f) * .5f + b * (bw - .3f) / 6f, y + .08f, f + 1.07f, .04f, .95f, .04f);
                        if ((i + n) % 3 == 0) k.Box(Mat((n & 1) == 0 ? "blue" : "red"), x + .3f, y + .5f, f + 1.11f, .8f, .55f, .03f);      // washing
                    }
                }
            // windows on the back and both ends
            for (int n = 0; n < floors; n++)
            {
                float y = n * H + .95f;
                for (int i = 0; i < bays; i++)
                {
                    float x = -w * .5f + bw * (i + .5f);
                    k.Box(trim, x, y, -f, 1.2f, 1.35f, .08f); k.Box(glass, x, y + .08f, -f - .05f, 1.0f, 1.18f, .03f);
                }
                for (int s = -1; s <= 1; s += 2)
                    for (int i = -1; i <= 1; i += 2)
                    {
                        k.Box(trim, s * w * .5f, y, i * d * .22f, .08f, 1.3f, 1.1f);
                        k.Box(glass, s * (w * .5f + .05f), y + .08f, i * d * .22f, .03f, 1.13f, .92f);
                    }
            }
            // parapet, stair room, water tanks, drain pipe
            for (int s = -1; s <= 1; s += 2)
            {
                k.Box(wall, 0, top, s * (f - .1f), w, .95f, .2f); k.Box(trim, 0, top + .95f, s * (f - .1f), w + .1f, .1f, .3f);
                k.Box(wall, s * (w * .5f - .1f), top, 0, .2f, .95f, d - .4f); k.Box(trim, s * (w * .5f - .1f), top + .95f, 0, .3f, .1f, d - .4f);
            }
            k.Box(roof, 0, top, 0, w - .4f, .07f, d - .4f);
            k.Box(wall, -w * .28f, top, -d * .15f, 3.0f, 2.4f, 3.2f); k.Box(roof, -w * .28f, top + 2.4f, -d * .15f, 3.4f, .15f, 3.6f);
            k.Box(wood, -w * .28f, top, -d * .15f + 1.62f, .9f, 1.9f, .05f);
            for (int t = 0; t < 2; t++)
            {
                float x = w * (.12f + .2f * t);
                k.Box(roof, x, top, -d * .2f, 1.3f, .45f, 1.3f); k.Pipe(tank, x, top + .45f, -d * .2f, .62f, .62f, 1.15f, 10); k.Pipe(tank, x, top + 1.6f, -d * .2f, .62f, .2f, .25f, 10);
            }
            k.Pipe(steel, w * .5f - .25f, 0, f + .1f, .07f, .07f, top, 5);
            return k.Done();
        }

        // compound wall with a gate, 10 m wide, centred
        public static ArrayMesh Compound()
        {
            var k = new Kit(); Material wall = Mat("dirtywhite"), cap = Mat("concrete"), steel = Mat("rusted steel");
            for (int s = -1; s <= 1; s += 2)
            {
                k.Box(wall, s * 3.1f, 0, 0, 3.8f, 1.35f, .22f); k.Box(cap, s * 3.1f, 1.35f, 0, 3.85f, .09f, .3f);
                k.Box(wall, s * 1.2f, 0, 0, .38f, 1.75f, .38f); k.Box(cap, s * 1.2f, 1.75f, 0, .48f, .12f, .48f);
            }
            for (int b = 0; b <= 10; b++) k.Box(steel, -.95f + b * .19f, .1f, 0, .04f, 1.4f, .04f);
            k.Box(steel, 0, .3f, 0, 2f, .06f, .05f); k.Box(steel, 0, 1.3f, 0, 2f, .06f, .05f);
            return k.Done();
        }

        public static ArrayMesh Pole()
        {
            var k = new Kit(); var c = Mat("concrete");
            k.Pipe(c, 0, 0, 0, .17f, .11f, 8.2f); k.Box(Mat("rusted steel"), 0, 7.75f, 0, .1f, .1f, 1.3f);
            return k.Done();
        }
        // one metre of three wires, running along +x from 0
        public static ArrayMesh Wire()
        {
            var k = new Kit();
            for (int i = -1; i <= 1; i++) k.Box(Mat("wire"), .5f, 7.86f, i * .55f, 1f, .025f, .025f);
            return k.Done();
        }

        // ---------- trees ----------
        static Texture2D LeafPicture(bool frond)
        {
            const int S = 128; var img = Image.CreateEmpty(S, S, false, Image.Format.Rgba8);
            var r = new RandomNumberGenerator { Seed = frond ? 11u : 5u };
            img.Fill(new Color(.2f, .32f, .1f, 0f));
            System.Action<float, float, float, float, Color> leaf = (cx, cy, ang, len, col) =>
            {
                Vector2 a = Vector2.FromAngle(ang), n = a.Orthogonal();
                for (float t = 0; t < len; t += .7f)
                {
                    float half = Mathf.Sin(t / len * Mathf.Pi) * (frond ? 2.3f : 4.2f);
                    for (float o = -half; o <= half; o += .7f)
                    {
                        Vector2 p = new Vector2(cx, cy) + a * t + n * o;
                        if (p.X >= 0 && p.Y >= 0 && p.X < S && p.Y < S) img.SetPixel((int)p.X, (int)p.Y, col);
                    }
                }
            };
            System.Func<Color> green = () => { float v = r.RandfRange(.75f, 1.25f); return new Color(.23f * v + r.Randf() * .05f, .37f * v, .12f * v, 1f); };
            if (frond)
            {
                for (int x = 4; x < S - 8; x += 5)
                {
                    float len = 60f * Mathf.Sin((x + 8f) / (S + 8f) * Mathf.Pi);
                    leaf(x, S / 2, .9f, len, green()); leaf(x, S / 2, -.9f, len, green());
                }
                for (int x = 0; x < S; x++) for (int y = -1; y <= 1; y++) img.SetPixel(x, S / 2 + y, new Color(.45f, .42f, .18f, 1f));
            }
            else
                for (int i = 0; i < 230; i++)
                {
                    float ang = r.Randf() * Mathf.Tau, rad = Mathf.Sqrt(r.Randf()) * 52f;
                    leaf(64 + Mathf.Cos(ang) * rad, 64 + Mathf.Sin(ang) * rad, r.Randf() * Mathf.Tau, r.RandfRange(9f, 15f), green());
                }
            img.GenerateMipmaps();
            return ImageTexture.CreateFromImage(img);
        }
        static Material Leaves(bool frond)
        {
            string key = frond ? "frond" : "leaf";
            Material m; if (mats.TryGetValue(key, out m)) return m;
            return mats[key] = new StandardMaterial3D
            {
                AlbedoTexture = frond ? (frondTex ?? (frondTex = LeafPicture(true))) : (leafTex ?? (leafTex = LeafPicture(false))),
                Transparency = BaseMaterial3D.TransparencyEnum.AlphaScissor, AlphaScissorThreshold = .4f,
                CullMode = BaseMaterial3D.CullModeEnum.Disabled, Roughness = 1f, MetallicSpecular = .1f,
                BacklightEnabled = true, Backlight = new Color(.25f, .3f, .1f)
            };
        }

        public static ArrayMesh Coconut()
        {
            var k = new Kit(); var bark = Mat("trunk"); var r = new RandomNumberGenerator { Seed = 7u };
            float x = 0f, y = 0f;
            for (int i = 0; i < 6; i++)
            {
                k.Pipe(bark, x, y, 0, .24f - i * .02f, .21f - i * .02f, 1.55f);
                x += i * .06f; y += 1.5f;
            }
            var card = new QuadMesh { Size = new Vector2(1.9f, 1.25f) };
            for (int i = 0; i < 11; i++)
            {
                var turn = new Basis(Vector3.Up, i * Mathf.Tau / 11f + r.Randf() * .3f);
                Vector3 at = new Vector3(x, y, 0); float lift = r.RandfRange(.25f, .75f);
                for (int s = 0; s < 2; s++)                        // two pieces, the outer one drooping
                {
                    var b = turn * new Basis(Vector3.Back, lift - s * .85f);
                    Vector3 along = b.X;
                    k.Add(card, new Transform3D(b * new Basis(Vector3.Right, -Mathf.Pi * .5f), at + along * .92f), Leaves(true));
                    at += along * 1.8f;
                }
            }
            return k.Done();
        }

        public static ArrayMesh Neem()
        {
            var k = new Kit(); var bark = Mat("trunk"); var r = new RandomNumberGenerator { Seed = 23u };
            k.Pipe(bark, 0, 0, 0, .3f, .18f, 3.4f);
            var card = new QuadMesh { Size = new Vector2(1.9f, 1.9f) };
            for (int i = 0; i < 80; i++)
            {
                Vector3 p;
                do p = new Vector3(r.RandfRange(-1, 1), r.RandfRange(-1, 1), r.RandfRange(-1, 1)); while (p.LengthSquared() > 1f);
                var b = Basis.FromEuler(new Vector3(r.RandfRange(-.9f, .9f), r.Randf() * Mathf.Tau, r.Randf() * Mathf.Tau));
                k.Add(card, new Transform3D(b, new Vector3(p.X * 2.8f, 5f + p.Y * 2f, p.Z * 2.8f)), Leaves(false));
            }
            return k.Done();
        }
    }
}
