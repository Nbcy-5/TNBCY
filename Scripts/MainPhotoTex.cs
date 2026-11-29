using Godot;

namespace TNBCY
{
    // v5.39 / APK 84: photo textures across the Secunderabad–Ghatkesar corridor (radius PhotoRadius, edge blended over PhotoFade).
    //  - Ground: the dark ground photo with a little muddy dirt mixed in. The dry grass / soil photo comes in as patches,
    //    more and more towards the outer edge of the zone.
    //  - Track formation under and beside the ballast: the stone photo, with the green taken out. The formation strips are
    //    widened to PhotoShoulder so the colour shows beside the ballast toe.
    //  - Outside the zone the earlier procedural grass, dirt and mud-cement look is unchanged.
    // The photos are small JPEGs stored as text below, so no new image files are needed. If one cannot be decoded,
    // the old look simply stays.
    public partial class Main
    {
        const float PhotoRadius = 21500f, PhotoFade = 1600f, PhotoShoulder = 2.75f, PhotoGroundGain = 1.25f;

        // 128 x 128 greyscale, dark ground
        const string PhotoGroundB64 = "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";

        // 128 x 128 colour, dry grass and soil
        const string PhotoPatchB64 = "/9j/4AAQSkZJRgABAQAAAQABAAD/2wBDAA4KCw0LCQ4NDA0QDw4RFiQXFhQUFiwgIRokNC43NjMuMjI6QVNGOj1OPjIySGJJTlZYXV5dOEVmbWVabFNbXVn/2wBDAQ8QEBYTFioXFypZOzI7WVlZWVlZWVlZWVlZWVlZWVlZWVlZWVlZWVlZWVlZWVlZWVlZWVlZWVlZWVlZWVlZWVn/wAARCACAAIADASIAAhEBAxEB/8QAGQAAAwEBAQAAAAAAAAAAAAAAAgMEAQAF/8QAMBAAAgEEAQQCAQIFBAMAAAAAAQIRAAMSITEiQVFhE3EEkaEygbHh8CNCYsEkctH/xAAYAQEBAQEBAAAAAAAAAAAAAAABAAIDBP/EAB0RAQEBAAIDAQEAAAAAAAAAAAABESExAhJBUXH/2gAMAwEAAhEDEQA/AIbl8hta3sCqbF/Ljgd6inqPdh3Eif0p9m09t4PT9968pl5PvEaBIkiY7R/8peQUlkCkdp7Ux2UAq0yeJFBeS2tshTifutSwtUrcQkXIAPGtUNux/wCSyCWUbUkaJoES4EJDZSQPsUz5mUgiCfECo1davSwD9IOtCnKTdB1thB91Ev5JuKM1POyOP5U/8e6WeUIWO3imWGDdJXXAHakm6W68wFgaJobzMbgkEamaWzAqMgSB2miq1R8ifNlOyZIHFUfNbVSAMvvvXmLfUdJkR75oixuN0zHqj2Z9lt66LjAW0I7UKhsACwbUTSbbFQAYJbZ1VDXIVdD0R2plal0uGtuSmy37Uu8zWy4LHMakeY2Ky8zhQC0+amZAyyX3sjf71WjUrK+REkkCdU7JiQokr7PBpGJDNlMzAHenICrANv14Nc45xvU9wMZG/FMKqXHVJJiT/SiYKcG0WiSAaYjzbZmIEEc1qVuAKPO4kcRSx1nqGMnWqYfyA9zGydKslj3pJPULiyY0ZOqPqp7KlvqG4/eishjcDg86A7Um2ys/Vx2qtAqk4yOwJ4rRKcuXxwVT+1CdqG/T+9bdJLSTMHYrTMBtTPIO6lUl0AMSfPbvRfjuULAdxIk1zqCSeoieeK23bYL4nf8An61ly+jW4xYS2huR2qpiCqyJHNTKbanR+z2mqlPUsEEHY91rxjp4sa22JMgjkGpfyrSt1LoRoGrsukrovHcapV4BkmNeCKrDYhxmSBGIjVd1Nj98+aIDITjBG4mlvk5kR6IrA6cSPkgn+5rbzsLUqAWGp90pgxIgcnzrdN3bP+0HyKpAKySLdm2yNOgdd/dbdXF8WJme1Le7mGJ0ugoH/dAAwUsoJ/nxW41wZtv4THb7NX2mCpBJyHqpEUQIAEmZqskTO9iB7pxQNwgmMZnuBqhhsRO17e60riS7HUcA0N3J7ezv1WUxiCypz59VuDTABkCaVbL/ACBVDBRzjTTcgFQIA5y2aS3IKGVlMeef0oGc24gGY/StYGRMkz+1FcQFBrQPnilDtvk+5mJBrrxBbETMTxUysyyp4J0aLKCSoJbzQiRweZnxWqpJYbJ9U4W5MljLcVgsHMyw1vmTWcowhMeoMsk87qjFfjkNAaiCYiQB9kUAQY5lSR4mK1OF0VhinQMyP0pio2hxIG6FBixCkkeKcIRViZHcd62g3LSiOrQOx/OtQYkEmfO6aQ0aCkgTFKcAAx2Ea3QTAT8mnBAGst1qFGRgD1ZQPuKXZWQZJUjkx/SmIoW3Kyf+RGyKtRllSF6xsDRBFbjaP8UEDkeTU4cqYAXZJoy4K6KwREeKky7dgQwgjejSmdTcgEkN5PBrfyT/AKhwIg9xSFm1eJFwZaHO6qTlCoogyOxrAIY6mT4ormckEiBuR3orsB103bmrsD/HQrbC4gmCZPistCGuOxxJ1v6rkVkTNJB9ckdqH5MUXJeoHX3UR3CDbCqwIk8nikMo+I9AVmPJJiKKQGJXQgR+m6K4s2RDHq1E8UM5pFi5i7ZSexn+tUqYgZEAnmlYNIZYJWC1MtLFsZKy5tzT0ZMdcIMgnk9hS8wAQWiZHHNMaG6yxk647ClXLIKypZiOO3alGBmCKsyDRM5AkRxoxQ21kbBkHYH+eqzLLK3uBzWdWhCh+JBiIriFUy8wD+1OUBVhTJO/qtAxGRUNGh4pV64IlQoYrojXegdVuO7QATPA2TVfwk9IUgxII4qVxg+ROvAPNS/rbIKs2ZH1NPtiC4ukk46A7Um3BlnAHdRiOKfiSMkLKX03elMF22VYZdXZT/atFvokg4ntM1lwqPyskUAASSI55MUy2RJx3GxOqikt2Ttuw5qhFD2MAADPiq/x9qwAALDk6oUQ8lhl9RJoRdq2/wAfYQOByKC4SoMAET3pmTfKRs5Hfip7gOEgnf8Aun/r+dSaLaFogkNoDxQOG+QKrwP6UCNcV5UxGpn6pxMp1EAkiKgDNpOCyDwRQM7OAqj+Ix9UTEAEQSJ3viiFs3bg+IrJ2T5rIv4zIaAPUB5pjgBWIB40K78e0uJnZHc9qE9DFbcZc+qZTOj7d8gwTBMyfXapLlly0I+QHdvPeartrnJKwI5ihJU8GYH1TKUdwhQQJY7EedUdhlLdX19UJtG5dM/xDa021/pDrJ9ePqpn662SrswM6IiOKZaFpw8mAI35/wA3SkS6oGBWOMmIgeqBEAUnIBmMkKZg+aLTplloYgwJ4J4FVG4Q0GQOxIqU/kMkzBCiSDyT6rmuZLktzBpEAE1LTDgil3YmYgSd0tmJULbJIZZBikX1uPBd8vfNOs25cSSTFUughGIaJxnmqCjMPfmKqazbYMY/9aR+SMEgd/cAU1EhsHIn1LDmuzCwwJDcQKlLBX2yzHPqs+ZnUlBis8ms6NXqSVkAknXoUQBVSFBKkSSN1P8AjXvlkKCZ9U5btyyMCrGRB1xTrWn2XTIlhCHa+qENLl3hZPAFTteUdj1Uu3OfEjmfFWrXoWrQLdJCieWqe9iLhggwSBBmjDDBSDvY5pVxzcIJGJ+oPitIyB1KCutaobVsqwLT5GqpuFRmdZeSOKmtjK4GUdKgnmsZqDctK7Bzo++DWGxkJUGFHAFczHqJ6ROtbPv+tLN7TKpgRJp4gLN0rGKkQNg09PyQ7xJnzUzhWXIkg8DxXW7JOOwCeSNzWRNeot1VYgc+PNLZvmUxnPqpbztbBBBDU/8AGuOygMCw4II71rbWkV1DnlbO/YpYXoZWUR3A4r1PiUKW39xxUt5QjzvEjuKGbGWwlkqR0agEDdFcdbuzDf8AI0uC4EEbEyBTVsXGPefB71JKDFybaifINUobnD9I1Jimm2LarlbAPqsLZgkJtex7UnOG/jo7v0yBOWxzTbku7AoAvE9z7oLDHLTRyDRm5mgUkT4mtSl//9k=";

        // 160 x 160 colour, cracked stone slabs and mud, green removed, watermark and border cropped away
        const string PhotoStoneB64 = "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";

        const string PhotoGroundShader = @"
shader_type spatial;
render_mode diffuse_lambert, specular_disabled;
uniform sampler2D grass_tex : source_color, filter_linear_mipmap_anisotropic, repeat_enable;
uniform sampler2D dirt_tex : source_color, filter_linear_mipmap_anisotropic, repeat_enable;
uniform sampler2D macro_tex : filter_linear_mipmap, repeat_enable;
uniform sampler2D city_tex : source_color, filter_linear_mipmap_anisotropic, repeat_enable;
uniform sampler2D patch_tex : source_color, filter_linear_mipmap_anisotropic, repeat_enable;
uniform vec2 stn_xz;
uniform float radius = 21500.0;
uniform float fade = 1600.0;
uniform float city_gain = 1.25;
varying vec3 wp;
void vertex() { wp = (MODEL_MATRIX * vec4(VERTEX, 1.0)).xyz; }
void fragment() {
    vec2 uv = mod(wp.xz, 5000.0);
    float fd = smoothstep(60.0, 220.0, length(VERTEX));
    vec3 m1 = texture(macro_tex, uv * 0.0012).rgb;
    vec3 m2 = texture(macro_tex, uv * 0.011).rgb;
    float mud = smoothstep(0.52, 0.68, m1.r * 0.6 + m2.g * 0.4);
    vec3 g1 = mix(texture(grass_tex, uv * 0.2).rgb, vec3(0.30, 0.42, 0.16), fd * 0.6);
    vec3 g2 = texture(grass_tex, uv * 0.021).rgb;
    vec3 grass = g1 * (0.55 + 0.9 * g2) * mix(vec3(0.85, 0.95, 0.72), vec3(1.1, 1.05, 0.82), m2.b);
    vec3 dirt = mix(texture(dirt_tex, uv * 0.22).rgb, vec3(0.30, 0.22, 0.15), fd * 0.6) * (0.6 + 0.8 * m2.r);
    vec3 outside = mix(grass, dirt, mud);

    float d = length(wp.xz - stn_xz);
    float zone = 1.0 - smoothstep(radius - fade, radius, d);
    vec3 city = mix(texture(city_tex, uv * 0.25).rgb, textureLod(city_tex, uv * 0.25, 7.0).rgb, fd * 0.6) * city_gain;
    city *= 0.82 + 0.4 * m2.r;
    city = mix(city, dirt * vec3(1.0, 0.92, 0.82), 0.10 + 0.40 * mud);
    vec3 pt = mix(texture(patch_tex, uv * 0.25).rgb, textureLod(patch_tex, uv * 0.25, 7.0).rgb, fd * 0.6) * 0.8;
    float outer = smoothstep(1200.0, radius, d);
    float pm = clamp(smoothstep(0.55, 0.72, m1.g * 0.5 + m2.b * 0.5) + outer * 0.55, 0.0, 1.0);
    city = mix(city, pt, pm * 0.9);
    // Subtle monsoon-season grass tint: broken up by the macro noise so the ground stays a realistic Deccan mix of green, dust and dry soil.
    float green = smoothstep(0.28, 0.76, m2.b) * 0.32;
    vec3 naturalGreen = city * vec3(0.82, 1.08, 0.72) + vec3(0.012, 0.025, 0.004);
    city = mix(city, naturalGreen, green);
    ALBEDO = mix(outside, city, zone);
    ROUGHNESS = 0.96;
}";

        const string PhotoFormationShader = @"
shader_type spatial;
render_mode diffuse_lambert, specular_disabled;
uniform sampler2D mud_tex : source_color, filter_linear_mipmap_anisotropic, repeat_enable;
uniform sampler2D macro_tex : filter_linear_mipmap, repeat_enable;
uniform sampler2D stone_tex : source_color, filter_linear_mipmap_anisotropic, repeat_enable;
uniform vec2 stn_xz;
uniform float radius = 4000.0;
uniform float fade = 300.0;
varying vec3 wp;
vec2 mirror(vec2 x) { return abs(fract(x * 0.5) * 2.0 - 1.0); }
void vertex() { wp = (MODEL_MATRIX * vec4(VERTEX, 1.0)).xyz; }
void fragment() {
    vec2 uv = mod(wp.xz, 5000.0);
    float fd = smoothstep(60.0, 220.0, length(VERTEX));
    vec3 t1 = texture(mud_tex, uv * 0.32).rgb;
    vec3 t2 = texture(mud_tex, uv * 0.045).rgb;
    vec3 m = texture(macro_tex, uv * 0.011).rgb;
    float wet = smoothstep(0.35, 0.72, m.g);
    vec3 old = t1 * (0.65 + 0.7 * t2) * mix(vec3(1.0), vec3(0.86, 0.80, 0.72), wet);
    vec2 su = mirror(uv * 0.45);
    vec3 s = mix(texture(stone_tex, su).rgb, textureLod(stone_tex, su, 6.0).rgb, fd * 0.6);
    float lv = dot(texture(stone_tex, mirror(uv * 0.084)).rgb, vec3(0.333));
    s *= 0.78 + 0.55 * lv;
    s *= mix(vec3(1.0), vec3(0.9, 0.86, 0.80), wet * 0.6);
    float d = length(wp.xz - stn_xz);
    float zone = 1.0 - smoothstep(radius - fade, radius, d);
    ALBEDO = mix(old, s, zone);
    ROUGHNESS = 0.95;
}";

        static ImageTexture PhotoTex(string b64)
        {
            try
            {
                var img = new Image();
                if (img.LoadJpgFromBuffer(System.Convert.FromBase64String(b64)) != Error.Ok) return null;
                img.Convert(Image.Format.Rgb8); img.GenerateMipmaps();
                return ImageTexture.CreateFromImage(img);
            }
            catch (System.Exception ex) { GD.PrintErr("Photo texture failed: " + ex.Message); return null; }
        }

        // Called right after BuildRealTrack() in StartGame: swaps the ground shader, retextures the formation and adds the shoulders.
        void BuildPhotoSurroundings()
        {
            var cityTex = PhotoTex(PhotoGroundB64); var patchTex = PhotoTex(PhotoPatchB64); var stoneTex = PhotoTex(PhotoStoneB64);
            if (cityTex == null || patchTex == null || stoneTex == null) { GD.PrintErr("Photo textures not available - keeping the procedural look"); return; }

            bool found = false; Vector3 c = Vector3.Zero;
            foreach (var stn in sc.Graph.Stations)
                if (stn.Name != null && stn.Name.StartsWith("Sec")) { c = stn.Edge.PosAt(stn.Offset); found = true; break; }
            if (!found) return;
            var sxz = new Vector2(c.X, c.Z);

            // 1) the ground plane built by BuildRealTrack
            foreach (var ch in GetChildren())
            {
                if (ch is MeshInstance3D gMi && gMi.MaterialOverride is ShaderMaterial gOld && gOld.Shader != null
                    && gOld.Shader.Code.Contains("grass_tex") && gOld.Shader.Code.Contains("dirt_tex"))
                {
                    var gm = new ShaderMaterial { Shader = new Shader { Code = PhotoGroundShader } };
                    gm.SetShaderParameter("grass_tex", gOld.GetShaderParameter("grass_tex"));
                    gm.SetShaderParameter("dirt_tex", gOld.GetShaderParameter("dirt_tex"));
                    gm.SetShaderParameter("macro_tex", gOld.GetShaderParameter("macro_tex"));
                    gm.SetShaderParameter("city_tex", cityTex); gm.SetShaderParameter("patch_tex", patchTex);
                    gm.SetShaderParameter("stn_xz", sxz); gm.SetShaderParameter("radius", PhotoRadius); gm.SetShaderParameter("fade", PhotoFade);
                    gm.SetShaderParameter("city_gain", PhotoGroundGain);
                    gMi.MaterialOverride = gm; break;
                }
            }

            // 2) formation under the ballast: same material object as before, now with the stone photo inside the zone
            if (rtMudMat == null) return;
            var oldMud = rtMudMat.GetShaderParameter("mud_tex"); var oldMacro = rtMudMat.GetShaderParameter("macro_tex");
            rtMudMat.Shader = new Shader { Code = PhotoFormationShader };
            rtMudMat.SetShaderParameter("mud_tex", oldMud); rtMudMat.SetShaderParameter("macro_tex", oldMacro);
            rtMudMat.SetShaderParameter("stone_tex", stoneTex);
            rtMudMat.SetShaderParameter("stn_xz", sxz); rtMudMat.SetShaderParameter("radius", PhotoRadius); rtMudMat.SetShaderParameter("fade", PhotoFade);

            // 3) wider formation strips (shoulders) so the stone colour shows beside the ballast toe; only inside the zone
            const float y = .03f; const int Chunk = 100;
            foreach (var e in sc.Graph.Edges.Values)
            {
                if (e.Virtual) continue;
                int n = Mathf.Max(1, Mathf.CeilToInt(e.Length / 5f)); float ds = e.Length / n;
                SurfaceTool st = null; int inChunk = 0;
                for (int i = 0; i <= n; i++)
                {
                    bool flush = i == n;
                    if (!flush)
                    {
                        float sa = i * ds, sb = (i + 1) * ds; Vector3 pm = e.PosAt((sa + sb) * .5f);
                        if (new Vector2(pm.X, pm.Z).DistanceTo(sxz) > PhotoRadius + 40f) flush = true;
                        else
                        {
                            if (st == null) { st = new SurfaceTool(); st.Begin(Mesh.PrimitiveType.Triangles); inChunk = 0; }
                            Vector3 p0 = e.PosAt(sa), p1 = e.PosAt(sb), r0 = Right(e.DirAt(sa)), r1 = Right(e.DirAt(sb));
                            Vector3 a0 = p0 - r0 * PhotoShoulder, b0 = p0 + r0 * PhotoShoulder, a1 = p1 - r1 * PhotoShoulder, b1 = p1 + r1 * PhotoShoulder;
                            a0.Y = y; b0.Y = y; a1.Y = y; b1.Y = y;
                            st.SetNormal(Vector3.Up); st.AddVertex(a0); st.SetNormal(Vector3.Up); st.AddVertex(b0); st.SetNormal(Vector3.Up); st.AddVertex(b1);
                            st.SetNormal(Vector3.Up); st.AddVertex(a0); st.SetNormal(Vector3.Up); st.AddVertex(b1); st.SetNormal(Vector3.Up); st.AddVertex(a1);
                            if (++inChunk >= Chunk) flush = true;
                        }
                    }
                    if (flush && st != null)
                    {
                        var mi = new MeshInstance3D { Mesh = st.Commit(), MaterialOverride = rtMudMat }; AddChild(mi); Far(mi, 1200f);
                        st = null;
                    }
                }
            }
        }
    }
}
