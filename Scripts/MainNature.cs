using Godot;
using System.Collections.Generic;

namespace TNBCY
{
    // v21: photo-textured pine trees (crossed quads) from the JVC pine set by Jan K., mixed in with the round-crowned trees of BuildScenery.
    // If a texture cannot be loaded the variant is skipped and the old tree is used, so a missing file can never break the scene.
    public partial class Main
    {
        const float PineShare = .4f;             // share of all trees that are pines (0 = none, 1 = all)
        ArrayMesh[] natMesh; StandardMaterial3D[] natMat;

        void NatureInit()
        {
            try { SceneryOnce(); } catch (System.Exception ex) { GD.PrintErr("Scenery once v5.132: " + ex.Message); }   // v5.132: must stay first (MainSceneryOnce.cs)
            try { RTGroundV89Schedule(); } catch (System.Exception ex) { GD.PrintErr("Ground v89: " + ex.Message); }   // v5.44: new natural ground
            try { Sg4Schedule(); } catch (System.Exception ex) { GD.PrintErr("Scenery v5.104: " + ex.Message); }       // v5.104: realistic trees, grass, stones (MainScenery4.cs)
            try { Sg5Schedule(); } catch (System.Exception ex) { GD.PrintErr("Scenery v5.109: " + ex.Message); }       // v5.109: real leaves, limbs, palms, bushes, meadow grass (MainScenery5.cs)
            try { Sg6Schedule(); } catch (System.Exception ex) { GD.PrintErr("Scenery v5.115: " + ex.Message); }       // v5.115: real trees and bushes, round normals, no shimmer (MainScenery6.cs)
            try { BwlSchedule(); } catch (System.Exception ex) { GD.PrintErr("Boundary walls v5.106: " + ex.Message); }   // v5.106: Secunderabad boundary walls, tree backdrop, yard soil (MainBoundaryWall.cs)
            try { RTDarkBallastSchedule(); } catch (System.Exception ex) { GD.PrintErr("Balanced ballast v5.121: " + ex.Message); }   // v5.121: medium-grey granite ballast and grey-brown formation ground at all stations and track corridors (MainDarkBallast.cs)
            try { FstSchedule(); } catch (System.Exception ex) { GD.PrintErr("Forest HD v5.123: " + ex.Message); }   // v5.123: Forest HD trees, shrubs and grass from Assets/Forest (MainForestHD.cs)
            try { HrdSchedule(); } catch (System.Exception ex) { GD.PrintErr("Hoardings v5.125: " + ex.Message); }   // v5.125: advertising hoardings from Assets/Boardings, plants kept off the track (MainHoardings.cs)
            try { HrbSchedule(); } catch (System.Exception ex) { GD.PrintErr("Buildings v5.126: " + ex.Message); }   // v5.126: two building blocks from Assets/Boardings/3BldgSet2.glb (MainHoardingBuildings.cs)
            if (natMesh != null) return;
            var data = NatureData.Pines;
            natMesh = new ArrayMesh[data.Length]; natMat = new StandardMaterial3D[data.Length];
            for (int i = 0; i < data.Length; i++)
            {
                Texture2D tex = null;
                try { tex = GD.Load<Texture2D>("res://Assets/Nature/" + data[i].Tex + ".png"); } catch { }
                if (tex == null) { GD.PrintErr("Nature texture missing: " + data[i].Tex); continue; }
                var st = new SurfaceTool(); st.Begin(Mesh.PrimitiveType.Triangles);
                var d = data[i];
                for (int k = 0; k < d.I.Length; k++)
                {
                    int vi = d.I[k] * 5;
                    st.SetNormal(Vector3.Up); st.SetUV(new Vector2(d.V[vi + 3], d.V[vi + 4]));
                    st.AddVertex(new Vector3(d.V[vi], d.V[vi + 1], d.V[vi + 2]));
                }
                natMesh[i] = st.Commit();
                // Unshaded: the photo already has its light painted in, and a lit two-sided quad would go dark seen from behind.
                natMat[i] = new StandardMaterial3D
                {
                    AlbedoTexture = tex, ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
                    Transparency = BaseMaterial3D.TransparencyEnum.AlphaScissor, AlphaScissorThreshold = .5f,
                    CullMode = BaseMaterial3D.CullModeEnum.Disabled, VertexColorUseAsAlbedo = true,
                    TextureFilter = BaseMaterial3D.TextureFilterEnum.LinearWithMipmapsAnisotropic
                };
            }
        }

        bool PineOk(int v) { return natMesh != null && v >= 0 && v < natMesh.Length && natMesh[v] != null && natMat[v] != null; }

        void BuildPines(Dictionary<long, List<Prop>> pines)
        {
            foreach (var kv in pines)
                for (int vv = 0; vv < natMesh.Length; vv++)
                {
                    var l = kv.Value.FindAll(q => q.v == vv);
                    if (l.Count == 0 || !PineOk(vv)) continue;
                    var pm = MM(natMesh[vv], natMat[vv], l.Count, 1800f, true);
                    for (int i = 0; i < l.Count; i++)
                    {
                        float ps = .55f + (l[i].s - .8f) / .8f * .35f;               // 55 % .. 90 % of the original size: about 8 to 22 m tall
                        var rot = new Basis(Vector3.Up, l[i].rot) * Basis.FromScale(Vector3.One * ps);
                        pm.SetInstanceTransform(i, new Transform3D(rot, l[i].p));
                        float br = .78f + (l[i].c.G - .30f) / .16f * .22f;           // slight brightness change from tree to tree
                        pm.SetInstanceColor(i, new Color(br, br, br));
                    }
                }
        }
    }
}
