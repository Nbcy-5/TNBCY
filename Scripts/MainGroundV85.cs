using Godot;

namespace TNBCY
{
    // v5.40 / APK 85: the Secunderabad photo ground (MainPhotoTex.cs) is a little greener and now covers the whole route to Ghatkesar.
    //  - The ground shader is the v84 photo shader plus a green tint on the photo ground, the dry patches and the grass outside the zone.
    //  - The photo zone grows from 4 km to 24 km, so Ghatkesar gets the same ground. The dry-patch share keeps the look it had at the old 4 km edge.
    //  - The stone formation under the ballast uses the same wider zone. The wider shoulder strips still stop at the old 4 km.
    // Nothing is replaced: if the photo ground is not found, or anything fails, the v84 look simply stays. Same textures, so no speed or quality change.
    public partial class Main
    {
        const float GroundRouteRadius = 24000f, GroundRouteFade = 2000f;
        int groundV85Tries;

        // Called from NatureInit (during StartGame). Runs after the game build has finished, when BuildPhotoSurroundings has already made the photo ground.
        void RTGroundV85Schedule()
        {
            groundV85Tries = 0;
            Callable.From(() => RTGroundV85Run()).CallDeferred();
        }

        void RTGroundV85Run()
        {
            try
            {
                ShaderMaterial gm = null; bool done = false;
                foreach (var ch in GetChildren())
                {
                    if (ch is MeshInstance3D mi && mi.MaterialOverride is ShaderMaterial sm && sm.Shader != null)
                    {
                        string code = sm.Shader.Code;
                        if (code == PhotoGroundShader) { gm = sm; break; }
                        if (code.Contains("// v85 ground")) done = true;
                    }
                }
                if (gm == null)
                {
                    if (!done && ++groundV85Tries < 12 && IsInsideTree()) GetTree().CreateTimer(.25).Timeout += RTGroundV85Run;   // photo ground not there yet: try again shortly
                    return;
                }

                string sh = PhotoGroundShader
                    .Replace("float outer = smoothstep(1200.0, radius, d);", "float outer = smoothstep(1200.0, 4000.0, d);")
                    .Replace("ALBEDO = mix(outside, city, zone);", "city = mix(city, city * vec3(0.80, 1.06, 0.64), 0.55);\n    outside *= vec3(0.90, 1.08, 0.82);\n    ALBEDO = mix(outside, city, zone);   // v85 ground");

                string[] names = { "grass_tex", "dirt_tex", "macro_tex", "city_tex", "patch_tex", "stn_xz", "radius", "fade", "city_gain" };
                var vals = new Variant[names.Length];
                for (int i = 0; i < names.Length; i++) vals[i] = gm.GetShaderParameter(names[i]);
                gm.Shader = new Shader { Code = sh };
                for (int i = 0; i < names.Length; i++) gm.SetShaderParameter(names[i], vals[i]);
                gm.SetShaderParameter("radius", GroundRouteRadius); gm.SetShaderParameter("fade", GroundRouteFade);

                if (rtMudMat != null && rtMudMat.Shader != null && rtMudMat.Shader.Code == PhotoFormationShader)
                {
                    rtMudMat.SetShaderParameter("radius", GroundRouteRadius); rtMudMat.SetShaderParameter("fade", GroundRouteFade);
                }
            }
            catch (System.Exception ex) { GD.PrintErr("Ground v85: " + ex.Message); }
        }
    }
}
