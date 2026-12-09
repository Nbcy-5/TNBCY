using Godot;
using System.Collections.Generic;

namespace TNBCY
{
    // v5.97 shadows.
    //  * The sun shadow is now a player setting (Settings > Shadows). It is OFF by default, because the old shadow made dark, patchy blotches on the
    //    locomotive roof and sides. With it Off the sun casts no shadows at all, so nothing is drawn on the engine.
    //  * With it On the shadow is set up for the cleanest result the phone can do: a bigger shadow map, soft filtering, blended cascades and a
    //    bias that stops shadow acne on the curved loco body. It still follows the graphics level (Fast never draws shadows).
    //  * The locomotive's own dirt / crevice darkening (added in v5.96) is toned down, so the loco paint no longer looks smudged.
    // Runs from CcTick (MainController.cs) inside try/catch, so a fault here can never stop the game.
    public partial class Main
    {
        DirectionalLight3D shSun; int shQ = -1; float shT;
        readonly HashSet<ShaderMaterial> shSoftened = new HashSet<ShaderMaterial>();

        void ShTick(float dt)
        {
            if (sun == null || !IsInstanceValid(sun)) return;
            bool want = Settings.Shadows && quality > 0;
            if (shSun != sun) { shSun = sun; shQ = -1; }
            if (sun.ShadowEnabled != want) sun.ShadowEnabled = want;
            if (want && shQ != quality)
            {
                shQ = quality;
                sun.DirectionalShadowMode = quality >= 3 ? DirectionalLight3D.ShadowMode.Parallel4Splits : DirectionalLight3D.ShadowMode.Parallel2Splits;
                sun.DirectionalShadowBlendSplits = true;
                sun.DirectionalShadowSplit1 = .22f;
                sun.ShadowBias = .04f;
                sun.ShadowNormalBias = 1.6f;
                sun.ShadowBlur = 1.4f;
                RenderingServer.DirectionalShadowAtlasSetSize(quality >= 2 ? 4096 : 2048, true);
                RenderingServer.DirectionalSoftShadowFilterSetQuality(quality >= 2 ? RenderingServer.ShadowQuality.SoftHigh : RenderingServer.ShadowQuality.SoftMedium);
            }
            shT += dt;
            if (shT > 1f) { shT = 0f; ShSoftenLoco(); }
        }

        // Loco materials are created a few at a time as trains are built, so this checks for new ones about once a second.
        void ShSoftenLoco()
        {
            foreach (var kv in locoHd)
            {
                var m = kv.Value;
                if (m == null || shSoftened.Contains(m)) continue;
                shSoftened.Add(m);
                try
                {
                    var dv = m.GetShaderParameter("dirt_amt"); var av = m.GetShaderParameter("seam_ao");
                    float d = dv.VariantType == Variant.Type.Nil ? .3f : dv.AsSingle();
                    float a = av.VariantType == Variant.Type.Nil ? .1f : av.AsSingle();
                    m.SetShaderParameter("dirt_amt", d * .4f);
                    m.SetShaderParameter("seam_ao", a * .5f);
                }
                catch (System.Exception ex) { GD.PrintErr("loco soften: " + ex.Message); }
            }
        }
    }
}
